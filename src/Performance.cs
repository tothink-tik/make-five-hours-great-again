using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace AutoPilot {
    internal sealed class TurnSpeed {
        internal string Turn="",Model="",Effort="";
        internal string Label {get{return SpeedModels.ModelLabel(Model,Effort);}}
        internal long Output,Ms;
        internal bool Measured {get{return Output>0&&Ms>0;}}
        internal string Display {get{return Daily.Format(Output,Ms);}}
    }
    internal interface IMeasured {
        TurnSpeed Result {get;}
    }
    internal interface IBenchmark {
        void PrepareBenchmark(string model,string effort);
        List<SpeedModelInfo> ListSpeedModels();
    }
    // Usage events can arrive before the response to turn/start. Keep per-turn
    // counters so a cumulative thread total, other turn or duplicate event cannot inflate speed.
    internal sealed class TurnMeter {
        sealed class Slice { internal long Base,Total,Only; }
        readonly Dictionary<string,Slice> usage=new Dictionary<string,Slice>();
        readonly Stopwatch timer=Stopwatch.StartNew();
        readonly string thread;
        internal TurnMeter(string id){thread=id;}
        internal void Add(Map p) {
            if(Json.Str(p,"threadId")!=thread)return;
            string key=Json.Str(p,"turnId");
            if(key=="")return;
            var totals=Json.Child(p,"tokenUsage");
            long last=Json.Num(Json.Child(totals,"last"),"outputTokens",-1);
            long total=Json.Num(Json.Child(totals,"total"),"outputTokens",-1);
            if(last<0||last>100000000L||total>1000000000000L)return;
            Slice slice;
            if(!usage.TryGetValue(key,out slice)){
                if(usage.Count>=16)return;
                if(total>=0&&total<last)return;
                slice=new Slice{Base=total>=last?total-last:-1,Total=total,Only=last};usage.Add(key,slice);
            }else if(total>=last && slice.Base>=0 && total>slice.Total) slice.Total=total;
        }
        internal TurnSpeed Finish(Map turn) {
            timer.Stop();
            string id=Json.Str(turn,"id");
            var r=new TurnSpeed{Turn=id};
            Slice item;
            if(!usage.TryGetValue(id,out item))return r;
            long count=item.Base<0?item.Only:item.Total-item.Base;
            var ms=Json.Num(turn,"durationMs",0);
            if(ms<=0)ms=timer.ElapsedMilliseconds;
            if(count<=0||count>100000000L||ms<=0||ms>31536000000L)return r;
            r.Output=count;r.Ms=ms;return r;
        }
    }
    internal sealed partial class CodexSession:IMeasured,IBenchmark {
        TurnMeter meter;
        public TurnSpeed Result {get;private set;}
        public List<SpeedModelInfo> ListSpeedModels(){return SpeedModels.Read(Call);}
        public void PrepareBenchmark(string model,string effort=""){
            if(string.IsNullOrEmpty(model)||SpeedModels.Normalize(model)!=model)throw new Notice("测速模型 ID 无效。");
            if(effort!=""){
                if(!SpeedModels.ValidEffort(effort))throw new Notice("请选择有效的推理强度。");
                var info=ListSpeedModels().FirstOrDefault(m=>m.Id==model);
                if(info!=null&&!info.Supports(effort))throw new Notice("该模型不支持所选强度，请刷新可用模型。未发送请求。");
            }
            PreparePrivate(model,effort);
        }
        void CompleteTurn(Map t){
            if(meter!=null){Result=meter.Finish(t);Result.Model=benchmarkModel;Result.Effort=confirmedEffort;}
            meter=null;
        }
    }
    internal sealed partial class Controller {
        internal const string SpeedPrompt="请按顺序输出 001 到 120 的全部数字，以空格分隔，不添加其他文字。";
        internal bool Testing;
        internal string SpeedNote="";
        internal static bool TestAllowed(Quota q){
            return q!=null&&q.User!=""&&q.Allowed==true&&!q.Blocked&&
                (q.Five==null||q.Five.Left>0)&&(q.Week==null||q.Week.Left>0);
        }
        internal TurnSpeed MarkTurn(ISession session,string owner,string kind){
            var source=session as IMeasured;
            var speed=source==null?null:source.Result;
            State.Finish(owner,kind,speed,Now());
            if(speed!=null&&speed.Measured)State.Log(kind+(speed.Model==""?"":" · "+speed.Label+" · ")+"输出 "+speed.Output+" tokens，整轮均速 "+speed.Display+"。");
            return speed;
        }
        internal async Task Benchmark(){
            if(Faulted||Busy||State.Running||!TestAllowed(Latest))return;
            string owner=Latest.User;
            string model=SpeedModels.Normalize(State.SpeedModel);
            if(model==""){SpeedNote="请先填写有效的测速模型 ID。";Changed();return;}
            string effort=State.SpeedEffort;
            if(effort!=""&&!SpeedModels.ValidEffort(effort)){SpeedNote="请选择有效的推理强度。";Changed();return;}
            Busy=true;Testing=true;
            SpeedNote="正在测速 · "+model+" · "+SpeedModels.EffortName(effort)+"，等待只读回复…";
            cancel=new CancellationTokenSource();
            var token=cancel.Token;
            Changed();
            try{
                using(var source=await Task.Run(()=>SpeedSession(token))){
                    var bench=source as IBenchmark;
                    if(bench==null)throw new Notice("当前连接不支持测速。");
                    var q=await Task.Run(()=>source.Read());
                    token.ThrowIfCancellationRequested();
                    if(!TestAllowed(q)||q.User!=owner)throw new Notice("账号或额度已变化，本次未发送。");
                    await Task.Run(()=>bench.PrepareBenchmark(model,effort));
                    var fresh=await Task.Run(()=>source.Read());
                    token.ThrowIfCancellationRequested();
                    if(!TestAllowed(fresh)||fresh.User!=owner)throw new Notice("账号或额度已变化，本次未发送。");
                    Latest=fresh;State.Observe(fresh,Now());
                    await Task.Run(()=>{token.ThrowIfCancellationRequested();source.Send(SpeedPrompt);});
                    token.ThrowIfCancellationRequested();
                    var measured=source as IMeasured;
                    if(measured!=null&&measured.Result!=null&&(measured.Result.Model!=model||
                       (effort!=""&&measured.Result.Effort!=effort)))
                        throw new Notice("模型或推理强度与选择不一致，未计入统计。");
                    var speed=MarkTurn(source,owner,"测速");
                    SpeedNote=speed!=null&&speed.Measured?"本次 "+speed.Label+" · "+speed.Display+"　·　"+speed.Output+" tokens / "+(speed.Ms/1000.0).ToString("0.000")+" 秒":
                        "本次未收到完整输出用量，无法计算速度。";
                    if(speed==null||!speed.Measured)State.Log(SpeedNote);
                    if(!Persist())return;
                    try{
                        var after=await Task.Run(()=>source.Read());
                        token.ThrowIfCancellationRequested();
                        Apply(after,State.Observe(after,Now()));
                    }catch(OperationCanceledException){throw;}
                    catch{CheckAt=Now()+60;}
                }
            } catch(OperationCanceledException){SpeedNote="已停止等待。已经提交的请求可能仍会占用额度。";}
            catch(Exception ex){
                SpeedNote=Failure(ex)+" 本次不重试。";CheckAt=Now()+30;
                State.Log("测速 · "+model+" · "+SpeedModels.EffortName(effort)+" · "+SpeedNote);Persist();
            }
            finally{
                Busy=false;Testing=false;cancel.Dispose();cancel=null;
                if(!Faulted&&CheckAt<=0)CheckAt=Now()+60;
                KeepPhoneSchedule();
                Changed();
            }
        }
    }
}
