using System;
using System.Threading;
using System.Threading.Tasks;

namespace AutoPilot {
    // All state changes execute on the caller's UI synchronization context.
    // The session is short-lived and each request is bounded by a timeout.
    internal sealed partial class Controller {
        internal readonly Options State;
        internal Quota Latest;
        internal Review Recent;
        internal string ScanError="";
        internal long ScannedAt;
        internal Decision View;
        internal long CheckAt;
        internal bool Busy,Faulted,Reserved;
        internal Action Changed=delegate {};
        internal Action<string> Alert=delegate {};
        internal Func<CancellationToken,ISession> Connect;
        internal Func<long> Now=()=>Clock.Now;
        internal Action<Options> Save;
        int failures;
        CancellationTokenSource cancel;
        internal Controller(Options state,Action<Options> save,Func<CancellationToken,ISession> source) {
            State=state;Save=save;Connect=source;
        }
        internal bool Persist() {
            try {Save(State);return true;}
            catch {
                Faulted=true;State.Stop();State.PhoneEnabled=false;CheckAt=0;
                View=new Decision(ActionKind.Hold,"无法保存本机记录","已停止发送。请确认本地应用数据目录可写。",0,0);
                Changed();return false;
            }
        }
        internal void Cancel() {
            if(cancel!=null)cancel.Cancel();
        }
        internal void Pause() {
            string mode=State.Hourly?"每小时检查":State.Recover?"自动续跑":"自动打卡";
            Cancel();State.Stop();State.Log(mode+"已关闭。");
            View=new Decision(ActionKind.Observe,mode+"已关闭",Reserved?"已提交的操作可能已经生效，请检查原会话。":State.PhoneEnabled?"已选对话的 Telegram 完成通知仍在运行。":"不会自动发送消息。",Now()+900,0);
            CheckAt=View.NextCheck;KeepPhoneSchedule();
            Persist();Changed();
        }
        internal async Task StartHourly(bool scan) {
            if(Faulted||Busy||State.Running||Latest==null||Latest.User=="")throw new Notice("请先连接 Codex。");
            State.User=Latest.User;State.Enabled=false;State.Hourly=true;State.ScanRecent=scan;
            State.NextHourly=0;State.Anchor=0;
            State.Log(scan?"已开启每小时提醒和中断任务检查。":"已开启每小时额度提醒。");
            if(Persist())await CheckAsync();
        }
        internal async Task ScanOnly() {
            if(Busy)return;
            Busy=true;ScanError="";Recent=null;
            cancel=new CancellationTokenSource();
            var token=cancel.Token;
            Changed();
            try {
                using(var source=await Task.Run(()=>Connect(token))){
                    await ReadRecent(source,token);
                }
            }catch(OperationCanceledException){}
            catch(Exception e){ScanError=Failure(e);}
            finally {Busy=false;cancel.Dispose();cancel=null;Changed();}
        }
        internal async Task<Review> Choices(bool expand=false){
            if(Busy||Faulted)throw new Notice("请等待当前操作完成。");
            Busy=true;cancel=new CancellationTokenSource();
            var token=cancel.Token;
            Changed();
            try{
                using(var source=await Task.Run(()=>Connect(token))){
                    var q=await Task.Run(()=>source.Read());token.ThrowIfCancellationRequested();
                    if(string.IsNullOrEmpty(q.User))throw new Notice("请先登录并确认账号。");
                    if(State.Running&&State.User!=q.User)throw new Notice("登录账号已变化，请先刷新额度。");
                    if(!State.Running)Apply(q,State.Observe(q,Now()));
                    else Latest=q;
                    var list=await Task.Run(()=>ScanSelected(source,q.User,false,expand));
                    token.ThrowIfCancellationRequested();
                    return list;
                }
            } catch(Notice){throw;}
            catch{throw new Notice("无法读取对话，请确认 CLI 和登录状态。");}
            finally{Busy=false;cancel.Dispose();cancel=null;Changed();}
        }
        async Task ReadRecent(ISession source,CancellationToken token) {
            try {
                var report=await Task.Run(()=>source.Scan());
                token.ThrowIfCancellationRequested();
                Recent=report;ScannedAt=Now();ScanError="";
            } catch(Notice e){ScanError=e.Message;Recent=null;}
        }
        async Task HourlyCheck(Quota q,CancellationToken token) {
            if(!State.Hourly||State.Enabled||View.Kind!=ActionKind.Observe)return;
            long now=Now();
            if(State.NextHourly>now && State.NextHourly<=now+3600) {
                CheckAt=State.NextHourly;
                return;
            }
            if(State.ScanRecent) {
                Show("正在检查最近会话","只判断最近一轮的状态，不会恢复或重跑任务。");
                await ReadRecent(client,token);
            }
            token.ThrowIfCancellationRequested();
            bool positive=q.Five!=null && q.Five.Left>0 && (q.Five.End==0 || Engine.ValidEnd(q.Five,Now(),Engine.Period));
            string line=q.Five==null?"没有五小时窗口":q.Five.End!=0&&!Engine.ValidEnd(q.Five,Now(),Engine.Period)?"五小时数据待刷新":"五小时剩余 "+q.Five.Left+"%";
            if(q.Week!=null)line+="，周剩余 "+q.Week.Left+"%";
            if(positive && (q.Week==null || q.Week.Left==0 || q.Blocked || q.Allowed!=true))line+="，暂未确认可用";
            bool found=State.ScanRecent&&Recent!=null&&Recent.Tasks.Count!=0;
            if(State.ScanRecent)line+="。"+(Recent==null?"任务检查失败":Recent.Summary);
            State.NextHourly=now+3600;CheckAt=State.NextHourly;
            State.Log(line+"。");
            if(!Persist())return;
            Show("每小时检查已开启",line+"。");
            if(positive||found)Alert(line+"。");
        }
        internal void Enable() {
            if(Faulted||Busy||State.Running||Latest==null)throw new Notice("请先等待检查完成。");
            Engine.Arm(State,Latest,Now());
            State.Log("自动打卡已开启，预计 "+Clock.Local(State.Anchor,"MM-dd HH:mm:ss")+" 重置。");
            Apply(Latest,true);
        }
        void Apply(Quota q,bool forceSave) {
            if(Latest!=null&&q.User!=Latest.User){Recent=null;ScannedAt=0;SpeedNote="";}
            if(State.PhoneEnabled&&State.PhoneOwner!=q.User){
                State.PhoneEnabled=false;State.Log("账号变更，已停止手机通知。");forceSave=true;
            }
            Latest=q;
            var d=Engine.Decide(State,q,Now());
            if(d.Kind==ActionKind.Disconnect) {
                State.Stop();State.Log(d.Title+"，已停止自动操作。");forceSave=true;
            }
            if(d.Kind==ActionKind.Skip) {
                State.Log(d.Detail);forceSave=true;
            }
            if(State.Anchor!=d.Anchor){State.Anchor=d.Anchor;forceSave=true;}
            View=d;CheckAt=d.NextCheck;if(client==null)KeepPhoneSchedule();
            if(forceSave)Persist();
            Changed();
        }
        void Show(string title,string detail) {
            View=new Decision(ActionKind.Wait,title,detail,CheckAt,State.Anchor);
            Changed();
        }
        static string Failure(Exception e) {
            return e is Notice ? e.Message : "与 Codex 通信失败，请检查 CLI 路径和网络。";
        }
        ISession client;
        internal async Task CheckAsync() {
            if(Busy||Faulted)return;
            Busy=true;Reserved=false;CheckAt=0;
            cancel=new CancellationTokenSource();
            CancellationToken token=cancel.Token;
            await CheckCore(token);
            if(!Faulted&&!token.IsCancellationRequested)await CheckPhone(token);
            if(client!=null) {
                await Task.Run(()=>client.Dispose());
                client=null;
            }
            Busy=false;Reserved=false;
            cancel.Dispose();cancel=null;
            Changed();
        }
        async Task CheckCore(CancellationToken token) {
            bool completed=false;
            try {
                Show("正在检查额度","通过本机 Codex CLI 读取最新状态。");
                client=await Task.Run(()=>Connect(token));
                token.ThrowIfCancellationRequested();
                Quota q=await Task.Run(()=>client.Read());
                token.ThrowIfCancellationRequested();
                if(State.Recover){await RecoveryCheck(q,token);failures=0;return;}
                Apply(q,State.Observe(q,Now()));
                if(!Faulted&&State.Hourly) {await HourlyCheck(q,token);failures=0;return;}
                if(Faulted||View.Kind!=ActionKind.Send) {failures=0;return;}
                await Task.Run(()=>client.Prepare());
                token.ThrowIfCancellationRequested();
                // A user could have started work, switched accounts or paused while we prepared.
                var fresh=await Task.Run(()=>client.Read());
                token.ThrowIfCancellationRequested();
                Apply(fresh,State.Observe(fresh,Now()));
                if(Faulted||View.Kind!=ActionKind.Send) {failures=0;return;}
                token.ThrowIfCancellationRequested();
                string text=State.Message;
                Engine.Reserve(State,View,fresh,Now());
                if(!Persist())return;
                Reserved=true;
                Show("正在发送一句话","本轮已登记，超时也不会重复提交。");
                await Task.Run(()=>{token.ThrowIfCancellationRequested();client.Send(text);});
                completed=true;
                MarkTurn(client,State.User,"打卡");
                failures=0;
                State.LastOutcome="Codex 已完成回复，等待核对重置时间。";
                State.Log(State.LastOutcome);
                if(!Persist()||token.IsCancellationRequested)return;
                Show("消息已送达","正在向服务端核对下一次重置时间。");
                var after=await Task.Run(()=>client.Read());
                token.ThrowIfCancellationRequested();
                Apply(after,State.Observe(after,Now()));
                if(Faulted||!State.Enabled||after.User!=State.User)return;
                bool valid=Engine.ValidEnd(after.Five,Now(),Engine.Period)&&after.Five.End>State.LastBoundary;
                if(valid) {
                    State.Anchor=after.Five.End;
                    if(after.Five.End==fresh.Five.End) State.Log("发信前后读到的时间相同，无法判断消息是否启动了计时。");
                }
                string summary=valid?
                    "服务端显示下次重置为 "+Clock.Local(after.Five.End,"MM-dd HH:mm:ss")+"。" :
                    "暂未获得下一次重置时间，稍后只查额度。";
                State.LastOutcome="消息已送达。"+summary;State.Log(summary);
                CheckAt=Math.Min(CheckAt,Now()+45);
                if(!Persist())return;
                Show("消息已送达",summary);
                if(State.Notifications)Alert(State.LastOutcome);
            } catch(OperationCanceledException) {
                // Pause/exit is explicit. Keep an existing reservation even on cancellation.
            } catch(Exception e) {
                if(token.IsCancellationRequested||Faulted)return;
                failures=Math.Min(failures+1,5);
                string info=Failure(e);
                if(Reserved) {
                    State.LastOutcome=completed?"消息已送达，未能核对新时间。":"发送未确认，本轮不再重试。";
                    State.Log(State.LastOutcome);
                    if(State.Notifications)Alert(State.LastOutcome);
                } else if(failures==1)State.Log(info);
                if(!Persist())return;
                Latest=null;
                CheckAt=Now()+Math.Min(600,30*(1<<(failures-1)));
                View=new Decision(ActionKind.Hold,Reserved?State.LastOutcome:"暂时无法检查",info,CheckAt,State.Anchor);
            }
        }
    }

    // Uses the same Controller and parser as the live client. Has no process or IO dependencies.
    internal sealed class DemoSession:ISession, IRecovery, IMeasured {
        public TurnSpeed Result {get{return new TurnSpeed{Turn="demo-output",Output=192,Ms=4800};}}
        internal bool ResumeDemo=false;
        public bool Reopen(Candidate c){return c.QuotaStop;}
        public bool Continue(Candidate c,string prompt) {if(!c.QuotaStop||!Options.ValidPrompt(prompt))throw new Notice("模拟任务不匹配");Count++;return true;}
        internal long Time,Reset;
        internal int Count;
        internal DemoSession(long start) {Time=start;Reset=start+6;}
        public Quota Read() {
            var schema=Json.Serializer();
            bool reset=Time>=Reset;
            string data=schema.Serialize(new {ordinaryUsageAllowed=true,accountId="offline",
                rateLimitsByLimitId=new {codex=new {limitId="codex",planType="plus",
                primary=new {windowDurationMins=300,usedPercent=reset?(Count>0?1:0):(ResumeDemo?100:93),resetsAt=reset?Reset+18005:Reset},
                secondary=new {windowDurationMins=10080,usedPercent=36,resetsAt=Reset+250000}}}});
            return Quota.Parse(new System.Collections.Generic.Dictionary<string,object> {{"type","chatgpt"},{"planType","plus"}},
                schema.Deserialize<System.Collections.Generic.Dictionary<string,object>>(data),Time);
        }
        public Review Scan() {return Review.Sample(ResumeDemo?Reset-6:Time);}
        public void Prepare() {}
        public void Send(string text) {Count++;}
        public void Dispose() {}
    }
}
