using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Map = System.Collections.Generic.Dictionary<string,object>;

namespace AutoPilot {
    internal static partial class CliPath {
        static IEnumerable<string> Candidates() {
            var local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var home=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            yield return Path.Combine(local,@"Programs\OpenAI\Codex\bin\codex.exe");
            yield return Path.Combine(home,@".local\bin\codex.exe");
            var dirs=(Environment.GetEnvironmentVariable("PATH")??"").Split(';').ToList();
            dirs.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"npm"));
            foreach(var raw in dirs) {
                string dir=Environment.ExpandEnvironmentVariables(raw.Trim().Trim('"'));
                if(dir.Length<3||dir[1]!=':'||dir[2]!='\\'||dir.IndexOfAny(Path.GetInvalidPathChars())!=-1)continue;
                yield return Path.Combine(dir,"codex.exe");
                if(!File.Exists(Path.Combine(dir,"codex.cmd")))continue;
                string npm=Path.Combine(dir,@"node_modules\@openai\codex");
                foreach(var arch in new[]{"x64","arm64"}) {
                    string triple=arch=="x64"?"x86_64-pc-windows-msvc":"aarch64-pc-windows-msvc";
                    string tail=Path.Combine("vendor",triple,@"codex\codex.exe");
                    yield return Path.Combine(npm,tail);
                    yield return Path.Combine(npm,@"node_modules\@openai\codex-win32-"+arch,tail);
                    yield return Path.Combine(dir,@"node_modules\@openai\codex-win32-"+arch,tail);
                }
            }
            var installed=Path.Combine(local,@"OpenAI\Codex\bin");
            if(Directory.Exists(installed)) {
                string[] entries;
                try {entries=Directory.GetDirectories(installed);}
                catch {entries=new string[0];}
                foreach(var d in entries.OrderByDescending(Directory.GetLastWriteTimeUtc))
                    yield return Path.Combine(d,"codex.exe");
            }
        }
        internal static string Find(string manual) {
            if(!string.IsNullOrEmpty(manual)) {
                if(manual.Length<3||manual[1]!=':'||manual[2]!='\\'||!File.Exists(manual)||
                    !string.Equals(Path.GetFileName(manual),"codex.exe",StringComparison.OrdinalIgnoreCase))
                    throw new Notice("找不到指定的 codex.exe，请在设置中重新选择。");
                return Path.GetFullPath(manual);
            }
            foreach(var file in Candidates()) if(File.Exists(file)) return Path.GetFullPath(file);
            throw new Notice("找不到 Codex CLI，请在设置中选择官方 codex.exe。");
        }
    }
    internal interface ISession:IDisposable {
        Quota Read();
        Review Scan();
        void Prepare();
        void Send(string text);
    }
    internal sealed partial class CodexSession:ISession,IRecovery {
        readonly CancellationToken stop;
        readonly string work;
        readonly Process proc;
        readonly StreamWriter sink;
        readonly System.Web.Script.Serialization.JavaScriptSerializer json=Json.Serializer();
        readonly Queue<Map> early=new Queue<Map>();
        int serial;
        string thread="";
        bool submitted;
        string benchmarkModel="",requestedEffort="",confirmedEffort="";
        readonly bool recovery;
        internal CodexSession(string path,string dir,CancellationToken token,bool resumeMode=false) {
            recovery=resumeMode;
            work=Path.GetFullPath(dir);
            Directory.CreateDirectory(work);
            stop=token;
            stop.ThrowIfCancellationRequested();
            proc=new Process();
            var info=proc.StartInfo;
            info.FileName=CliPath.Find(path);
            info.WorkingDirectory=work;
            info.Arguments=resumeMode?"app-server -c model_provider=openai":"app-server -c model_provider=openai -c features.shell_tool=false -c web_search=disabled -c features.apps=false";
            info.CreateNoWindow=true;info.UseShellExecute=false;
            info.RedirectStandardInput=true;info.RedirectStandardOutput=true;info.RedirectStandardError=true;
            info.StandardOutputEncoding=new UTF8Encoding(false);
            info.StandardErrorEncoding=new UTF8Encoding(false);
            foreach(string name in new[]{"CODEX_API_KEY","OPENAI_API_KEY","OPENAI_BASE_URL"})info.EnvironmentVariables.Remove(name);
            try {
                proc.Start();
                proc.ErrorDataReceived+=delegate {};
                proc.BeginErrorReadLine();
                sink=new StreamWriter(proc.StandardInput.BaseStream,new UTF8Encoding(false)) {NewLine="\n",AutoFlush=true};
                Call("initialize",new {clientInfo=new {name="codex_autopilot",title=Brand.Name,version=Brand.Version}},35);
                Write(new {method="initialized",@params=new {}});
            } catch {Dispose();throw;}
        }
        void Write(object frame) {
            stop.ThrowIfCancellationRequested();
            sink.WriteLine(json.Serialize(frame));
        }
        Map ReadFrame(Stopwatch clock,int seconds) {
            while(true) {
                int left=seconds==0?Timeout.Infinite:seconds*1000-(int)clock.ElapsedMilliseconds;
                if(seconds!=0&&left<=0) throw new Notice("Codex 响应超时，请检查网络或稍后重试。");
                Task<string> read=proc.StandardOutput.ReadLineAsync();
                if(!read.Wait(left,stop)) throw new Notice("Codex 响应超时，请检查网络或稍后重试。");
                string line=read.GetAwaiter().GetResult();
                if(line==null) throw new Notice("Codex CLI 已退出，请检查登录状态和 CLI 版本。");
                if(string.IsNullOrWhiteSpace(line)) continue;
                Map frame=json.Deserialize<Map>(line);
                if(frame==null) throw new Notice("Codex CLI 返回了无法识别的数据。");
                if(meter!=null&&Json.Str(frame,"method")=="thread/tokenUsage/updated")meter.Add(Json.Child(frame,"params"));
                if(benchmarkModel!=""&&Json.Str(frame,"method")=="model/rerouted"){
                    var routing=Json.Child(frame,"params");
                    if(Json.Str(routing,"threadId")==thread&&Json.Str(routing,"toModel")!=benchmarkModel)
                        throw new Notice("服务端切换了模型，本轮不计入测速。");
                }
                if(frame.ContainsKey("method") && frame.ContainsKey("id")) {
                    // This utility never approves a tool, permission or remote authentication request.
                    Write(new {id=frame["id"],error=new {code=-32601,message="Interactive requests are not supported"}});
                    throw new Notice(recovery?"续跑需要人工授权或输入，已停止自动处理。":"临时会话要求额外授权，已停止。");
                }
                if(Json.Str(frame,"method")=="account/updated" && serial>=3)
                    throw new Notice("登录状态发生变化，请刷新额度。");
                return frame;
            }
        }
        Map Call(string method,object args,int seconds) {
            int id=++serial;
            var start=Stopwatch.StartNew();
            Write(new {id=id,method=method,@params=args});
            while(true) {
                var frame=ReadFrame(start,seconds);
                if(Json.Str(frame,"method")=="turn/completed" && early.Count<12)early.Enqueue(frame);
                if(Json.Num(frame,"id",-1)!=id)continue;
                var error=Json.Child(frame,"error");
                if(error!=null) {
                    var details=Json.Str(error,"message").ToLowerInvariant();
                    if(details.Contains("unauthorized")||details.Contains("401")||details.Contains("token expired")||details.Contains("not logged"))
                        throw new Notice("登录已失效，请用 codex login 重新登录。");
                    if(Json.Num(error,"code",0)==-32601||Json.Num(error,"code",0)==-32602)
                        throw new Notice("CLI 接口版本不兼容，请更新官方 Codex CLI。");
                    if(method=="account/rateLimits/read")throw new Notice("读取额度失败，请检查网络或重新登录 Codex。");
                    if(method=="thread/start"&&benchmarkModel!="")throw new Notice("无法建立所选模型的临时会话，请检查可用模型。");
                    if(method=="thread/start")throw new Notice("无法建立只读会话，请检查 CLI 配置。");
                    if(method=="thread/resume")throw new Notice("原会话无法恢复，请检查本机项目和登录。");
                    if(method=="turn/start"&&benchmarkModel!="")throw new Notice("测速请求未被接受，请确认模型和额度。");
                    if(method=="turn/start")throw new Notice("Codex 没有接受本次消息。");
                    throw new Notice("Codex 连接失败，请检查 CLI 版本和登录状态。");
                }
                var r=Json.Child(frame,"result");
                if(r==null)throw new Notice("CLI 没有返回有效结果，请更新后重试。");
                return r;
            }
        }
        public Quota Read() {
            var a=Json.Child(Call("account/read",new { refreshToken=false },25),"account");
            if(Json.Str(a,"type")!="chatgpt")throw new Notice("请先运行 codex login，选择 ChatGPT 账号登录。");
            var r=Call("account/rateLimits/read",new {excludeResetCreditDetails=true},50);
            return Quota.Parse(a,r,Clock.Now);
        }
        public Review Scan() {return Review.Get(Call);}
        public void Prepare() {PreparePrivate("");}
        void PreparePrivate(string model,string effort="") {
            if(recovery||thread!=""||submitted) throw new InvalidOperationException();
            benchmarkModel=model;requestedEffort=effort;confirmedEffort="";
            var args=new Map {
                {"ephemeral",true},{"approvalPolicy","never"},{"sandbox","read-only"},{"cwd",work},
                {"modelProvider","openai"},
                {"developerInstructions",model!=""?"Return only the exact sequence of numbers requested by the user. Do not use tools, commands, files or external services.":"This is a single short check-in. Respond only with OK. Do not call tools, run commands, access files, use external services, or take any other action."},
                {"config",new Map{{"web_search","disabled"},{"features.shell_tool",false},{"features.apps",false}}}
            };
            if(model!=""){
                args["model"]=model;
                if(effort!="")((Map)args["config"])["model_reasoning_effort"]=effort;
            }
            var r=Call("thread/start",args,45);
            if(model!=""&&Json.Str(r,"model")!=model)
                throw new Notice("CLI 没有确认所选模型，未发出测速请求。请读取可用模型。");
            if(model!=""){
                string returned=Json.Str(r,"reasoningEffort");
                if(effort!=""&&returned!=effort)throw new Notice("CLI 未确认所选推理强度，未发出测速请求。");
                if(SpeedModels.ValidEffort(returned))confirmedEffort=returned;
            }
            var th=Json.Child(r,"thread");
            var box=Json.Child(r,"sandbox");
            if(Json.Str(r,"modelProvider")!="openai" || Json.Str(r,"approvalPolicy")!="never" ||
               Json.Str(box,"type")!="readOnly" || object.Equals(Json.At(box,"networkAccess"),true) ||
               !object.Equals(Json.At(th,"ephemeral"),true) || Json.Str(th,"id")=="")
                throw new Notice("无法确认 OpenAI 只读临时会话，已取消发送。");
            thread=Json.Str(th,"id");
        }
        public void Send(string text) {
            if(recovery || submitted || thread=="" || !Options.ValidMessage(text))throw new InvalidOperationException();
            submitted=true;Result=null;meter=new TurnMeter(thread);
            var request=new Map{
                {"threadId",thread},{"input",new[]{new {type="text",text=text,text_elements=new object[0]}}},
                {"approvalPolicy","never"},{"sandboxPolicy",new {type="readOnly",networkAccess=false}}
            };
            if(benchmarkModel!=""&&requestedEffort!="")request["effort"]=requestedEffort;
            var r=Call("turn/start",request,50);
            AwaitTurn(r,thread,false);
        }
        void AwaitTurn(Map r,string target,bool original) {
            var turn=Json.Child(r,"turn");
            var turnId=Json.Str(turn,"id");
            if(turnId=="")throw new Notice("本轮没有返回消息编号。");
            var timer=Stopwatch.StartNew();
            while(true) {
                string status=Json.Str(turn,"status");
                if(status=="completed"){CompleteTurn(turn);return;}
                if(status=="failed"||status=="interrupted")throw new Notice("Codex 返回失败或中断。");
                var frame=early.Count!=0?early.Dequeue():ReadFrame(timer,original?0:100);
                var p=Json.Child(frame,"params");
                if(Json.Str(p,"threadId")!=target) continue;
                string method=Json.Str(frame,"method");
                if(method=="turn/completed" && Json.Str(Json.Child(p,"turn"),"id")==turnId) {
                    turn=Json.Child(p,"turn");
                    if(Json.Str(turn,"status")!="completed")throw new Notice(benchmarkModel==""?"本轮未成功完成。":"所选模型未完成测速，请检查模型可用性及网络。");
                    CompleteTurn(turn);
                    return;
                }
            }
        }
        public void Dispose() {
            try {if(sink!=null)sink.Close();}catch{}
            try {if(!proc.HasExited&&!proc.WaitForExit(1200))proc.Kill();} catch{}
            try {proc.Dispose();}catch{}
        }
    }
}
