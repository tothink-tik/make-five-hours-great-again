using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using AutoPilot;
using D=System.Collections.Generic.Dictionary<string,object>;

internal partial class Tests {
    // Inspect only translated labels. Never log prompt text, paths or chat titles.
    static bool MissingGlyph(System.Windows.Media.Drawing drawing){
        var group=drawing as System.Windows.Media.DrawingGroup;
        if(group!=null)return group.Children.Any(MissingGlyph);
        var run=drawing as System.Windows.Media.GlyphRunDrawing;
        return run!=null&&run.GlyphRun!=null&&run.GlyphRun.GlyphIndices.Contains((ushort)0);
    }
    static void InspectLabels(DependencyObject element,FrameworkElement root,
        System.Collections.Generic.Dictionary<string,string> labels,string page){
        var ui=element as UIElement;
        if(ui!=null&&ui.Visibility!=Visibility.Visible)return;
        var part=element as TextBlock;
        string id;
        if(part!=null&&part.ActualWidth>0&&part.ActualHeight>0&&labels.TryGetValue(part.Text,out id)){
            var origin=part.TransformToAncestor(root);
            double size=origin.Transform(new Point(0,part.FontSize)).Y-origin.Transform(new Point(0,0)).Y;
            bool missing=MissingGlyph(System.Windows.Media.VisualTreeHelper.GetDrawing(part));
            var clip=System.Windows.Controls.Primitives.LayoutInformation.GetLayoutClip(part);
            bool clipped=clip!=null&&(clip.Bounds.Width<part.ActualWidth-2||clip.Bounds.Height<part.ActualHeight-2);
            if(missing||clipped||size<10)
                Console.WriteLine("Layout {0} {1} {2} {3:F1} px",page,id,missing?"missing glyph":clipped?"clip":"small",size);
        }
        for(int i=0;i<System.Windows.Media.VisualTreeHelper.GetChildrenCount(element);i++)
            InspectLabels(System.Windows.Media.VisualTreeHelper.GetChild(element,i),root,labels,page);
    }
    static void EnglishDefaults(){
        var thread=System.Threading.Thread.CurrentThread;
        var previous=thread.CurrentUICulture;
        try {
            thread.CurrentUICulture=new System.Globalization.CultureInfo("zh-CN");
            Assert(L.Code=="en"&&L.Preference=="en"&&L.Languages.First().Key=="en"&&L.Name==Brand.Name,
                "fresh desktop and plugin default to English on a non-English OS");
            Assert(Brand.Panel=="MakeFiveHoursGreatAgain.exe"&&Brand.DataFolder=="CodexAutoPilot"&&
                Brand.Name=="Make Five Hours Great Again","stable data directory and English Windows identity");
            Assert(Options.ValidMessage(Controller.SpeedPrompt)&&!Regex.IsMatch(Controller.SpeedPrompt,@"[\u4e00-\u9fff]")&&Controller.SpeedPrompt.Contains("001")&&
                Controller.SpeedPrompt.Contains("120"),"English speed prompt keeps the benchmark range");
            var store=new Store(Path.Combine(output,"first-start-"+Guid.NewGuid().ToString("N")));
            var fresh=store.Load();
            Assert(fresh.Language=="en"&&fresh.ResumePrompt=="Continue"&&fresh.Message=="Reply with OK only."&&
                !fresh.Monitoring&&!File.Exists(store.FileName),"new profile uses English without arming or writing anything");
            fresh.Language="";fresh.ResumePrompt="继续检查测试";fresh.Message="只回复 OK。";store.Save(fresh);
            var previousSystem=store.Load();
            L.Use(previousSystem.Language);
            Assert(previousSystem.Language==""&&L.Code=="zh-CN"&&previousSystem.Message==fresh.Message&&
                previousSystem.ResumePrompt==fresh.ResumePrompt,"upgrades keep explicit system language and custom prompts");
            previousSystem.Language="de";store.Save(previousSystem);
            L.Use(L.DefaultLanguage);
            var previousManual=store.Load();
            L.Use(previousManual.Language);
            Assert(L.Code=="de"&&previousManual.ResumePrompt==fresh.ResumePrompt&&previousManual.Message==fresh.Message,
                "upgrades keep explicit language and existing prompts");
        } finally {thread.CurrentUICulture=previous;L.Use(L.DefaultLanguage);}
    }
    // Generate the English README images from the real UI using only synthetic local data.
    static void EnglishScreenshots(){
        L.Use("en");
        try{
            long now=Clock.Now;
            var f=new NewFixture{At=now};
            var data=f.Read();data.Five.End=now+8273;data.Five.Used=32;data.Week.Used=19;f.Preview=data;
            var titles=new[]{"Fix CSV export and run the tests","Improve the mobile navigation","Review API documentation","Check search performance"};
            for(int i=0;i<titles.Length;i++)
                f.Choices.Add(new Candidate{Id="sample-"+i,Title=titles[i],Updated=now-570*(i+1),Turn="step-"+i,Finished=now-570*(i+1),
                    Status=i==0?"failed":i==1?"inProgress":i==2?"completed":"interrupted",Code=i==0?"usageLimitExceeded":""});
            var s=new Options{SpeedEffort="high"};
            s.Select(data.User,new System.Collections.Generic.List<Pick>{
                Pick.For(data.User,"sample-0",3,now),Pick.For(data.User,"sample-1",2,now)},L.T("examplePrompt"));
            var windows=new[]{2,3,1,2,4,1,2};
            for(int i=0;i<windows.Length;i++){
                long t=now-86400*i;
                var day=new Daily{Owner=data.User,Date=Daily.Stamp(t),HasWindow=true};
                for(int j=0;j<windows[i];j++)day.Ends.Add((i==0?data.Five.End:t)-18000*j);
                s.Days.Add(day);
                s.Finish(data.User,"续跑",new TurnSpeed{Output=192+i*19,Ms=4800+i*283},t);
                if(i==1||i==4)s.Finish(data.User,"打卡",null,t);
                if(i==3||i==6)s.Finish(data.User,"测速",new TurnSpeed{Output=240,Ms=6280,Model=SpeedModels.Default,Effort="high"},t);
            }
            var c=new Controller(s,v=>{},t=>f){Now=()=>now,Latest=data};
            var d=new Dashboard(c,false);d.Win.Width=660;d.Win.Height=798;
            c.View=Engine.Decide(s,data,now);c.Changed();
            Assert(d.Btn("Settings").Content.ToString()=="Settings"&&d.Txt("CounterLabel").Text==L.T("countdown")&&
                d.Txt("FiveLeft").Text=="68%"&&d.Txt("RecentSpeed").Text=="40.0 tok/s"&&!s.Monitoring,"English panel uses sample balances and saved speed");
            Capture(d,"en-home");
            WaitFor(d.OpenQueue());
            Assert(d.Txt("PickTotal").Text=="Selected 2 / 20"&&d.Custom.Text==L.T("examplePrompt")&&!d.Custom.IsReadOnly,
                "English priority editor with two synthetic selections");
            Capture(d,"en-queue");d.CloseSheet();
            d.OpenStats();
            Assert(d.El<StackPanel>("DayRows").Children.Count==8&&f.Prepares+f.Resumes+f.Sends==0,
                "English weekly statistics use synthetic data without requests");
            Assert(d.Txt("TodayCycles").Text=="2"&&d.Txt("PeriodTitle").Text.EndsWith("15 windows")&&
                L.WindowSummary(1)=="1 window"&&d.Txt("LastRead").Text.StartsWith("Last check"),
                "same observed window across English dashboard, queue refresh and weekly total");
            Capture(d,"en-stats");d.CloseSheet();
        }finally{L.Use("zh-CN");}
    }
    static void Localization(){
        var ids=L.Languages.Select(a=>a.Key).ToArray();
        var embedded=typeof(L).Assembly.GetManifestResourceNames().Where(k=>k.StartsWith("loc.")).Select(k=>k.Substring(4));
        var required=new[]{"zh-CN","zh-TW","en","ja","ko","es-ES","es-419","pt-BR","fr","de","it","nl",
            "pl","uk","ru","cs","ro","sv","fi","tr","id","ms","vi","fil","th","hi","bn","si","kk","uz"};
        Assert(required.All(ids.Contains),"all 30 shipped language presets remain available");
        Assert(ids.Distinct().Count()==ids.Length&&ids.OrderBy(x=>x).SequenceEqual(embedded.OrderBy(x=>x))&&
            L.Languages.Select(a=>a.Value).Distinct().Count()==ids.Length,"unique embedded languages match selector");
        Assert(L.Resolve("","zh-Hant-HK")=="zh-TW"&&L.Resolve("","zh-SG")=="zh-CN"&&
            L.Resolve("zh-CN","en-US")=="zh-CN"&&L.Resolve("../../en","no-NO")=="en"&&
            L.Resolve("en","zh")=="en"&&L.Resolve("","zh-MO")=="zh-TW"&&L.Resolve("","en-GB")=="en"&&
            L.Resolve("","zh-Hans-HK")=="zh-CN"&&L.Resolve("not-a-language","zh_TW")=="zh-TW"&&
            L.Resolve("","ja-JP")=="ja"&&L.Resolve("","ko-KR")=="ko","display language mapping and safe fallback");
        Assert(ids.All(id=>L.Resolve("",id)==id&&L.Resolve(id.ToUpperInvariant(),"en-US")==id),
            "all supported Windows cultures and explicit preferences round-trip");
        Assert(L.Resolve("","es-MX")=="es-419"&&L.Resolve("","es_US")=="es-419"&&L.Resolve("","es-AR")=="es-419"&&
            L.Resolve("","es-Latn-ES")=="es-ES"&&L.Resolve("","es-ES-u-nu-latn")=="es-ES"&&L.Resolve("","es")=="es-ES"&&
            L.Resolve("es-419","es-ES")=="es-419"&&L.Resolve("","es-GQ")=="es-ES"&&
            L.Resolve("","pt-PT")=="pt-BR"&&L.Resolve("","pt")=="pt-BR","regional variants and explicit override");
        var windowsCodes=new[]{"en-AU","ja-JP","ko-KR","de-AT","fr-CA","it-CH","nl-BE","pl-PL","cs-CZ",
            "ru-RU","uk-UA","ro-MD","sv-FI","fi-FI","tr-TR","kk-KZ","uz-Latn-UZ","th-TH","fil-PH",
            "bn-BD","hi-IN","si-LK","id-ID","ms-MY","vi-VN"};
        Assert(windowsCodes.All(culture=>{
            var primary=culture.Split('-')[0];
            return L.Resolve("",culture)==(ids.Contains(primary)?primary:"en");
        }),"Windows regional display languages map to their supported base language");
        Assert(L.Resolve("","in-ID")=="id"&&L.Resolve("","id-ID")=="id"&&L.Resolve("","ms-BN")=="ms"&&
            L.Resolve("ms","id-ID")=="ms"&&L.Resolve("","tr-TR")=="tr","Indonesian alias, Malay and Turkish");
        Assert(L.Resolve("","tl-PH")=="fil"&&L.Resolve("","fil-PH")=="fil"&&L.Resolve("","vi-VN")=="vi",
            "Filipino, Tagalog and Vietnamese regional identifiers");
        Assert(L.Resolve("","bn-BD")=="bn"&&L.Resolve("","bn-IN")=="bn"&&L.Resolve("","si-LK")=="si"&&
            L.Resolve("","hi-IN")=="hi"&&L.Resolve("","th-TH")=="th"&&L.Resolve("hi","bn-IN")=="hi",
            "Bengali in Bangladesh and India, Sinhala, Hindi, Thai and explicit choice");
        Assert(L.Resolve("","kk-KZ")=="kk"&&L.Resolve("","uz-Latn-UZ")=="uz"&&L.Resolve("","uz_UZ")=="uz"&&
            L.Resolve("kk","uz-Latn-UZ")=="kk","Kazakh and Uzbek Windows cultures and explicit preference");
        var old=new Options{Language="..\\state.json",Message="🧪 Do not change  ",ResumePrompt="請保留我的指示\nOK"};
        old.LoadProfile();
        Assert(old.Language==""&&old.Message.EndsWith("  ")&&old.ResumePrompt.Contains("\n"),"invalid locale does not discard profile");
        var fixture=new NewFixture {At=Clock.Now};
        var user=fixture.Read().User;
        var store=new Store(Path.Combine(output,"i18n-"+Guid.NewGuid().ToString("N")));
        var state=new Options {Language="zh-CN",Message="Keep this / 不变  ",ResumePrompt="Continue and run the tests",SpeedEffort="high"};
        var c=new Controller(state,s=>store.Save(s),t=>fixture){Now=()=>fixture.At,Latest=fixture.Read()};
        var d=new Dashboard(c,false);d.Win.Width=660;d.Win.Height=798;
        state.Select(user,new System.Collections.Generic.List<Pick>{Pick.For(user,"fake-a",3,fixture.At)},state.ResumePrompt);
        state.Observe(c.Latest,fixture.At);
        state.Finish(user,"续跑",new TurnSpeed{Output=192,Ms=4800},fixture.At);
        c.View=Engine.Decide(state,c.Latest,fixture.At);c.Changed();
        var canonical=L.Read("en");
        int reads=fixture.Reads;
        foreach(var choice in L.Languages){
            var code=choice.Key;
            var messages=L.Read(code);
            bool complete=canonical.Count==messages.Count&&canonical.All(entry=>{
                string value;
                if(!messages.TryGetValue(entry.Key,out value)||string.IsNullOrWhiteSpace(value))return false;
                var fields=new Regex(@"\{\d+\}");
                return fields.Matches(value).Cast<Match>().Select(m=>m.Value).OrderBy(s=>s)
                    .SequenceEqual(fields.Matches(entry.Value).Cast<Match>().Select(m=>m.Value).OrderBy(s=>s));
            });
            Assert(complete,"catalog and placeholders "+code);
            d.Btn("Settings").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(d.LanguagePicker.Items.Count!=ids.Length+1)throw new Exception("missing languages");
            d.LanguagePicker.SelectedValue=code;
            d.Btn("SaveConfig").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var saved=store.Load();
            Assert(L.Code==code&&saved.Language==code&&saved.SpeedEffort=="high"&&saved.ResumePrompt=="Continue and run the tests"&&
                saved.Message==state.Message&&saved.Message=="Keep this / 不变  "&&saved.Picks[0].Rank==3&&saved.Days[0].Resumes==1&&
                !d.SheetVisible()&&d.Btn("Settings").Content.ToString()==messages["settings"]&&
                d.Btn("Toggle").Content.ToString()==messages["startResume"]&&
                d.Txt("CounterLabel").Text==messages["countdown"],"switch and persist without changing tasks "+code);
            Assert(SpeedModels.EffortName("high")==messages["effortHigh"]&&
                SpeedModels.EffortName("none")==messages["effortNone"]&&
                SpeedModels.EffortName("xhigh")=="XHigh"&&SpeedModels.EffortName("ultra")=="Ultra"&&
                saved.SpeedEffort=="high","translated effort labels keep protocol IDs "+code);
            int seen=0;
            try {
                Review.Get((method,args,timeout)=>{
                    if(method=="thread/list")return new D{{"data",new[]{new D{{"id","a"}},new D{{"id","b"}}}}};
                    seen++;
                    throw new Notice(L.T("incompatible"),true);
                });
                throw new Exception("fatal CLI failure was swallowed");
            } catch(Notice ex){
                Assert(ex.StopsScan&&seen==1&&ex.Message==messages["incompatible"],"scan stops by error classification "+code);
            }
            var manual=new Candidate {Id="manual",Turn="old-manual",Status="interrupted",Code="usageLimitExceeded"};
            var exhausted=new Candidate {Id="quota",Turn="old-failed",Status="failed",Code="usageLimitExceeded"};
            var incomplete=new Candidate {Id="missing-turn",Status="failed",Code="usageLimitExceeded"};
            Assert(!incomplete.QuotaStop&&!manual.QuotaStop&&exhausted.QuotaStop&&manual.Description==messages["interrupted"]&&
                exhausted.Description==messages["exhausted"]&&L.Kind("续跑")==messages["resumes"],
                "language leaves eligibility and persisted categories intact "+code);
            var name="ui-"+code+"-";
            var labels=messages.GroupBy(p=>p.Value).ToDictionary(g=>g.Key,g=>g.First().Key);
            Action<string> preview=page=>{
                Capture(d,name+page);
                var root=(FrameworkElement)d.Win.Content;
                InspectLabels(root,root,labels,code+"/"+page);
            };
            preview("home");
            d.Btn("WatchTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            preview("hourly");
            var scan=(TextBlock)d.El<CheckBox>("ScanOption").Content;
            Assert(scan.Text==messages["alsoScan"]&&d.Txt("ModeHint").Text==messages["watchHint"]&&
                d.Btn("Toggle").Content.ToString()==messages["startHourly"],"hourly mode labels "+code);
            d.Btn("AutoTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            preview("checkin");
            Assert(d.Txt("ModeHint").Text==messages["onceHint"]&&d.Prompt.Text==state.Message&&
                d.Btn("Toggle").Content.ToString()==messages["startPing"],"check-in labels preserve user message "+code);
            d.Btn("ResumeTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            d.Btn("Tasks").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            preview("tasks");
            Assert(d.Txt("SheetTitle").Text==messages["interruptedTitle"],"interrupted task panel "+code);
            d.CloseSheet();
            d.OpenStats();preview("stats");
            if(d.Btn("RunSpeed").Content.ToString()!=messages["runTest"])throw new Exception("speed locale "+code);
            d.CloseSheet();
            d.OpenPhone();preview("alerts");
            Assert(System.Windows.Automation.AutomationProperties.GetName(d.El<PasswordBox>("BotKey"))==messages["botToken"]&&
                ((TextBlock)d.El<CheckBox>("PhoneOn").Content).Text==messages["phoneOn"],"notification and screen reader labels "+code);
            d.CloseSheet();
            d.OpenSheet("ConfigBox",L.T("settings"));
            d.Txt("CliLocation").Text=@"C:\Tools\codex.exe";
            preview("settings");
            d.LanguagePicker.SelectedValue=code=="en"?"zh-CN":"en";
            d.CloseSheet();
            Assert(L.Code==code&&store.Load().Language==code,"dismiss does not save language "+code);
            if(fixture.Reads!=reads||fixture.Sends!=0||fixture.Prepares!=0||fixture.Resumes!=0)throw new Exception("unexpected action on locale change");
            d.BeginDemo();
            WaitFor(d.OpenQueue());preview("queue");d.CloseSheet();
            d.Btn("Settings").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(d.El<StackPanel>("LiveConfig").Visibility!=Visibility.Collapsed)throw new Exception("demo exposed live settings");
            d.LanguagePicker.SelectedValue=code=="en"?"zh-CN":"en";
            d.Btn("SaveConfig").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(L.Code==code||store.Load().Language!=code)throw new Exception("demo changed live preference");
            d.EndDemo();
            Assert(L.Code==code&&d.Prompt.Text=="Keep this / 不变  "&&d.Btn("ResumeTab").Content.ToString()==messages["resumeTab"],
                "offline language preview is isolated "+code);
        }
        d.Prompt.Text="An unsaved draft";
        d.OpenSheet("ConfigBox",L.T("settings"));
        d.LanguagePicker.SelectedIndex=0;
        d.Btn("SaveConfig").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert(store.Load().Language==""&&L.Preference=="","return to system default");
        Assert(store.Load().Message=="Keep this / 不变  "&&d.Prompt.Text=="An unsaved draft",
            "switching language preserves saved check-in and the unsaved draft separately");
        L.Use("zh-CN");
    }
}
