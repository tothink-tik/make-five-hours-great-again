using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Draw=System.Drawing;

namespace AutoPilot {
    internal sealed partial class Dashboard {
        internal Window Win;
        internal Controller Live,Sim;
        internal DemoSession Offline;
        internal bool Demonstrating {get{return Sim!=null;}}
        internal Controller Active {get{return Sim??Live;}}
        internal readonly DispatcherTimer Timer=new DispatcherTimer();
        internal T El<T>(string name) where T:FrameworkElement {return (T)Win.FindName(name);}
        internal Button Btn(string name) {return El<Button>(name);}
        internal TextBlock Txt(string name) {return El<TextBlock>(name);}
        internal TextBox Prompt {get{return El<TextBox>("Prompt");}}
        readonly bool demoOnly;
        bool exit,notified,watchTab,resumeTab;
        long virtualStart,realStart,lastLive;
        string pathChoice,confirmedUser;
        Forms.NotifyIcon tray;
        Forms.ToolStripMenuItem stopItem;
        Draw.Icon icon;
        internal static Brush Paint(string hex) {
            var brush=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);
            brush.Freeze();return brush;
        }
        internal Dashboard(Controller live,bool standaloneDemo) {
            Live=live;demoOnly=standaloneDemo;watchTab=Live.State.Hourly;
            resumeTab=!watchTab&&!Live.State.Enabled;
            using(var xml=Assembly.GetExecutingAssembly().GetManifestResourceStream("main.xaml")) {
                Win=(Window)XamlReader.Load(xml);
                Win.Title=L.Name;
                Txt("ProductName").Text=L.ShortName;
                Txt("ProductVersion").Text=Brand.Version;
                BindLanguage();
            }
            double scale=Math.Min(1,Math.Min(SystemParameters.WorkArea.Width/Win.Width,SystemParameters.WorkArea.Height/Win.Height));
            Win.Width*=scale;Win.Height*=scale;
            Live.Changed=()=>{if(Live.Latest!=null)lastLive=Live.Latest.At;if(!Demonstrating)Render();};
            Live.Alert=Balloon;
            BindExtras();
            Prompt.Text=live.State.Message;
            El<CheckBox>("ScanOption").IsChecked=Live.State.ScanRecent;
            Btn("AutoTab").Click+=delegate{if(!Live.State.Running&&!Demonstrating){resumeTab=false;watchTab=false;Render();}};
            Btn("WatchTab").Click+=delegate{if(!Live.State.Running&&!Demonstrating){resumeTab=false;watchTab=true;Render();}};
            Btn("ResumeTab").Click+=delegate{if(!Live.State.Running&&!Demonstrating){resumeTab=true;watchTab=false;Render();}};
            Btn("Tasks").Click+=delegate{OpenSheet("TaskBox",L.T("interruptedTitle"));RenderTasks();};
            Btn("CheckTasks").Click+=async delegate{await Active.ScanOnly();RenderTasks();};
            Btn("McpCopy").Click+=delegate{CopyMcp();};
            Prompt.TextChanged+=delegate{if(!Demonstrating&&!Live.State.Enabled)Render();};
            Btn("Demo").Click+=delegate{BeginDemo();};
            Btn("Toggle").Click+=async delegate{await ToggleAsync();};
            Btn("Confirm").Click+=delegate{Confirm();};
            Btn("History").Click+=delegate{OpenSheet("LogBox",L.T("logTitle"));};
            Btn("Settings").Click+=delegate{OpenSheet("ConfigBox",Demonstrating?L.T("language"):L.T("settings"));};
            Btn("SheetClose").Click+=delegate{CloseSheet();};
            Btn("Minimize").Click+=delegate{Hide();};
            Btn("CloseButton").Click+=delegate{Win.Close();};
            Btn("Refresh").Click+=async delegate{await Check();};
            Btn("Pick").Click+=delegate{
                var picker=new Microsoft.Win32.OpenFileDialog {Title=L.T("chooseCli"),Filter="Codex CLI|codex.exe",CheckFileExists=true};
                if(picker.ShowDialog(Win)==true){pathChoice=picker.FileName;ShowCli();}
            };
            Btn("AutoFind").Click+=delegate{pathChoice="";ShowCli();};
            Btn("SaveConfig").Click+=async delegate{await SaveConfigAsync();};
            Btn("CliHelp").Click+=delegate{
                try{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://developers.openai.com/codex/cli/"){UseShellExecute=true});}
                catch{MessageBox.Show(Win,"https://developers.openai.com/codex/cli/","Codex CLI");}
            };
            Win.KeyDown+=delegate(object o,KeyEventArgs e){
                if(e.Key==Key.Escape){if(SheetVisible())CloseSheet();else if(Demonstrating)EndDemo();}
            };
            El<Grid>("DragBar").MouseLeftButtonDown+=delegate(object o,MouseButtonEventArgs e){
                if(e.ButtonState==MouseButtonState.Pressed)Win.DragMove();
            };
            Win.Closing+=delegate(object o,System.ComponentModel.CancelEventArgs e){
                if(!exit&&Live.State.Monitoring&&tray!=null&& !Live.Faulted) {e.Cancel=true;Hide();return;}
                Live.Cancel();if(Sim!=null)Sim.Cancel();Timer.Stop();
            };
            Win.Closed+=delegate{RemoveTray();};
            Timer.Interval=TimeSpan.FromMilliseconds(500);
            Timer.Tick+=async delegate{await TickAsync();};
            Render();
        }
        internal void Run() {
            SetupTray();
            Win.Loaded+=async delegate{
                Timer.Start();
                if(demoOnly)BeginDemo();else await Check();
            };
            Application.Current.Run(Win);
        }
        void CopyMcp() {
            string bridge=Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location),"CodexBridge.exe");
            if(!File.Exists(bridge)){MessageBox.Show(Win,L.T("bridgeMissing"));return;}
            string[] args=string.IsNullOrWhiteSpace(pathChoice)?new[]{"--mcp"}:new[]{"--mcp","--codex",pathChoice};
            var config=new {mcpServers=new {codex_autopilot=new {command=bridge,args=args}}};
            try {
                Clipboard.SetText(Json.Serializer().Serialize(config));
                Btn("McpCopy").Content=L.T("mcpCopied");
            }catch{MessageBox.Show(Win,L.T("clipboardError"));}
        }
        void RenderTasks() {
            var c=Active;
            var taskBox=El<TextBox>("TaskRows");
            var sb=new System.Text.StringBuilder();
            Btn("CheckTasks").IsEnabled=!c.Busy;
            Btn("CheckTasks").Content=c.Busy?L.T("checkingNow"):Demonstrating?L.T("demoTasks"):L.T("checkTasks");
            if(c.Recent==null) {
                Txt("TaskNote").Text=Demonstrating?L.T("demoPage"):L.T("scanOnly");
                sb.Append(c.Busy?L.T("waitScan"):c.ScanError!=""?c.ScanError:L.T("scanHint"));
            } else {
                var r=c.Recent;
                Txt("TaskNote").Text=r.Summary+L.F("quotaCount",r.Exhausted);
                if(r.Tasks.Count==0)sb.Append(L.T("noInterruptions"));
                foreach(var item in r.Tasks) {
                    sb.Append("["+item.Description+"]  "+(item.Title==""?L.T("untitled"):item.Title)+"\n");
                    sb.Append("  "+Clock.Local(item.Updated,"MM-dd HH:mm")+"   ·   "+item.ShortId+"   ·   "+Json.Fingerprint(item.Id).Substring(0,10)+"\n\n");
                }
            }
            string text=sb.ToString().Trim();
            if(taskBox.Text!=text)taskBox.Text=text;
        }
        void ShowCli() {
            try{Txt("CliLocation").Text=CliPath.Find(pathChoice);}
            catch{Txt("CliLocation").Text=L.T("cliMissing");}
        }
        internal bool SheetVisible(){return El<Border>("Shade").Visibility==Visibility.Visible;}
        internal void OpenSheet(string name,string title) {
            if(name=="ConfigBox") {
                ShowLanguages();
                if(!Demonstrating) {
                    pathChoice=Live.State.Cli;
                    Btn("McpCopy").Content=L.T("copyMcp");
                    El<CheckBox>("Notify").IsChecked=Live.State.Notifications;ShowCli();
                }
            }
            if(name=="LogBox") {
                var rows=Active.State.History;
                Txt("Entries").Text=rows.Count==0?L.T("emptyLog"):string.Join("\n",rows);
            }
            if(name=="ConfirmBox") {
                confirmedUser=Live.Latest.User;
                Txt("ConfirmMessage").Text=Prompt.Text.Trim();
            }
            Txt("SheetTitle").Text=title;
            El<ScrollViewer>("SheetScroll").ScrollToTop();
            foreach(var part in new[]{"LogBox","ConfigBox","ConfirmBox","TaskBox","QueueBox","StatsBox","PhoneBox"})
                El<StackPanel>(part).Visibility=part==name?Visibility.Visible:Visibility.Collapsed;
            El<Border>("Shade").Visibility=Visibility.Visible;
            foreach(var child in ((Grid)El<Border>("Shade").Parent).Children)
                if(child!=El<Border>("Shade"))((UIElement)child).IsEnabled=false;
            Btn("SheetClose").Focus();
        }
        internal void CloseSheet() {
            LanguagePicker.IsDropDownOpen=false;
            ResetExtras();
            El<Border>("Shade").Visibility=Visibility.Collapsed;
            foreach(UIElement child in ((Grid)El<Border>("Shade").Parent).Children)child.IsEnabled=true;
            Render();
        }
        async Task SaveConfigAsync() {
            if(!Demonstrating&&Live.Busy){MessageBox.Show(Win,L.T("waitSave"));return;}
            string oldLanguage=Live.State.Language;
            ApplyLanguage();
            if(Demonstrating){CloseSheet();return;}
            var state=Live.State;
            bool changed=pathChoice!=state.Cli;
            if(changed) {
                state.Stop();state.PhoneEnabled=false;state.Cli=pathChoice;
                Live.Latest=null;
                state.Log(L.T("cliChanged"));
            }
            state.Notifications=El<CheckBox>("Notify").IsChecked==true;
            if(oldLanguage==state.Language&&Prompt.Text!=state.Message&&Options.ValidMessage(Prompt.Text))state.Message=Prompt.Text.Trim();
            Live.Persist();CloseSheet();
            if(changed)await Check();
        }
        async Task ToggleAsync() {
            if(Demonstrating) {EndDemo();return;}
            if(Live.State.Running) {Live.Pause();return;}
            if(Live.Busy||Live.Faulted)return;
            if(resumeTab) {
                if(Live.Latest!=null&&!Live.State.HasPicks(Live.Latest.User)){await OpenQueue();return;}
                if(!RestoreRules.Armable(Live.Latest,Clock.Now))await Check();
                if(!Demonstrating&&resumeTab&&RestoreRules.Armable(Live.Latest,Clock.Now)){
                    if(!Live.State.HasPicks(Live.Latest.User)){await OpenQueue();return;}
                    try{Live.ArmRecovery();}catch(Notice ex){MessageBox.Show(Win,ex.Message);}
                }
                return;
            }
            if(watchTab) {
                try{await Live.StartHourly(El<CheckBox>("ScanOption").IsChecked==true);}
                catch(Notice ex){MessageBox.Show(Win,ex.Message);}
                return;
            }
            if(!Options.ValidMessage(Prompt.Text)) {Prompt.Focus();return;}
            if(Live.Latest==null || !Engine.CanArm(Live.Latest,Clock.Now))await Check();
            if(!Demonstrating&&Engine.CanArm(Live.Latest,Clock.Now))OpenSheet("ConfirmBox",L.T("startPing"));
        }
        internal void Confirm() {
            string body=Txt("ConfirmMessage").Text;
            CloseSheet();
            if(Demonstrating || !Options.ValidMessage(body) || !Engine.CanArm(Live.Latest,Clock.Now) ||
               confirmedUser!=Live.Latest.User || Live.Busy) {
                MessageBox.Show(Win,L.T("recheck"));return;
            }
            Live.State.Message=body;Prompt.Text=body;
            try {Live.Enable();}catch(Notice e){MessageBox.Show(Win,e.Message);}
        }
        internal void BeginDemo() {
            if(Live.State.Monitoring||Live.Testing)return;
            if(Sim!=null)Sim.Cancel();
            if(!Demonstrating)storedText=Prompt.Text;
            realStart=Clock.Now;virtualStart=realStart;
            if(Live.Busy)Live.Cancel();
            var sample=new DemoSession(virtualStart){ResumeDemo=resumeTab};
            Offline=sample;
            var c=new Controller(new Options{Language=L.Preference},s=>{},t=>sample);
            c.Now=()=>sample.Time;
            c.Latest=sample.Read();
            c.Changed=()=>{if(c==Sim)Render();};
            Sim=c;Prompt.Text=Sim.State.Message;
            Sim.State.Observe(c.Latest,virtualStart);
            if(resumeTab){
                Sim.State.Select(c.Latest.User,new System.Collections.Generic.List<Pick>{Pick.For(c.Latest.User,"demo-002",3,virtualStart)},L.T("continuePrompt"));
                Sim.ArmRecovery();
            }else Sim.Enable();
            Render();
        }
        string storedText;
        internal void EndDemo(){
            if(demoOnly){Exit();return;}
            if(Sim!=null)Sim.Cancel();
            Sim=null;Offline=null;SwitchLanguage(Live.State.Language);Prompt.Text=storedText??Live.State.Message;
            if(Live.CheckAt==0)Live.CheckAt=Clock.Now;
            Render();
        }
        internal async Task AdvanceDemo(long elapsed) {
            if(!Demonstrating||Sim.Busy)return;
            Offline.Time=virtualStart+elapsed+(elapsed>=6?Engine.Grace:0);
            if(elapsed>=6&&Offline.Count==0)await Sim.CheckAsync();
            if(Demonstrating)Render();
        }
        internal async Task TickAsync(){
            if(exit)return;
            if(Demonstrating){await AdvanceDemo(Clock.Now-realStart);return;}
            UpdateCounter();
            if(Live.CheckAt>0 && Live.CheckAt<=Clock.Now&&!Live.Busy&&!Live.Faulted) {
                if(SheetVisible()&&!Live.State.Monitoring)return;
                await Check();
            }
        }
        async Task Check() {
            if(demoOnly||Demonstrating||exit||Live.Faulted)return;
            await Live.CheckAsync();
        }
        void UpdateCounter() {
            var c=Active;
            var q=c.Latest;
            long target=c.State.Enabled?c.State.Anchor:(q!=null&&q.Five!=null?q.Five.End:0);
            long now=c.Now();
            bool noFive=q!=null&&q.Five==null;
            var count=Txt("Counter");
            if(noFive) {
                Txt("CounterLabel").Text=L.T("plan");
                count.FontSize=L.IsChinese?31:24;
                count.Text=q.Label=="Pro"?L.T("noFive"):L.T("noWindow");
                count.Padding=new Thickness(1,9,0,0);
                Txt("ResetText").Text=L.T("readOnly");
            } else {
                count.FontSize=51;
                count.Padding=new Thickness(0);
                Txt("CounterLabel").Text=Demonstrating?L.T("demoTimer"):L.T("countdown");
                count.Text=target>0?Clock.Remaining(target-now):"--:--:--";
                Txt("ResetText").Text=target>0?(target<=now?L.T("awaitingServer"):L.F("localReset",Clock.Local(target,"MM-dd  HH:mm:ss"))):
                    c.Busy?L.T("serverTime"):L.T("awaitingWindow");
            }
            string last=Demonstrating?L.T("demoOffline"):lastLive>0?L.F("lastCheck",Clock.Local(lastLive,"HH:mm:ss")):L.T("notRead");
            if(!Demonstrating && c.Busy)last+="   ·   "+L.T("connecting");
            else if(!Demonstrating && c.CheckAt>0 && c.State.Monitoring)last+="   ·   "+L.F("nextCheck",Clock.Local(c.CheckAt,"HH:mm:ss"));
            Txt("LastRead").Text=last;
            if(tray!=null) {
                string tip=L.Name+" · "+(Demonstrating?L.T("demo"):c.State.Recover?L.T("recoveryOn"):c.State.Hourly?L.T("hourlyOn"):c.State.Enabled?L.T("pingOn"):c.State.PhoneEnabled?L.T("phoneActive"):L.T("viewOnly"));
                if(c.State.Enabled && !Demonstrating && target>0)tip+="\n"+L.F("resets",Clock.Local(target,"MM-dd HH:mm:ss"));
                if(tip.Length>63)tip=tip.Substring(0,char.IsHighSurrogate(tip[61])?61:62)+"…";
                if(tray.Text!=tip)tray.Text=tip;
            }
        }
        void SetBar(string prefix,WindowInfo w,string empty) {
            Txt(prefix+"Left").Text=w==null?"—":w.Left+"%";
            Txt(prefix+"Text").Text=w==null?empty:(w.End==0?L.T("resetUnknown"):L.F("resets",Clock.Local(w.End,"MM-dd  HH:mm")));
            var bar=El<Border>(prefix+"Bar");
            bar.Width=w==null?0:246.0*w.Left/100;
            bar.Background=Paint(w!=null&&w.Left<=10?"#D48A25":prefix=="Week"?"#5876CB":"#11A18A");
        }
        internal void Render() {
            var c=Active;
            var q=c.Latest;
            var d=c.View;
            bool demo=Demonstrating;
            bool on=c.State.Enabled;
            bool pro=q!=null&&q.Label=="Pro"&&q.Five==null;
            string mode=demo?L.T("demo"):c.Faulted?L.T("stopped"):on?(d!=null&&d.Kind==ActionKind.Hold?L.T("rechecking"):L.T("pingActive")):q==null?(c.Busy?L.T("connecting"):L.T("disconnected")):L.T("viewOnly");
            bool watch=!demo&&watchTab;
            bool resume=resumeTab;
            bool running=c.State.Running;
            if(c.State.Recover&&!demo)mode=c.Reserved?L.T("resuming"):L.T("monitoring");
            if(c.State.Hourly)mode=L.T("hourlyTab");
            if(!running&&c.State.PhoneEnabled)mode=L.T("notifying");
            if(c.Testing)mode=L.T("testing");
            Txt("ModeText").Text=mode;
            Btn("ResumeTab").Background=Paint(resume?"#DDF4EE":"#FFFFFF");
            Btn("ResumeTab").Foreground=Paint(resume?"#006E62":"#63797A");
            Btn("ResumeTab").IsEnabled=resume||!running;
            Btn("AutoTab").Background=Paint(watch||resume?"#FFFFFF":"#DDF4EE");
            Btn("WatchTab").Background=Paint(watch?"#DDF4EE":"#FFFFFF");
            Btn("AutoTab").Foreground=Paint(watch||resume?"#63797A":"#006E62");
            Btn("WatchTab").Foreground=Paint(watch?"#006E62":"#63797A");
            Btn("AutoTab").IsEnabled=(!watch&&!resume)||!running;
            Btn("WatchTab").IsEnabled=watch||!running;
            Txt("ModeHint").Text=resume?L.T("resumeHint"):watch?L.T("watchHint"):L.T("onceHint");
            El<Border>("ResumeBox").Visibility=resume?Visibility.Visible:Visibility.Collapsed;
            El<Border>("WatchBox").Visibility=watch?Visibility.Visible:Visibility.Collapsed;
            Prompt.Visibility=watch||resume?Visibility.Collapsed:Visibility.Visible;
            El<CheckBox>("ScanOption").IsEnabled=!running;
            El<System.Windows.Shapes.Ellipse>("StatusDot").Fill=Paint(demo?"#FFE099":c.State.Monitoring||c.Testing?"#65F9C5":"#B7D6D7");
            Txt("PlanText").Text=q==null?"Codex CLI":"ChatGPT "+q.Label;
            string empty=q==null?L.T("syncing"):L.T("unavailable");
            SetBar("Five",q==null?null:q.Five,pro?L.T("notApplicable"):empty);
            SetBar("Week",q==null?null:q.Week,empty);
            if(q!=null && q.Five!=null && on && c.State.Anchor>0 && q.Five.End!=c.State.Anchor)
                Txt("FiveText").Text=q.Five.End>0?L.F("resets",Clock.Local(q.Five.End,"MM-dd  HH:mm")):L.T("resetUnknown");
            Prompt.IsReadOnly=on||demo;
            Prompt.Background=Paint(on?"#F2F6F6":"#F7F9FA");
            string title=d==null?L.T("waitingCli"):d.Title;
            string note=d==null?L.T("firstRun"):d.Detail;
            if(demo){
                title=Offline.Count==0?L.T("demoWaiting"):L.F("demoSent",Offline.Count);
                note=Offline.Count==0?L.T("demoCheck"):L.T("demoNext");
                if(resume) {
                    title=Offline.Count==0?L.T("demoLimit"):L.T("demoResumed");
                    note=Offline.Count==0?L.T("demoVerify"):L.T("demoResult");
                }
            }else if(resume && !running && !c.Busy && q!=null && !c.Faulted && Engine.Unsupported(q)==""){
                title=c.State.HasPicks(q.User)?L.T("readyQueue"):L.T("chooseFirst");
                note=L.T("risk");
            }else if(watch && !running && !c.Busy && q!=null && !c.Faulted){
                title=L.T("hourlyInfo");
                note=pro?L.T("proHint"):L.T("hourlyHint");
            }else if(!resume&&!watch&&!on&&!Options.ValidMessage(Prompt.Text)){
                title=L.T("messageInvalid");note=L.T("lengthHint");
            }
            Txt("Explanation").Text=title;Txt("Explanation").ToolTip=title;Txt("Hint").Text=note;Txt("Hint").ToolTip=note;
            Txt("Explanation").Foreground=Paint(d!=null && d.Kind==ActionKind.Hold&&!pro&&(!watch||running||q==null)?"#9D570A":"#1F4446");
            Btn("Settings").IsEnabled=!c.Testing;
            Btn("LanguageButton").IsEnabled=!c.Testing;
            Btn("Demo").IsEnabled=demo||(!c.State.Monitoring&&!c.Testing);
            Btn("Demo").Content=demo?L.T("replay"):L.T("demo");
            if(demo) {

                Btn("Toggle").Content=demoOnly?L.T("exitDemo"):L.T("myAccount");
            } else Btn("Toggle").Content=on?L.T("stopPing"):pro?L.T("proPing"):q==null?L.T("waitingCli"):Engine.Unsupported(q)!=""?L.T("disabled"):!Engine.ValidEnd(q.Five,Clock.Now,Engine.Period)?L.T("waitValid"):L.T("startPing");
            Btn("Toggle").IsEnabled=demo||on||(!c.Busy&&!c.Faulted&&Engine.Unsupported(q)==""&&Engine.ValidEnd(q.Five,Clock.Now,Engine.Period)&&Options.ValidMessage(Prompt.Text));
            if(resume&&!demo){
                Btn("Toggle").Content=c.State.Recover?L.T("stopResume"):pro?L.T("proNoWindow"):q==null?L.T("waitingCli"):Engine.Unsupported(q)!=""?L.T("disabled"):L.T("startResume");
                Btn("Toggle").IsEnabled=c.State.Recover||(!c.Busy&&!c.Faulted&&Engine.Unsupported(q)==""&&Engine.ValidEnd(q.Five,Clock.Now,Engine.Period));
            }
            if(watch) {
                Btn("Toggle").Content=c.State.Hourly?L.T("stopHourly"):L.T("startHourly");
                Btn("Toggle").IsEnabled=c.State.Hourly||(!c.Busy&&!c.Faulted&&q!=null&&q.User!="");
            }
            Btn("Toggle").Background=Paint(running&&!demo?"#28525B":"#007667");
            Btn("Refresh").IsEnabled=!c.Busy&&!c.Faulted;
            Btn("Refresh").Visibility=demo?Visibility.Collapsed:Visibility.Visible;
            Txt("RefreshText").Text=c.Busy?L.T("checking"):L.T("refresh");
            RenderExtras();
            Btn("CloseButton").ToolTip=Live.State.Monitoring?L.T("hide"):L.T("exit");
            if(stopItem!=null)stopItem.Enabled=Live.State.Monitoring;
            if(SheetVisible()&&El<StackPanel>("TaskBox").Visibility==Visibility.Visible)RenderTasks();
            UpdateCounter();
        }
        void SetupTray() {
            icon=Draw.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            tray=new Forms.NotifyIcon{Icon=icon,Text=L.Name,Visible=true};
            var list=new Forms.ContextMenuStrip();
            list.Items.Add(L.T("showWindow"),null,delegate{Show();});
            list.Items.Add(L.T("refreshQuota"),null,async delegate{await Check();});
            stopItem=new Forms.ToolStripMenuItem(L.T("stopAll"));
            stopItem.Click+=delegate{
                Live.State.PhoneEnabled=false;
                if(Live.State.Running)Live.Pause();
                else {Live.Cancel();Live.State.Log(L.T("phoneOff"));Live.Persist();Render();}
            };
            stopItem.Enabled=Live.State.Monitoring;list.Items.Add(stopItem);
            list.Items.Add(new Forms.ToolStripSeparator());
            list.Items.Add(L.T("quit"),null,delegate{Exit();});
            tray.ContextMenuStrip=list;
            tray.MouseClick+=delegate(object s,Forms.MouseEventArgs a){if(a.Button==Forms.MouseButtons.Left)Show();};
            tray.BalloonTipClicked+=delegate{Show();};
        }
        void RemoveTray() {
            if(tray==null)return;
            tray.Visible=false;tray.ContextMenuStrip.Dispose();tray.Dispose();tray=null;
            if(icon!=null)icon.Dispose();
        }
        internal void Show(){if(exit)return;Win.Show();Win.WindowState=WindowState.Normal;Win.Activate();}
        internal void Hide(){if(tray==null)return;Win.Hide();if(!notified){Balloon(L.T("hidden"));notified=true;}}
        void Balloon(string message) {if(tray!=null)tray.ShowBalloonTip(4500,L.Name,message,Forms.ToolTipIcon.Info);}
        internal void Exit(){exit=true;Win.Close();}
    }
}
