using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using AutoPilot;
using D=System.Collections.Generic.Dictionary<string,object>;

internal partial class Tests {
    const long T=1800000000;
    static int passed;
    static string output=Path.GetFullPath("build");
    static void Assert(bool b,string name) {
        if(!b)throw new Exception("FAILED: "+name);
        Console.WriteLine("ok "+(++passed)+"  "+name);
    }
    static bool Throws(Action a) {
        try{a();return false;}catch{return true;}
    }
    static Quota Q(long now=T) {
        return new Quota{At=now,User=Json.Fingerprint("user 1"),Plan="plus",Allowed=true,
            Five=new WindowInfo{Used=0,End=now+17995},Week=new WindowInfo{Used=12,End=now+80000}};
    }
    static Options Due() {return new Options{Enabled=true,User=Q().User,Anchor=T-7};}
    static void Rules() {
        var s=new Options();Quota q=Q();
        Assert(Engine.Decide(s,q,T).Kind==ActionKind.Observe,"never sends by default");
        Engine.Arm(s,q,T);
        Assert(Engine.Decide(s,q,T).Kind==ActionKind.Wait,"arming establishes first baseline");
        Assert(Engine.Decide(s,Q(T+100),T+100).Anchor==q.Five.End,"idle drifting timestamp keeps baseline");
        var active=Q(T+100);active.Five.Used=4;
        Assert(Engine.Decide(s,active,T+100).Anchor==active.Five.End,"manual usage moves real deadline");
        Assert(Engine.Decide(s,Q(q.Five.End),q.Five.End).Kind==ActionKind.Wait,"grace before re-read");
        Assert(Engine.Decide(s,Q(q.Five.End+5),q.Five.End+5).Kind==ActionKind.Send,"eligible after grace");
        Assert(Engine.Decide(Due(),Q(),T).Kind==ActionKind.Send,"reset is eligible");
        var slept=Due();slept.Anchor=T-75000;
        Assert(Engine.Decide(slept,Q(),T).Kind==ActionKind.Send,"resume after sleep");
        Action<string,Action<Quota>> no=(name,edit)=>{var x=Q();edit(x);Assert(Engine.Decide(Due(),x,T).Kind!=ActionKind.Send,name);};
        no("no ordinary usage permission",x=>x.Allowed=false);
        no("null permission",x=>x.Allowed=null);
        no("unknown plan",x=>x.Plan="unknown");
        no("server block",x=>x.Blocked=true);
        no("no week",x=>x.Week=null);
        no("no five-hour window",x=>x.Five=null);
        no("weekly exhausted",x=>x.Week.Used=100);
        no("five hours exhausted",x=>x.Five.Used=100);
        no("fresh manual activity",x=>x.Five.Used=1);
        no("expired week",x=>x.Week.End=T-1);
        no("stale reset timestamp",x=>x.Five.End=T-6);
        no("bad units",x=>x.Five.End=T*1000);
        no("stale read",x=>x.At=T-91);
        no("clock rollback",x=>x.At=T+300);
        no("unidentified user",x=>x.User="");
        no("changed account",x=>x.User="B");
        no("Pro not eligible",x=>x.Plan="prolite");
        var full=Q();full.Five.End=0;
        Assert(Engine.Decide(Due(),full,T).Kind==ActionKind.Send,"idle zero usage plus explicit permission after known deadline");
        var old=Due();old.LastAttempt=T-600;
        Assert(Engine.Decide(old,Q(),T).Kind==ActionKind.Hold,"cooldown after recent attempt");
        Assert(Engine.Decide(old,Q(T+17400),T+17400).Kind==ActionKind.Send,"re-check after cooldown");
        Assert(!Engine.CanArm(Q(),T+91),"stale snapshot cannot be armed");
        old=Due();old.LastBoundary=old.Anchor;
        Assert(Engine.Decide(old,Q(),T).Kind==ActionKind.Skip,"same boundary never repeated");
        old=Due();old.Message="  ";
        Assert(Engine.Decide(old,Q(),T).Kind!=ActionKind.Send,"empty prompt rejected");
        Assert(!Options.ValidMessage(new string('a',81))&&!Options.ValidMessage("a\nb"),"one line, max 80 chars");
        Assert(Clock.Remaining(18000)=="05:00:00"&&Clock.Remaining(-1)=="00:00:00","countdown formatting");
        Assert(!Engine.CanArm(null,T),"offline cannot arm");
        var a=new D{{"type","chatgpt"},{"planType","plus"},{"email","test@example.invalid"}};
        var l=new D{{"limitId","codex"},{"primary",new D{{"windowDurationMins",10080},{"usedPercent",23},{"resetsAt",T+500000}}},
          {"secondary",new D{{"windowDurationMins",300},{"usedPercent",10},{"resetsAt",T+7045}}}};
        var raw=new D{{"rateLimits",l},{"ordinaryUsageAllowed",true}};
        var parsed=Quota.Parse(a,raw,T);
        Assert(parsed.Five.Left==90&&parsed.Week.Left==77,"legacy response, reversed windows");
        raw["rateLimitsByLimitId"]=new D{{"codex",l}};
        raw["rateLimits"]=new D{{"limitId","other"}};
        Assert(Quota.Parse(a,raw,T).Five.Left==90,"select correct limit bucket");
        l["rateLimitReachedType"]="rate_limit_reached";
        Assert(Quota.Parse(a,raw,T).Blocked,"server reached flag");
        l["rateLimitReachedType"]=null;l["spendControlReached"]=true;
        Assert(Quota.Parse(a,raw,T).Blocked,"spend control");
        l["spendControlReached"]=false;
        ((D)l["secondary"])["usedPercent"]=101;
        Assert(Throws(()=>Quota.Parse(a,raw,T)),"bad percentage rejected");
        l["limitId"]="other";
        Assert(Throws(()=>Quota.Parse(a,raw,T)),"wrong bucket refused");
        Assert(Throws(()=>Quota.Parse(new D{{"type","apiKey"}},raw,T)),"API auth refused");
        var f=Path.Combine(output,"test-state-"+Guid.NewGuid().ToString("N"));
        var store=new Store(f);
        var record=Due();record.Message="中文 \"quoted\" / \\ OK";
        for(int i=0;i<80;i++)record.Log("entry"+i);
        store.Save(record);store.Save(record);var loaded=store.Load();
        Assert(loaded.History.Count==60 && loaded.Message==record.Message,"atomic save reload unicode and bounded log");
        File.WriteAllText(store.FileName,"{broken");
        Assert(Throws(()=>store.Load()),"corrupt file fails closed");
        File.Delete(store.FileName);Directory.Delete(f);
    }
    sealed class Stub:ISession {
        internal int Reads,Sends,Scans;
        internal bool Zero,Pro,ScanFails;
        internal Action Before=delegate{};
        internal bool Switch,Fail,FailAfter,Use,ExceptionBefore;
        internal long Now=T;
        internal bool Saved;
        public Quota Read() {
            Reads++;
            if(Reads==3&&FailAfter)throw new Notice("post");
            var q=Q(Now);
            if(Zero)q.Five.Used=100;
            if(Pro){q.Five=null;q.Plan="pro";}
            if(Reads>=2&&Switch)q.User="user B";
            if(Reads>=2&&Use)q.Five.Used=1;
            return q;
        }
        public Review Scan() {Scans++;if(ScanFails)throw new Notice("不能读取会话");return Review.Sample(Now);}
        public void Prepare() {if(ExceptionBefore)throw new Notice("prepare");Before();}
        public void Send(string text) {
            Sends++;if(!Saved)throw new Exception("not persisted");if(Fail)throw new Notice("failed");
        }
        public void Dispose(){}
    }
    static Controller Setup(Stub s) {
        return new Controller(Due(),o=>{if(o.LastAttempt>0)s.Saved=true;},t=>s){Now=()=>s.Now};
    }
    static void Integration() {
        var f=new Stub();var c=Setup(f);
        c.CheckAsync().Wait();
        Assert(f.Sends==1&&f.Saved&&f.Reads==3&&c.State.LastAttempt==T,"reserve, send, read again");
        for(int i=0;i<10;i++)c.CheckAsync().Wait();
        Assert(f.Sends==1,"repeated polls are idempotent");
        f.Now=T+18004;
        c.CheckAsync().Wait();
        Assert(f.Sends==2,"a later confirmed reset sends once more");
        f=new Stub{Switch=true};c=Setup(f);c.CheckAsync().Wait();
        Assert(f.Sends==0&&!c.State.Enabled,"changed account between reads disarms");
        f=new Stub{Use=true};c=Setup(f);c.CheckAsync().Wait();
        Assert(f.Sends==0,"user started before send");
        f=new Stub{ExceptionBefore=true};c=Setup(f);c.CheckAsync().Wait();
        Assert(f.Sends==0&&c.State.LastAttempt==0,"failed preflight makes no reservation");
        f=new Stub{Fail=true};c=Setup(f);c.CheckAsync().Wait();
        var resurrect=new Controller(Json.Serializer().Deserialize<Options>(Json.Serializer().Serialize(c.State)),v=>{},t=>f){Now=()=>T};
        resurrect.CheckAsync().Wait();
        Assert(f.Sends==1 && resurrect.State.LastAttempt==T,"dropped reply: no retry after restart");
        f=new Stub{FailAfter=true};c=Setup(f);c.CheckAsync().Wait();c.CheckAsync().Wait();
        Assert(f.Sends==1,"post-check failure no duplicate");
        f=new Stub();c=Setup(f);c.Save=o=>{throw new IOException();};c.CheckAsync().Wait();
        Assert(c.Faulted&&!c.State.Enabled&&f.Sends==0,"persistence failure aborts send");
        f=new Stub();c=Setup(f);f.Before=c.Pause;c.CheckAsync().Wait();
        Assert(f.Sends==0 && !c.State.Enabled,"pause while preparing");
        f=new Stub();c=Setup(f);var gate=new ManualResetEventSlim(false);f.Before=()=>gate.Wait(5000);
        var running=c.CheckAsync();var duplicate=c.CheckAsync();gate.Set();Task.WaitAll(running,duplicate);
        Assert(f.Sends==1,"concurrent manual refresh blocked");
    }
    static void Watch() {
        int notices=0;
        var f=new Stub();
        var opt=new Options();
        var c=new Controller(opt,s=>{},t=>f){Now=()=>f.Now};
        c.Alert=m=>notices++;
        c.CheckAsync().Wait();
        c.StartHourly(false).Wait();
        Assert(notices==1&&c.CheckAt==T+3600&&f.Scans==0,"notify on startup when remaining > 0");
        f.Now+=3599;c.CheckAsync().Wait();
        Assert(notices==1&&c.CheckAt==T+3600,"manual refresh does not duplicate or delay");
        f.Now++;c.CheckAsync().Wait();
        Assert(notices==2&&c.CheckAt==T+7200,"one full hour triggers one notice");
        f.Now+=3600;f.Zero=true;c.CheckAsync().Wait();
        Assert(notices==2&&f.Sends==0,"no balance, no alert or send");
        c.Pause();c.StartHourly(true).Wait();
        Assert(f.Scans==1&&notices==3&&c.Recent.Interrupted==1,"task notification even with zero balance");
        f.Pro=true;f.Now+=3600*8;c.CheckAsync().Wait();
        Assert(notices==4&&f.Scans==2&&f.Sends==0,"Pro task scan after sleep with no backlog");
        f.ScanFails=true;f.Now+=3600;c.CheckAsync().Wait();
        Assert(notices==4&&c.Recent==null&&c.ScanError!="","scan failure does not reuse stale data");
        f.Pro=false;f.Zero=false;f.Now+=3600;c.CheckAsync().Wait();
        Assert(notices==5,"remaining balance still notified after scan failure");
        f.Switch=true;f.Now+=3600;c.CheckAsync().Wait();
        Assert(!opt.Hourly&&!opt.Enabled&&notices==5&&f.Sends==0,"account switch disables hourly mode");
        f.Switch=false;f.ScanFails=false;
        c.ScanOnly().Wait();
        Assert(c.Recent.Tasks.Count==2&&notices==5&&f.Sends==0,"manual scan does not submit a turn");
        bool lean=true;
        var r=Review.Get((method,p,timeout)=>{
            string s=Json.Serializer().Serialize(p);
            if(method=="thread/list"){
                lean &= s.Contains("useStateDbOnly")&&s.Contains("updated_at");
                var threads=new List<D>();
                foreach(var id in new[]{"active","interrupted","failed","inProgress","completed","unknown","temporary"})
                    threads.Add(new D{{"id",id},{"status",new D{{"type",id=="active"?"active":"notLoaded"}}},{"preview","SECRET PREVIEW"},{"name","Title\n"+id},{"ephemeral",id=="temporary"}});
                return new D{{"data",threads}};
            }
            var detail=Json.Serializer().Deserialize<D>(s);
            lean &= method=="thread/turns/list"&&s.Contains("notLoaded")&&Json.Num(detail,"limit",0)==1&&Json.Str(detail,"sortDirection")=="desc";
            return new D{{"data",new[]{new D{{"status",Json.Str(detail,"threadId")}},new D{{"status","interrupted"}}}}};
        });
        Assert(lean&&r.Seen==6&&r.Unknown==1&&r.Interrupted==1&&r.Failed==1,"only newest interrupted/failed turns count");
        Assert(!r.Tasks[0].Title.Contains("SECRET")&&!r.Tasks[0].Title.Contains("\n"),"discard previews and title control characters");
    }
    sealed class BatchFixture:ISession,IRecovery {
        internal int Reads,Prepares;
        internal string Trigger="";
        internal readonly List<string> Done=new List<string>();
        public Quota Read() {
            Reads++;
            var q=Q();
            if(Reads==3 && Trigger=="switch")q.User="other";
            if(Reads==3 && Trigger=="week")q.Week.Used=100;
            return q;
        }
        public Review Scan() {
            var r=new Review{Seen=4};
            foreach(string id in new[]{"one","two","manual","unknown"})
                r.Tasks.Add(new Candidate{Id=id,Turn="turn-"+id,Status=id=="manual"?"interrupted":"failed",
                    Code=id=="unknown"?"other":"usageLimitExceeded",Finished=T-30-r.Tasks.Count});
            return r;
        }
        public bool Reopen(Candidate c){Prepares++;return true;}
        internal readonly List<string> Prompts=new List<string>();
        public bool Continue(Candidate c,string prompt){Prompts.Add(prompt);Done.Add(c.Id);return true;}
        public void Send(string text){throw new Exception("No check-in allowed.");}
        public void Prepare(){throw new Exception("No new threads.");}
        public void Dispose(){}
    }
    static void Recovery() {
        foreach(string which in new[]{"all","switch","week","storage"}) {
            var f=new BatchFixture{Trigger=which};
            var state=new Options{Recover=true,User=Q().User,LimitedEnd=T-6};
            SelectFor(state,"one","two","manual","unknown");
            var ctl=new Controller(state,s=>{if(which=="storage")throw new IOException();},t=>f){Now=()=>T};
            ctl.CheckAsync().Wait();
            if(which=="all") Assert(string.Join(",",f.Done)=="one,two"&&f.Reads==4&&f.Prepares==2,"multiple conversations in order with quota rechecks");
            if(which=="switch")Assert(f.Done.Count==1&&!state.Running,"account switch mid-batch");
            if(which=="week")Assert(f.Done.Count==1&&state.LimitedEnd>0,"weekly balance rechecked before next resume");
            if(which=="storage")Assert(f.Done.Count==0&&ctl.Faulted,"failed reservation aborts recovery");
        }
        var opt=new Options{Recover=true,User=Q().User,LimitedEnd=T-10};
        SelectFor(opt,"id1");
        var item=new Candidate{Id="id1",Turn="turn",Status="failed",Code="usageLimitExceeded",Finished=T-200};
        Assert(RestoreRules.Eligible(opt,item),"only a confirmed usage limit error in this window is eligible");
        foreach(var code in new[]{"","contextWindowExceeded","sessionBudgetExceeded","rateLimitExceeded","unauthorized","badRequest","sandboxError","other"}){
            item.Code=code;Assert(!RestoreRules.Eligible(opt,item),"ignore error "+code);
        }
        item.Code="usageLimitExceeded";item.Status="interrupted";
        Assert(!RestoreRules.Eligible(opt,item),"no automatic action on user interruption");
        item.Status="failed";item.Finished=0;
        Assert(!RestoreRules.Eligible(opt,item),"missing failure timestamp");
        item.Finished=T-18999;
        Assert(!RestoreRules.Eligible(opt,item),"old failure ignored");
        item.Finished=T;
        Assert(!RestoreRules.Eligible(opt,item),"later unrelated failure ignored");
        item.Finished=T-100;
        opt.Handled.Add(item.Ticket(opt.User));
        Assert(!RestoreRules.Eligible(opt,item),"per-turn reservation survives subsequent windows");
        var q=Q();q.Five.Used=17;Assert(RestoreRules.Available(opt,q,T),"partly used renewed window can still resume");
        q.Allowed=null;Assert(!RestoreRules.Available(opt,q,T),"unknown permission blocks resume");
        q.Allowed=true;q.Week.Used=100;Assert(!RestoreRules.Available(opt,q,T),"week blocks resume");
        q.Week.Used=0;q.Five.Used=100;
        Assert(!RestoreRules.Available(opt,q,T)&&RestoreRules.Exhausted(q,T),"detect exhausted five hours");
        q.Five.Used=0;q.User="another";Assert(!RestoreRules.Available(opt,q,T),"account change blocks recovery");
        Assert(!RestoreRules.Available(opt,Q(T+18000),T+18000),"long sleep never replays old failures");
        var fresh=Q();fresh.Five.Used=100;fresh.Five.End=T+300;
        var obs=new Controller(new Options(),v=>{},t=>new Stub()){Now=()=>T,Latest=fresh};
        Assert(Throws(()=>obs.ArmRecovery()),"no arm with empty queue");
        obs.State.Select(fresh.User,new List<Pick>{Pick.For(fresh.User,"id1",2,T-10)},"继续");
        obs.ArmRecovery();
        Assert(obs.State.Recover&&!obs.State.Enabled&&obs.State.LimitedEnd==T+300&&obs.CheckAt==T+305,"one-click recovery while blocked schedules at reset");
        obs.Pause();Assert(!obs.State.Running&&obs.State.LimitedEnd==0,"turning recovery off discards pending window");
        var dir=Path.Combine(output,"recover-test-"+Guid.NewGuid().ToString("N"));
        var store=new Store(dir);Directory.CreateDirectory(dir);
        string log=Path.Combine(dir,"resumed.txt");
        var exe=Path.Combine(output,"codex.exe");
        foreach(var kind in new[]{"restore","restore-manual","restore-rate","restore-race","restore-archive","restore-unsafe","restore-drop","restore-approval"}) {
            Environment.SetEnvironmentVariable("AUTOPILOT_TEST_CASE",kind);
            var settings=new Options {Recover=true,LimitedEnd=Clock.Now-10,User=Json.Fingerprint("test\nabc@example.invalid")};
            SelectFor(settings,"original-test");
            var c=new Controller(settings,store.Save,t=>new CodexSession(exe,dir,t,true));
            c.CheckAsync().Wait();
            bool expect=kind=="restore"||kind=="restore-drop"||kind=="restore-approval";
            bool finalChange=kind=="restore-race"||kind=="restore-archive";
            Assert((File.Exists(log)&&File.ReadAllText(log)=="1")==expect&&settings.Handled.Count==(expect||finalChange?1:0)&&c.Recent!=null,"real protocol guard: "+kind);
            if(finalChange)Assert(settings.History.Exists(x=>x.Contains("未发送，已跳过"))&&!File.Exists(log),"change after reservation is an explicit skip");
            if(kind=="restore")Assert(c.View.Title=="原会话续跑完成","exact text and thread identity confirmed by server");
            if(expect) {
                var back=store.Load();back.LimitedEnd=Clock.Now-10;
                var c2=new Controller(back,store.Save,t=>new CodexSession(exe,dir,t,true));
                c2.CheckAsync().Wait();
                Assert(File.ReadAllText(log)=="1","no duplicate across restart "+kind);
                File.Delete(log);
            }
        }
        Environment.SetEnvironmentVariable("AUTOPILOT_TEST_CASE",null);
        File.Delete(store.FileName);Directory.Delete(dir);
    }
    static void Protocol() {
        var path=Path.Combine(output,"codex.exe");
        if(!File.Exists(path))throw new Exception("Missing fake CLI");
        foreach(string test in new[]{"ok","early","key","drop","fail","unsafe","err","prompt"}) {
            Environment.SetEnvironmentVariable("AUTOPILOT_TEST_CASE",test);
            bool success=false;string detail="";
            try{
                using(var cli=new CodexSession(path,output,CancellationToken.None)){
                    cli.Read();cli.Prepare();cli.Read();cli.Send("请只回复 OK。");cli.Read();success=true;
                }
            } catch(Notice n){detail=n.Message; if(test=="ok"||test=="early")Console.WriteLine(detail);}
            Assert(success==(test=="ok"||test=="early")&&!detail.Contains("SECRET_VALUE"),"JSONL protocol "+test);
        }
        Environment.SetEnvironmentVariable("AUTOPILOT_TEST_CASE",null);
    }
    static void EndToEnd() {
        var store=new Store(Path.Combine(output,"进程 测试-"+Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(store.Folder);
        var exe=Path.Combine(store.Folder,"codex.exe");
        var tally=Path.Combine(store.Folder,"fixture-attempts.txt");
        File.Copy(Path.Combine(output,"codex.exe"),exe);
        Environment.SetEnvironmentVariable("AUTOPILOT_TEST_CASE","e2e");
        try {
            Func<Controller> launch=()=>new Controller(store.Load(),store.Save,t=>new CodexSession(exe,store.Folder,t));
            var c=launch();
            c.CheckAsync().Wait();
            Assert(!File.Exists(tally)&&c.Latest!=null,"real pipe transport, no send at launch");
            c.Enable();
            Assert(store.Load().Anchor>Clock.Now,"future baseline retained");
            // Fast-forward the saved cycle. This fixture never opens a live account.
            c.State.Anchor=Clock.Now-10;store.Save(c.State);
            c=launch();c.CheckAsync().Wait();
            Assert(File.ReadAllText(tally)=="1"&&c.State.LastOutcome.Contains("消息已送达"),"real pipe: one turn and verified after-read");
            var raw=File.ReadAllText(store.FileName);
            Assert(!raw.Contains("abc@example.invalid")&&!raw.Contains("accountId"),"saved state excludes raw identity");
            c=launch();c.CheckAsync().Wait();c.CheckAsync().Wait();
            Assert(File.ReadAllText(tally)=="1","restart and refresh do not replay");
            c.State.LastAttempt=Clock.Now-18010;c.State.LastBoundary=Clock.Now-18020;
            c.State.Anchor=Clock.Now-10;store.Save(c.State);
            c=launch();c.CheckAsync().Wait();
            Assert(File.ReadAllText(tally)=="11","second boundary contributes exactly one turn");
            c.Pause();c=launch();c.CheckAsync().Wait();
            Assert(!c.State.Enabled&&File.ReadAllText(tally)=="11","pause persisted");
        }finally {
            Environment.SetEnvironmentVariable("AUTOPILOT_TEST_CASE",null);
            File.Delete(store.FileName);File.Delete(tally);File.Delete(exe);Directory.Delete(store.Folder);
        }
    }
    static void Capture(Dashboard d,string name,double scale=1) {
        var root=(FrameworkElement)d.Win.Content;
        double w=d.Win.Width,h=d.Win.Height;
        root.Measure(new Size(w,h));root.Arrange(new Rect(0,0,w,h));root.UpdateLayout();
        var img=new RenderTargetBitmap((int)Math.Ceiling(w*scale),(int)Math.Ceiling(h*scale),96*scale,96*scale,PixelFormats.Pbgra32);
        img.Render(root);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(img));
        using(var file=File.Create(Path.Combine(output,name+".png")))png.Save(file);
    }
    static void WaitFor(Task task) {
        if(!task.IsCompleted) {
            var frame=new DispatcherFrame();

            var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(10)};
            timer.Tick+=delegate{if(task.IsCompleted){timer.Stop();frame.Continue=false;}};
            timer.Start();Dispatcher.PushFrame(frame);
        }
        task.GetAwaiter().GetResult();
    }
    static void UI() {
        var app=new Application();
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(Dispatcher.CurrentDispatcher));
        var c=new Controller(new Options(),v=>{},t=>{throw new Notice("offline");});
        var d=new Dashboard(c,false);
        d.Win.Width=660;d.Win.Height=798;
        var q=Q(Clock.Now);q.Five.End=q.At+8393;q.Five.Used=27;q.Week.Used=33;
        c.Latest=q;c.View=Engine.Decide(c.State,q,Clock.Now);c.Changed();
        Capture(d,"plus");
        Assert(d.Btn("Toggle").Content.ToString()=="选择续跑对话","empty queue opens picker");
        c.State.Select(q.User,new List<Pick>{Pick.For(q.User,"id1",3,q.At)},"继续");d.Render();
        Assert(d.Win.Title=="让五小时再次伟大"&&d.Txt("ProductName").Text==d.Win.Title&&d.Txt("ProductVersion").Text==Brand.Version,"display name and release version");
        Assert(d.Btn("Toggle").IsEnabled&&d.Txt("FiveLeft").Text=="73%","Plus UI allows opt-in");
        d.Btn("Toggle").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(c.State.Recover&&!c.State.Enabled&&d.Btn("Toggle").Content.ToString()=="关闭自动续跑","recovery enabled with a single click");
        c.Pause();d.BeginDemo();Capture(d,"resume-wait");
        WaitFor(d.AdvanceDemo(6));WaitFor(d.AdvanceDemo(7));
        Assert(d.Offline.Count==1 && d.Sim.State.Handled.Count==1 && d.Sim.State.Recover,"demo restores only quota failure");
        Capture(d,"resume-done");d.EndDemo();
        d.Btn("AutoTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        d.OpenSheet("ConfirmBox","开启自动打卡");Capture(d,"confirm");d.Confirm();
        Assert(c.State.Enabled&&d.Prompt.IsReadOnly&&!d.Btn("Demo").IsEnabled,"arming locks message");
        Capture(d,"on",1.25);c.Pause();
        d.OpenSheet("ConfigBox","设置");Capture(d,"settings");d.CloseSheet();
        d.OpenSheet("LogBox","打卡记录");Capture(d,"log");d.CloseSheet();
        q.Plan="prolite";q.Five=null;c.View=Engine.Decide(c.State,q,Clock.Now);d.Render();
        Capture(d,"pro");
        Assert(!d.Btn("Toggle").IsEnabled&&d.Txt("Counter").Text.Contains("无五小时"),"Pro read only");
        d.Btn("WatchTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        d.El<CheckBox>("ScanOption").IsChecked=true;
        Assert(d.Prompt.Visibility==Visibility.Collapsed&&d.Btn("Toggle").IsEnabled,"hourly tab and task option on Pro");
        d.Btn("AutoTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        d.BeginDemo();Capture(d,"demo");
        WaitFor(d.AdvanceDemo(6));WaitFor(d.AdvanceDemo(7));
        Capture(d,"done");
        Assert(d.Offline.Count==1&&!c.State.Enabled,"demo sends exactly once, isolated from live state");
        d.Btn("Tasks").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        WaitFor(d.Active.ScanOnly());Capture(d,"tasks");
        Assert(d.El<TextBox>("TaskRows").Text.Contains("中断")&&d.El<TextBox>("TaskRows").Text.Contains("额度耗尽"),"interrupted and failed displayed");
        d.CloseSheet();d.EndDemo();Assert(c.Latest.Plan=="prolite"&&!d.Demonstrating,"return to real account");
        q.Plan="plus";q.Five=new WindowInfo{Used=14,End=Clock.Now+8114};
        d.Btn("WatchTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Capture(d,"watch");
        d.Btn("AutoTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        c.Latest=null;c.View=new Decision(ActionKind.Hold,"暂时无法检查","找不到 Codex CLI，请在设置中选择官方 codex.exe。",0,0);d.Render();Capture(d,"error");
        Assert(!d.Btn("Toggle").IsEnabled,"disconnected UI cannot start");
        d.Win.Width=550;d.Win.Height=620;d.BeginDemo();Capture(d,"small",1.5);
        FeaturesUI();
        EnglishScreenshots();
        Localization();
        app.Shutdown();
    }
    [STAThread]
    static int Main(){
        Console.OutputEncoding=new UTF8Encoding(false);
        try{EnglishDefaults();L.Use("zh-CN");Rules();Integration();Watch();Protocol();EndToEnd();Recovery();Features();UI();Console.WriteLine("PASS "+passed);return 0;}
        catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
