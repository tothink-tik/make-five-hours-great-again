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
                    throw new Notice(L.T("pathMissing"));
                return Path.GetFullPath(manual);
            }
            foreach(var file in Candidates()) if(File.Exists(file)) return Path.GetFullPath(file);
            throw new Notice(L.T("selectCli"));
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
                if(seconds!=0&&left<=0) throw new Notice(L.T("timeout"),true);
                Task<string> read=proc.StandardOutput.ReadLineAsync();
                if(!read.Wait(left,stop)) throw new Notice(L.T("timeout"),true);
                string line=read.GetAwaiter().GetResult();
                if(line==null) throw new Notice(L.T("cliExited"),true);
                if(string.IsNullOrWhiteSpace(line)) continue;
                Map frame=json.Deserialize<Map>(line);
                if(frame==null) throw new Notice(L.T("invalidCli"));
                if(meter!=null&&Json.Str(frame,"method")=="thread/tokenUsage/updated")meter.Add(Json.Child(frame,"params"));
                if(benchmarkModel!=""&&Json.Str(frame,"method")=="model/rerouted"){
                    var routing=Json.Child(frame,"params");
                    if(Json.Str(routing,"threadId")==thread&&Json.Str(routing,"toModel")!=benchmarkModel)
                        throw new Notice(L.T("rerouted"));
                }
                if(frame.ContainsKey("method") && frame.ContainsKey("id")) {
                    // This utility never approves a tool, permission or remote authentication request.
                    Write(new {id=frame["id"],error=new {code=-32601,message="Interactive requests are not supported"}});
                    throw new Notice(recovery?L.T("approval"):L.T("tempApproval"));
                }
                if(Json.Str(frame,"method")=="account/updated" && serial>=3)
                    throw new Notice(L.T("loginChanged"));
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
                        throw new Notice(L.T("expired"));
                    if(Json.Num(error,"code",0)==-32601||Json.Num(error,"code",0)==-32602)
                        throw new Notice(L.T("incompatible"),true);
                    if(method=="account/rateLimits/read")throw new Notice(L.T("quotaRead"));
                    if(method=="thread/start"&&benchmarkModel!="")throw new Notice(L.T("modelUnavailable"));
                    if(method=="thread/start")throw new Notice(L.T("readOnlyError"));
                    if(method=="thread/resume")throw new Notice(L.T("reopenFailed"));
                    if(method=="turn/start"&&benchmarkModel!="")throw new Notice(L.T("testRejected"));
                    if(method=="turn/start")throw new Notice(L.T("rejected"));
                    throw new Notice(L.T("offline"));
                }
                var r=Json.Child(frame,"result");
                if(r==null)throw new Notice(L.T("invalidResult"));
                return r;
            }
        }
        public Quota Read() {
            var a=Json.Child(Call("account/read",new { refreshToken=false },25),"account");
            if(Json.Str(a,"type")!="chatgpt")throw new Notice(L.T("needLogin"));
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
                throw new Notice(L.T("modelNotConfirmed"));
            if(model!=""){
                string returned=Json.Str(r,"reasoningEffort");
                if(effort!=""&&returned!=effort)throw new Notice(L.T("effortNotConfirmed"));
                if(SpeedModels.ValidEffort(returned))confirmedEffort=returned;
            }
            var th=Json.Child(r,"thread");
            var box=Json.Child(r,"sandbox");
            if(Json.Str(r,"modelProvider")!="openai" || Json.Str(r,"approvalPolicy")!="never" ||
               Json.Str(box,"type")!="readOnly" || object.Equals(Json.At(box,"networkAccess"),true) ||
               !object.Equals(Json.At(th,"ephemeral"),true) || Json.Str(th,"id")=="")
                throw new Notice(L.T("unsafeSession"));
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
            if(turnId=="")throw new Notice(L.T("noTurn"));
            var timer=Stopwatch.StartNew();
            while(true) {
                string status=Json.Str(turn,"status");
                if(status=="completed"){CompleteTurn(turn);return;}
                if(status=="failed"||status=="interrupted")throw new Notice(L.T("interruptedTurn"));
                var frame=early.Count!=0?early.Dequeue():ReadFrame(timer,original?0:100);
                var p=Json.Child(frame,"params");
                if(Json.Str(p,"threadId")!=target) continue;
                string method=Json.Str(frame,"method");
                if(method=="turn/completed" && Json.Str(Json.Child(p,"turn"),"id")==turnId) {
                    turn=Json.Child(p,"turn");
                    if(Json.Str(turn,"status")!="completed")throw new Notice(benchmarkModel==""?L.T("incomplete"):L.T("testFailed"));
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
