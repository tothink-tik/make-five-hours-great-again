using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using AutoPilot;
using D=System.Collections.Generic.Dictionary<string,object>;

internal partial class Tests {
    static readonly string FakeToken="123456789:"+new string('X',35);
    const string FakeChat="88992345677";
    static void SelectFor(Options s,params string[] ids) {
        s.Select(s.User,ids.Select(id=>Pick.For(s.User,id,2,T-120)).ToList(),"继续");
    }
    static D Update(string thread,string turn,long last,long total){
        return new D{{"threadId",thread},{"turnId",turn},{"tokenUsage",new D{
            {"last",new D{{"outputTokens",last}}},{"total",new D{{"outputTokens",total}}}}}};
    }
    static D BotAck(){
        return new D{{"ok",true},{"result",new D{{"message_id",121},{"chat",new D{{"id",long.Parse(FakeChat)}}}}}};
    }
    sealed class NewFixture:ISession,IRecovery,IBenchmark,IMeasured {
        internal long At=T;
        internal Quota Preview;
        internal int Reads,Sends,Prepares,Resumes;
        internal bool Block,Switch,Missing,Pro;
        internal readonly List<Candidate> Choices=new List<Candidate>();
        public TurnSpeed Result {get;private set;}
        public Quota Read(){
            Reads++;
            if(Preview!=null)return Preview;
            var q=Q(At);q.Five.Used=62;
            if(Pro){q.Plan="pro";q.Five=null;}
            if(Block&&Reads>=2)q.Allowed=false;
            if(Switch&&Reads>=2)q.User=Json.Fingerprint("other");
            return q;
        }
        public Review Scan(){
            var r=new Review{Seen=Choices.Count};r.Dialogs.AddRange(Choices);
            r.Tasks.AddRange(Choices.Where(t=>t.Status=="interrupted"||t.Status=="failed"));
            return r;
        }
        public void Prepare(){throw new Exception();}
        public string Chosen="",Strength="";
        public List<SpeedModelInfo> ListSpeedModels(){return new List<SpeedModelInfo>{
            new SpeedModelInfo("gpt-6.2-sol",SpeedModels.CommonEfforts),
            new SpeedModelInfo("gpt-6.3-astra","low","medium","high"),
            new SpeedModelInfo("gpt-6-sol","low","medium","high","xhigh")};}
        public void PrepareBenchmark(string model,string effort){Chosen=model;Strength=effort;Prepares++;}
        public void Send(string value){
            if(value!=Controller.SpeedPrompt||Prepares!=1)throw new Exception();
            Sends++;Result=new TurnSpeed{Turn="test-speed",Model=Chosen,Effort=Strength==""?"ultra":Strength,Output=Missing?0:120,Ms=3000};
        }
        public bool Reopen(Candidate item){return item.QuotaStop;}
        public bool Continue(Candidate item,string text){
            Resumes++;Result=new TurnSpeed{Turn="new-turn",Output=120,Ms=2000};return true;
        }
        public void Dispose(){}
    }
    static void ModelChecks(){
        Assert(new Options().SpeedModel=="gpt-6.2-sol"&&SpeedModels.Default=="gpt-6.2-sol","6.2 Sol is the default");
        Assert(SpeedModels.Normalize("6.2sol")=="gpt-6.2-sol"&&SpeedModels.Normalize(" GPT-6.2 Sol ")=="gpt-6.2-sol","Sol shorthand and display name normalize to the exact ID");
        Assert(SpeedModels.Normalize("gpt-6-sol")!="gpt-6.2-sol","Sol generations stay distinct");
        Assert(new[]{""," ","sk-fake","file://test","m --flag","bad\nid","a..b",new string('g',81)}.All(s=>SpeedModels.Normalize(s)==""),"malformed model settings are refused");
        string dir=Path.Combine(output,"speed-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var st=new Store(dir);
        File.WriteAllText(st.FileName,"{\"Version\":2,\"Message\":\"OK\",\"Handled\":[\"prior\"]}");
        var cfg=st.Load();
        Assert(cfg.SpeedModel=="gpt-6.2-sol"&&cfg.Handled.Count==1&&cfg.Message=="OK","previous profile gains a default without losing history");
        Assert(cfg.SpeedEffort=="","upgraded settings inherit the CLI effort");
        cfg.SpeedEffort="max";
        cfg.Finish(Q().User,"测速",new TurnSpeed{Model="gpt-6.2-sol",Effort="ultra",Ms=1500,Output=100},T);
        cfg.SpeedModel="gpt-6-sol";st.Save(cfg);
        var stored=st.Load();
        Assert(stored.SpeedEffort=="max"&&stored.Days[0].LastEffort=="ultra","saved setting and last benchmark effort remain distinct");
        stored.SpeedEffort="--bad option";st.Save(stored);
        Assert(st.Load().SpeedEffort==""&&st.Load().Handled.Single()=="prior","invalid effort resets safely without dropping history");
        Assert(st.Load().SpeedModel=="gpt-6-sol","custom benchmark ID persists");
        cfg.SpeedModel="file:///not-a-model";st.Save(cfg);
        Assert(st.Load().SpeedModel==SpeedModels.Default&&st.Load().Handled[0]=="prior","bad model resets only the preference");
        string bin=Path.Combine(dir,"runtime");
        Func<string,string> slot=name=>{var path=Path.Combine(bin,name,"codex.exe");Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllText(path,"placeholder");return path;};
        string first=slot("abcdef0123456789"),second=slot("f123456789abcdef"),other=slot("not-the-runtime");
        File.SetLastWriteTimeUtc(first,DateTime.UtcNow.AddDays(-2));
        Assert(CliPath.DesktopRuntime(bin,first)==first&&CliPath.DesktopRuntime(bin,other)==second,"active or newest desktop CLI preferred within its installation only");
        var exe=Path.Combine(output,"codex.exe");
        Assert(CliPath.ForSpeed(exe)==exe,"manual CLI wins over auto detection");
        try {
            foreach(var level in SpeedModels.CommonEfforts.Concat(new[]{"mismatch","missing","minimal"})){
                string folder=Path.Combine(dir,"bench-effort-"+level);
                string count=Path.Combine(folder,"bench.count");
                Environment.SetEnvironmentVariable("AUTOPILOT_TEST_CASE","bench-effort-"+level);
                using(var cli=new CodexSession(exe,folder,CancellationToken.None)){
                    if(level=="mismatch"||level=="missing"||level=="minimal"){
                        string requested=level=="minimal"?"minimal":"medium";
                        string problem="";
                        try{cli.PrepareBenchmark(SpeedModels.Default,requested);}catch(Notice e){problem=e.Message;}
                        Assert(problem.Contains(level=="minimal"?"不支持":"未确认")&&!File.Exists(count),"no submission when effort is "+level);
                    }else{
                        cli.PrepareBenchmark(SpeedModels.Default,level);cli.Send(Controller.SpeedPrompt);
                        Assert(cli.Result.Effort==level&&File.ReadAllText(count)=="1","explicit effort honored for thread, turn and sample "+level);
                    }
                }
            }
            foreach(var mode in new[]{"bench","bench-custom","bench-mismatch","bench-noid","bench-reject","bench-switch"}){
                string folder=Path.Combine(dir,mode);
                string count=Path.Combine(folder,"bench.count");
                Environment.SetEnvironmentVariable("AUTOPILOT_TEST_CASE",mode);
                using(var cli=new CodexSession(exe,folder,CancellationToken.None)){
                    string expected=mode=="bench-custom"?"gpt-6-sol":SpeedModels.Default;
                    if(mode=="bench"){
                        var models=cli.ListSpeedModels();
                        Assert(models.First().Efforts.SequenceEqual(SpeedModels.CommonEfforts),"six live effort IDs parsed from model list");
                        Assert(models.Select(m=>m.Id).SequenceEqual(new[]{"gpt-6.2-sol","gpt-6-sol"}),"CLI list paginated, hidden rows and duplicates removed");
                    }
                    if(mode=="bench-mismatch"||mode=="bench-noid"||mode=="bench-reject"){
                        Assert(Throws(()=>cli.PrepareBenchmark(expected))&&!File.Exists(count),"no submission without exact CLI confirmation "+mode);
                        continue;
                    }
                    cli.PrepareBenchmark(expected);
                    if(mode=="bench-switch"){
                        Assert(Throws(()=>cli.Send(Controller.SpeedPrompt))&&cli.Result==null&&File.ReadAllText(count)=="1","rerouted benchmark never counts toward requested model");
                        continue;
                    }
                    cli.Send(Controller.SpeedPrompt);
                    Assert(cli.Result.Effort=="ultra","inherit reports the CLI-confirmed value "+mode);
                    Assert(File.ReadAllText(count)=="1"&&cli.Result.Model==expected&&cli.Result.Display=="80.0 tok/s","CLI benchmark uses exact selected model "+mode);
                }
            }
        }finally{Environment.SetEnvironmentVariable("AUTOPILOT_TEST_CASE",null);}
    }

    static void CheckModelUI(Dashboard d,Options s,NewFixture f){
        var box=d.El<ComboBox>("SpeedModelBox");
        var strength=d.El<ComboBox>("SpeedEffortBox");
        Assert(strength.SelectedIndex==0&&strength.Items.Count==7,"Sol picker defaults to inherit plus six user choices");
        Assert(d.Txt("SpeedNote").Text.Contains("跟随 Codex"),"default confirmation shows inherited strength");
        Assert(box.Text=="gpt-6.2-sol"&&d.Txt("SpeedNote").Text.Contains("gpt-6.2-sol"),"confirmation names the default");
        box.Text="gpt-6-sol";
        Assert(!d.Btn("RunSpeed").Content.ToString().Contains("确认"),"editing after confirmation cancels pending request");
        strength.SelectedValue="high";
        d.Btn("SaveSpeedModel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(s.SpeedEffort=="high"&&f.Sends==0,"saving a strength does not run a benchmark");
        Assert(s.SpeedModel=="gpt-6-sol"&&f.Sends==0&&s.Message=="请只回复 OK。","saving affects only the benchmark without sending");
        d.CloseSheet();d.OpenStats();
        Assert(box.Text=="gpt-6-sol","selected model remains when sheet reopens");
        Assert((string)strength.SelectedValue=="high","saved strength remains when panel reopens");
        WaitFor(d.GetModels());
        Assert(strength.Items.Count==5&&(string)strength.SelectedValue=="high","per-model effort list keeps a supported choice");
        Assert(box.Items.Count==3&&box.Text=="gpt-6-sol"&&f.Sends==0,"load model picker without submitting a turn");
        box.Text="not --valid";
        Assert(!d.Btn("RunSpeed").IsEnabled&&!d.Btn("SaveSpeedModel").IsEnabled,"invalid manual entry is blocked");
        d.Btn("DefaultSpeedModel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(box.Text=="gpt-6.2-sol"&&f.Sends==0,"default restored with no charge");
        Assert(strength.SelectedIndex==0&&strength.Items.Count==7,"reset restores the Sol effort list and inherit");
        strength.SelectedValue="ultra";
        WaitFor(d.SpeedClick());Capture(d,"ultraConfirm140");
        Assert(d.Txt("SpeedNote").Text.Contains("Ultra")&&d.Txt("SpeedNote").Text.Contains("XHigh")&&f.Sends==0,"Ultra confirmation distinguishes CLI mode from single-request strength");
        box.Text="gpt-6.3-astra";
        Assert(strength.SelectedIndex==0&&strength.Items.Count==4&&d.Txt("SpeedNote").Text.Contains("不支持"),"unsupported choice visibly reset when switching models");
        box.Text=SpeedModels.Default;
        strength.SelectedValue="low";
        WaitFor(d.SpeedClick());
        Assert(d.Txt("SpeedNote").Text.Contains(L.T("effortLow")),"confirmation includes low effort");
        strength.SelectedValue="xhigh";
        Assert(!d.Btn("RunSpeed").Content.ToString().Contains("确认")&&f.Sends==0,"switching effort invalidates confirmation");
        WaitFor(d.SpeedClick());Capture(d,"modelConfirm140");
        Assert(f.Sends==0,"selection still needs two clicks");
        WaitFor(d.SpeedClick());Capture(d,"modelResult140");
        Assert(s.SpeedModel=="gpt-6.2-sol"&&f.Chosen=="gpt-6.2-sol"&&f.Sends==1&&
            d.Txt("SpeedDetail").Text.Contains("gpt-6.2-sol"),"confirmed model used and labeled in latest sample");
        Assert(s.SpeedEffort=="xhigh"&&f.Strength=="xhigh"&&d.Txt("SpeedDetail").Text.Contains("XHigh"),"confirmed choice saved and applied to the correct sample");
        strength.SelectedValue="max";
        Assert(d.Txt("SpeedDetail").Text.Contains("XHigh"),"edited strength does not relabel a prior measurement");
        box.Text="gpt-6-sol";
        Assert(d.Txt("SpeedDetail").Text.Contains("gpt-6.2-sol"),"model edits never relabel previous results");
    }

    static void Features(){
        ModelChecks();
        var owner=Q().User;
        var selected=new Options{User=owner,Recover=true,LimitedEnd=T-7};
        SelectFor(selected,"two");var only=new BatchFixture();
        var c=new Controller(selected,o=>{},t=>only){Now=()=>T};
        c.CheckAsync().Wait();
        Assert(only.Done.SequenceEqual(new[]{"two"})&&only.Prepares==1,"unselected failures never reopened");
        var priority=new Options{User=owner,Recover=true,LimitedEnd=T-7};
        string prompt="继续完成剩余任务，完成后运行全部测试\n保留修改。";
        priority.Select(owner,new List<Pick>{Pick.For(owner,"one",1,T-50),Pick.For(owner,"two",3,T-60)},prompt);
        var f=new BatchFixture();
        new Controller(priority,o=>{},t=>f){Now=()=>T}.CheckAsync().Wait();
        Assert(string.Join(",",f.Done)=="two,one","high priority beats recency");
        Assert(f.Prompts.Count==2&&f.Prompts.All(x=>x==prompt)&&priority.Message!=prompt,"custom multiline continuation is separate from checkin");
        Assert(priority.Days.Single().Resumes==2,"two turns counted separately in same day");
        Assert(!priority.HasPicks(Json.Fingerprint("other"))&&priority.FindPick(owner,"three")==null,"picks bound to exact account and conversation");
        Assert(!Options.ValidPrompt("  ")&&!Options.ValidPrompt("\0")&&!Options.ValidPrompt(new string('x',1501))&&Options.ValidPrompt(new string('x',1500)),"prompt limits and control characters");
        var weekly=new Options{User=owner,Recover=true,LimitedEnd=T-7};
        weekly.Select(owner,priority.Picks,prompt);f=new BatchFixture{Trigger="week"};
        new Controller(weekly,o=>{},t=>f){Now=()=>T}.CheckAsync().Wait();
        Assert(f.Done.SequenceEqual(new[]{"two"}),"weekly stop after high priority blocks lower priority");
        var old=new Options{User=owner,Version=1,Recover=true,LimitedEnd=T,Handled=new List<string>{"previous"}};
        Assert(old.LoadProfile()&&!old.Recover&&old.Handled[0]=="previous"&&old.Version==2,"migration disarms unscoped recovery and retains dedup");
        Assert(Throws(()=>new Options {Recover=true,User=owner}.LoadProfile()),"no recovery with invalid stored selection");
        Assert(Throws(()=>new Options {PickOwner=owner,Picks=new List<Pick>{Pick.For(owner,"abc",6,T)}}.LoadProfile()),"reject corrupt priority");
        Assert(Throws(()=>old.Select(owner,new List<Pick>{Pick.For(owner,"same",1,T),Pick.For(owner,"same",2,T)},"继续")),"duplicate choices cannot be saved");
        var rows=Review.Rows((m,p,timeout)=>{
            string request=Json.Serializer().Serialize(p);
            return request.Contains("older")?new D{{"data",new[]{new D{{"id","two"}}}}}:
                new D{{"data",new[]{new D{{"id","one"}}}},{"nextCursor","older"}};
        },s=>s=="two",1,true).ToList();
        Assert(rows.Count==1&&Json.Str(rows[0],"id")=="two","selected conversations found beyond first page");

        int fetches=0;
        var expanded=Review.Get((m,p,timeout)=>{
            if(m=="thread/list"){
                string request=Json.Serializer().Serialize(p);
                return request.Contains("older")?new D{{"data",new[]{new D{{"id","extra"}}}}}:
                    new D{{"data",Enumerable.Range(1,20).Select(i=>new D{{"id","row-"+i}}).ToList()},{"nextCursor","older"}};
            }
            fetches++;return new D{{"data",new object[0]}};
        },null,0,false,true);
        Assert(expanded.Dialogs.Count==21&&expanded.Dialogs[20].Status=="older"&&fetches==20,"more conversations fetch only names and folder metadata for older rows");
        var opts=new Options();
        var midnight=new DateTimeOffset(DateTime.Today.AddDays(-1).AddHours(23).AddMinutes(55)).ToUnixTimeSeconds();
        var snap=Q(midnight);snap.Five.End=midnight+3600;
        opts.Observe(snap,midnight);
        Assert(opts.Days.Count==1&&opts.Days[0].Ends.Count==0,"unused rolling reset estimate not counted");
        snap.Five.Used=31;opts.Observe(snap,midnight);
        snap.Five.End+=60;opts.Observe(snap,midnight);
        Assert(opts.Days.Single().Ends.Count==1,"same window deduplicated with small clock drift");
        snap.At=midnight+180;snap.Five.End+=120;opts.Observe(snap,snap.At);
        Assert(opts.Days.Single().Ends.Count==1,"unexpired windows never counted twice when a reset estimate drifts");
        snap.At=midnight+600;opts.Observe(snap,snap.At);
        Assert(opts.Days.Count==2&&opts.Days[1].Ends.Count==0,"night crossing not double counted");
        snap.At=midnight+3700;snap.Five.End=snap.At+17990;snap.Five.Used=1;
        opts.Observe(snap,snap.At);
        Assert(opts.Days[1].Ends.Count==1,"new observed window after midnight");
        snap.User=Json.Fingerprint("second user");opts.Observe(snap,snap.At);
        Assert(opts.Days.Count==3&&opts.Days[2].Ends.Count==1,"independent per-account totals");
        var stale=Q(T);stale.Five.Used=1;
        Assert(!opts.Observe(stale,T+91),"stale readings ignored");
        for(int i=0;i<55;i++){var fresh=Q(T+i*86400);opts.Observe(fresh,fresh.At);}
        Assert(opts.Days.Count<=31,"bounded dated usage history");
        var meter=new TurnMeter("a");
        meter.Add(Update("a","t",35,1300));meter.Add(Update("a","t",35,1300));
        meter.Add(Update("b","t",10000,123456));meter.Add(Update("a","other",90,1320));
        meter.Add(Update("a","t",65,1365));
        var speed=meter.Finish(new D{{"id","t"},{"durationMs",2500}});
        Assert(speed.Output==100 && speed.Display=="40.0 tok/s","multiple calls, duplicates, unrelated threads and historical tokens excluded");
        Assert(!meter.Finish(new D{{"id","unseen"},{"durationMs",1000}}).Measured,"unavailable tokens never estimated from text");
        opts=new Options();opts.Finish(owner,"续跑",speed,T);opts.Finish(owner,"打卡",new TurnSpeed{Output=20,Ms=1500},T);
        Assert(opts.Days.Single().Rate==30&&opts.Days.Single().Checkins==1&&opts.Days.Single().Samples==2,"time-weighted daily output speed");
        var directory=Path.Combine(output,"v13-"+Guid.NewGuid().ToString("N"));
        var store=new Store(directory);
        Directory.CreateDirectory(directory);
        File.WriteAllText(store.FileName,Json.Serializer().Serialize(new{Version=1,Recover=true,User=owner,LimitedEnd=T-7,
            Message="legacy saved message",Notifications=false,Handled=new[]{"previous ticket"}}),new UTF8Encoding(false));
        var upgraded=store.Load();
        Assert(!upgraded.Running&&upgraded.Picks.Count==0&&upgraded.Message=="legacy saved message"&&
            !upgraded.Notifications&&upgraded.Handled.Single()=="previous ticket","real v1 state with no selection is safely migrated");
        store.Save(upgraded);
        Assert(store.Load().Version==2&&!store.Load().Recover,"versioned state reload preserves disabled legacy recovery");
        var expired=Q(T);expired.Five.End=T-1;expired.Five.Used=80;
        var missed=new Options();missed.Observe(expired,T);
        Assert(!missed.Days.Single().HasWindow,"expired data do not present an invented zero");
        opts.Select(owner,priority.Picks,prompt);
        store.Save(opts);var saved=store.Load();
        Assert(saved.Days.Single().Output==120&&saved.ResumePrompt==prompt&&saved.Picks[1].Rank==3,"profile round trip preserves statistics, prompt and rank");
        foreach(string kind in new[]{"plus","pro","missing","denied","switch"}){
            var bench=new NewFixture{Pro=kind=="pro",Missing=kind=="missing",Block=kind=="denied",Switch=kind=="switch"};
            var st=new Options();
            var tester=new Controller(st,o=>{},t=>bench){Latest=Q(),Now=()=>T};
            tester.Benchmark().Wait();
            if(kind=="plus"||kind=="pro")Assert(bench.Sends==1&&st.LastSample(owner).Speed=="40.0 tok/s"&&st.Days[0].Tests==1,"single ephemeral speed test "+kind);
            if(kind=="missing")Assert(st.LastSample(owner)==null&&tester.SpeedNote.Contains("未收到"),"unreported token data clearly labeled");
            if(kind=="denied"||kind=="switch")Assert(bench.Sends==0,"speed test second check blocks "+kind);
        }

        Assert(!TelegramBot.ValidKey("https://fake.host/path")&&!TelegramBot.ValidChat("-9988")&&!TelegramBot.ValidChat("abc"),"reject alternate endpoints or group IDs");
        var bot=new TelegramBot(FakeToken,FakeChat);
        var encoded=bot.Protect();
        Assert(!encoded.Contains(FakeToken)&&TelegramBot.Open(encoded).Chat==FakeChat&&TelegramBot.Open(encoded).Token==FakeToken,"Windows DPAPI protects private config");
        Assert(Throws(()=>TelegramBot.Open("bad")),"damaged secrets fail safely");
        var match=new D{{"ok",true},{"result",new[]{new D{{"message",new D{{"chat",new D{{"type","private"},{"id",long.Parse(FakeChat)}}},{"text","FIVE-DEMO"}}}}}}};
        Assert(TelegramBot.Pair(FakeToken,"FIVE-DEMO",(a,b,d)=>match)==FakeChat,"direct chat matched to explicit pairing code");
        Assert(Throws(()=>TelegramBot.Pair(FakeToken,"wrong",(a,b,d)=>match)),"unmatched code rejected");
        Assert(Throws(()=>bot.Send("test",(a,b,d)=>new D{{"ok",false}})),"bad Telegram ACK rejected");
        var phone=new Options{PhoneEnabled=true,PhoneOwner=owner,PhoneSince=T-60,PhoneSecret=encoded,User=owner,Recover=true,LimitedEnd=T-7};
        SelectFor(phone,"one");
        phone.PhoneEnabled=true;
        var sim=new NewFixture();
        var dialog=new Candidate{Id="one",Turn="old",Status="failed",Code="usageLimitExceeded",Title="private-title",Folder="private-path",Finished=T-40};
        sim.Choices.Add(dialog);
        var deliveries=new List<string>();
        var ctrl=new Controller(phone,store.Save,t=>sim){Now=()=>sim.At};
        ctrl.PhoneTransport=(key,method,data)=>{deliveries.Add(method+" "+Json.Serializer().Serialize(data));return BotAck();};
        ctrl.CheckAsync().Wait();
        Assert(sim.Resumes==1&&deliveries.Count==1&&deliveries[0].Contains("sendMessage")&&deliveries[0].Contains("60.0 tok/s")&&
            !deliveries[0].Contains("private")&&!deliveries[0].Contains("继续"),"one concise phone receipt after selected recovery");
        var persisted=File.ReadAllText(store.FileName);
        Assert(!persisted.Contains(FakeToken)&&!persisted.Contains(FakeChat)&&!persisted.Contains("private-title"),"no Telegram credentials or titles in plaintext state");
        dialog.Status="completed";dialog.Turn="new-turn";dialog.Finished=T;
        sim.At+=121;
        ctrl.CheckAsync().Wait();
        Assert(deliveries.Count==1,"periodic observer never duplicates automatic completion");
        var regular=new Controller(store.Load(),store.Save,t=>sim){Now=()=>sim.At,PhoneTransport=ctrl.PhoneTransport};
        regular.Pause();
        Assert(regular.CheckAt<=sim.At+120,"pausing recovery preserves the two-minute phone checks");
        dialog.Turn="fresh";dialog.Finished=T+12;
        sim.Choices.Add(new Candidate{Id="other",Status="completed",Turn="unselected",Finished=T+10});
        regular.CheckAsync().Wait();
        Assert(deliveries.Count==2&&regular.State.PhoneEnabled&&!regular.State.Running,"ordinary selected completion while recovery off");
        Assert(deliveries[1].Contains(Clock.Local(T+12,"MM-dd HH:mm")),"ordinary completion uses the actual finish time");
        sim.At+=122;regular.CheckAsync().Wait();Assert(deliveries.Count==2,"delivery reservations survive reload and repeated polls");
        dialog.Turn="failed-send";dialog.Finished=T+80;sim.At+=122;
        int attempts=0;
        regular.PhoneTransport=(k,m,d)=>{attempts++;throw new Exception(FakeToken);};
        regular.CheckAsync().Wait();sim.At+=122;regular.CheckAsync().Wait();
        Assert(attempts==1&&sim.Resumes==1&&!File.ReadAllText(store.FileName).Contains(FakeToken),"notification failure never replays a task or leaks a key");
        sim.Switch=true;sim.At+=122;regular.CheckAsync().Wait();
        Assert(!regular.State.PhoneEnabled,"account change disarms phone delivery");
    }

    static void FeaturesUI(){
        var s=new Options();
        var owner=Q().User;
        var f=new NewFixture{At=Clock.Now};
        var start=f.At;
        var names=new[]{"修复导出功能并回归测试","整理移动端布局","整理测试报告","检查搜索页性能","汇总接口文档","更新使用手册"};
        for(int i=0;i<names.Length;i++)f.Choices.Add(new Candidate{Title=names[i],Id="mock-"+i,Updated=start-i*480,Turn="previous-"+i,Finished=start-800,
            Status=i==0?"failed":i==1?"inProgress":i==2?"interrupted":"completed",Code=i==0?"usageLimitExceeded":""});
        var c=new Controller(s,v=>{},t=>f){Now=()=>f.At,Latest=f.Read()};
        var d=new Dashboard(c,false);d.Win.Width=660;d.Win.Height=798;
        WaitFor(d.OpenQueue());
        var rows=d.El<StackPanel>("ChoiceRows");
        Assert(rows.Children.Count==6,"picker lists in-progress, failed, interrupted and completed threads");
        var high=(Grid)((Border)rows.Children[0]).Child;
        var mid=(Grid)((Border)rows.Children[1]).Child;
        var priority=(ComboBox)high.Children[1];
        Assert(!priority.IsEnabled,"unselected rows cannot change rank or silently opt in");
        ((CheckBox)high.Children[0]).IsChecked=true;
        Assert(priority.IsEnabled,"explicit choice enables ranking");
        priority.SelectedIndex=0;
        ((CheckBox)mid.Children[0]).IsChecked=true;
        d.Btn("UseTemplate").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Capture(d,"queue140");
        var filter=d.El<TextBox>("PickFilter");
        filter.Text="移动端";
        Assert(rows.Children.Cast<UIElement>().Count(r=>r.Visibility==Visibility.Visible)==1&&rows.Children[1].Visibility==Visibility.Visible,"filter by title locally");
        filter.Text="MOCK-3";
        Assert(rows.Children.Cast<UIElement>().Count(r=>r.Visibility==Visibility.Visible)==1&&rows.Children[3].Visibility==Visibility.Visible,"filter by session ID");
        filter.Text=f.Choices[0].Ref;
        Assert(rows.Children.Cast<UIElement>().Count(r=>r.Visibility==Visibility.Visible)==1&&rows.Children[0].Visibility==Visibility.Visible,"match phone receipt reference");
        filter.Text="xyz-missing";Assert(d.Txt("NoPicksFound").Visibility==Visibility.Visible,"empty result explained");
        filter.Clear();
        f.Choices.Add(new Candidate{Title="",Id="mock-test-90123456",Folder=@"C:\Local\Desk",Updated=start-3600,Status="older"});
        WaitFor(d.LoadQueue(true));
        filter.Text="Desk";
        Assert(rows.Children[6].Visibility==Visibility.Visible&&rows.Children.Cast<UIElement>().Count(r=>r.Visibility==Visibility.Visible)==1,"find unnamed project by path");
        Assert(d.Custom.Text.Contains("运行全部测试")&&d.Txt("PickTotal").Text=="已选 2 / 20","loading more preserves unsaved priorities and text");
        filter.Clear();
        d.Btn("SaveQueue").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(s.Picks.Count==2&&s.Picks[0].Rank==3&&s.Picks[1].Rank==2&&s.ResumePrompt.Contains("运行全部测试"),"queue choices and custom prompt are saved");
        long[] totals={2,1,4,0,2,3,2};
        for(int i=0;i<7;i++){
            long at=start-86400*i;
            var q=Q(at);s.Observe(q,at);
            var row=s.Day(owner,Daily.Stamp(at));
            for(int j=0;j<totals[i];j++)row.Ends.Add(at-18000*j);
            if(totals[i]>0){
                s.Finish(owner,"续跑",new TurnSpeed{Output=192+i*16,Ms=4800+i*169},at);
                if(i%2==0)s.Finish(owner,"打卡",null,at);
            }
        }
        d.Render();Capture(d,"home140");
        d.OpenStats();Capture(d,"stats140");
        Assert(d.El<StackPanel>("DayRows").Children.Count==8&&d.Txt("RecentSpeed").Text=="40.0 tok/s","seven-day table and headline");
        d.Btn("StatsEarlier").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(d.Btn("StatsLater").IsEnabled,"browse daily history");
        d.Btn("RunSpeed").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(f.Sends==0&&d.Btn("RunSpeed").Content.ToString().Contains("确认"),"benchmark requires explicit confirmation");
        CheckModelUI(d,s,f);
        d.CloseSheet();
        d.OpenPhone();Capture(d,"phone140");
        Assert(d.Txt("PairCode").Text.StartsWith("FIVE-")&&!s.PhoneEnabled,"phone off by default");
        d.El<PasswordBox>("BotKey").Password=FakeToken;
        d.El<TextBox>("ChatId").Text=FakeChat;
        d.El<CheckBox>("PhoneOn").IsChecked=true;
        d.Btn("SavePhone").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(s.PhoneEnabled&&d.El<PasswordBox>("BotKey").Password==""&&!d.SheetVisible(),"UI saves protected configuration and clears visible fields");
        d.OpenPhone();
        d.Btn("ForgetPhone").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(!s.PhoneEnabled&&s.PhoneSecret=="","can forget phone secrets");
        d.Win.Width=530;d.Win.Height=630;WaitFor(d.OpenQueue());Capture(d,"queueSmall140");d.CloseSheet();
    }
}
