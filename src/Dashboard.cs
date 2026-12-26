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
                Win.Title=Brand.Name;
                Txt("ProductName").Text=Brand.Name;
                Txt("ProductVersion").Text=Brand.Version;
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
            Btn("Tasks").Click+=delegate{OpenSheet("TaskBox","中断与失败的任务");RenderTasks();};
            Btn("CheckTasks").Click+=async delegate{await Active.ScanOnly();RenderTasks();};
            Btn("McpCopy").Click+=delegate{CopyMcp();};
            Prompt.TextChanged+=delegate{if(!Demonstrating&&!Live.State.Enabled)Render();};
            Btn("Demo").Click+=delegate{BeginDemo();};
            Btn("Toggle").Click+=async delegate{await ToggleAsync();};
            Btn("Confirm").Click+=delegate{Confirm();};
            Btn("History").Click+=delegate{OpenSheet("LogBox","运行记录");};
            Btn("Settings").Click+=delegate{OpenSheet("ConfigBox","设置");};
            Btn("SheetClose").Click+=delegate{CloseSheet();};
            Btn("Minimize").Click+=delegate{Hide();};
            Btn("CloseButton").Click+=delegate{Win.Close();};
            Btn("Refresh").Click+=async delegate{await Check();};
            Btn("Pick").Click+=delegate{
                var picker=new Microsoft.Win32.OpenFileDialog {Title="选择官方 Codex CLI",Filter="Codex CLI|codex.exe",CheckFileExists=true};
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
            if(!File.Exists(bridge)){MessageBox.Show(Win,"请将压缩包里的 CodexBridge.exe 和主程序放在同一个文件夹。");return;}
            string[] args=string.IsNullOrWhiteSpace(pathChoice)?new[]{"--mcp"}:new[]{"--mcp","--codex",pathChoice};
            var config=new {mcpServers=new {codex_autopilot=new {command=bridge,args=args}}};
            try {
                Clipboard.SetText(Json.Serializer().Serialize(config));
                Btn("McpCopy").Content="已复制，只读工具不会自动发信";
            }catch{MessageBox.Show(Win,"剪贴板暂时不可用，请稍后重试。");}
        }
        void RenderTasks() {
            var c=Active;
            var taskBox=El<TextBox>("TaskRows");
            var sb=new System.Text.StringBuilder();
            Btn("CheckTasks").IsEnabled=!c.Busy;
            Btn("CheckTasks").Content=c.Busy?"检查中…":Demonstrating?"查看模拟任务":"检查最近的本地会话";
            if(c.Recent==null) {
                Txt("TaskNote").Text=Demonstrating?"本页使用演示数据。":"手动检查只查看最近 20 个本地 Codex 会话，不提交任务。";
                sb.Append(c.Busy?"正在检查，请稍候。":c.ScanError!=""?c.ScanError:"点击下方按钮开始。\n\n只查看最新轮次状态。本地可见的会话可能来自不同登录，标题只显示在当前窗口。");
            } else {
                var r=c.Recent;
                Txt("TaskNote").Text=r.Summary+"。其中额度耗尽 "+r.Exhausted+" 个。";
                if(r.Tasks.Count==0)sb.Append("在已确认状态的会话中，没有发现中断或失败。");
                foreach(var item in r.Tasks) {
                    sb.Append("【"+item.Description+"】  "+(item.Title==""?"未命名会话":item.Title)+"\n");
                    sb.Append("  "+Clock.Local(item.Updated,"MM-dd HH:mm")+"   ·   "+item.ShortId+"   ·   "+Json.Fingerprint(item.Id).Substring(0,10)+"\n\n");
                }
            }
            string text=sb.ToString().Trim();
            if(taskBox.Text!=text)taskBox.Text=text;
        }
        void ShowCli() {
            try{Txt("CliLocation").Text=CliPath.Find(pathChoice);}
            catch{Txt("CliLocation").Text="尚未找到官方 codex.exe";}
        }
        internal bool SheetVisible(){return El<Border>("Shade").Visibility==Visibility.Visible;}
        internal void OpenSheet(string name,string title) {
            if(name=="ConfigBox") {
                pathChoice=Live.State.Cli;
                Btn("McpCopy").Content="复制 Agent 的 MCP 配置";
                El<CheckBox>("Notify").IsChecked=Live.State.Notifications;ShowCli();
            }
            if(name=="LogBox") {
                var rows=Active.State.History;
                Txt("Entries").Text=rows.Count==0?"暂无记录。开启、暂停和发送结果会出现在这里。":string.Join("\n",rows);
            }
            if(name=="ConfirmBox") {
                confirmedUser=Live.Latest.User;
                Txt("ConfirmMessage").Text=Prompt.Text.Trim();
            }
            Txt("SheetTitle").Text=title;
            foreach(var part in new[]{"LogBox","ConfigBox","ConfirmBox","TaskBox","QueueBox","StatsBox","PhoneBox"})
                El<StackPanel>(part).Visibility=part==name?Visibility.Visible:Visibility.Collapsed;
            El<Border>("Shade").Visibility=Visibility.Visible;
            foreach(var child in ((Grid)El<Border>("Shade").Parent).Children)
                if(child!=El<Border>("Shade"))((UIElement)child).IsEnabled=false;
            Btn("SheetClose").Focus();
        }
        internal void CloseSheet() {
            ResetExtras();
            El<Border>("Shade").Visibility=Visibility.Collapsed;
            foreach(UIElement child in ((Grid)El<Border>("Shade").Parent).Children)child.IsEnabled=true;
            Render();
        }
        async Task SaveConfigAsync() {
            if(Live.Busy){MessageBox.Show(Win,"请等待本轮检查结束后再保存。");return;}
            var state=Live.State;
            bool changed=pathChoice!=state.Cli;
            if(changed) {
                state.Stop();state.PhoneEnabled=false;state.Cli=pathChoice;
                Live.Latest=null;
                state.Log("CLI 路径已变化，自动操作与手机通知已停用。");
            }
            state.Notifications=El<CheckBox>("Notify").IsChecked==true;
            if(Options.ValidMessage(Prompt.Text))state.Message=Prompt.Text.Trim();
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
            if(!Demonstrating&&Engine.CanArm(Live.Latest,Clock.Now))OpenSheet("ConfirmBox","开启自动打卡");
        }
        internal void Confirm() {
            string body=Txt("ConfirmMessage").Text;
            CloseSheet();
            if(Demonstrating || !Options.ValidMessage(body) || !Engine.CanArm(Live.Latest,Clock.Now) ||
               confirmedUser!=Live.Latest.User || Live.Busy) {
                MessageBox.Show(Win,"账号或额度已变化，请重新检查后开启。");return;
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
            var c=new Controller(new Options(),s=>{},t=>sample);
            c.Now=()=>sample.Time;
            c.Latest=sample.Read();
            c.Changed=()=>{if(c==Sim)Render();};
            Sim=c;Prompt.Text=Sim.State.Message;
            Sim.State.Observe(c.Latest,virtualStart);
            if(resumeTab){
                Sim.State.Select(c.Latest.User,new System.Collections.Generic.List<Pick>{Pick.For(c.Latest.User,"demo-002",3,virtualStart)},"继续");
                Sim.ArmRecovery();
            }else Sim.Enable();
            Render();
        }
        string storedText;
        internal void EndDemo(){
            if(demoOnly){Exit();return;}
            if(Sim!=null)Sim.Cancel();
            Sim=null;Offline=null;Prompt.Text=storedText??Live.State.Message;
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
                Txt("CounterLabel").Text="当前套餐";
                count.FontSize=31;
                count.Text=q.Label=="Pro"?"无五小时限制":"未提供五小时窗口";
                count.Padding=new Thickness(1,9,0,0);
                Txt("ResetText").Text="仅查看额度  ·  不会自动发信";
            } else {
                count.FontSize=51;
                count.Padding=new Thickness(0);
                Txt("CounterLabel").Text=Demonstrating?"模拟重置倒计时":"距五小时额度重置";
                count.Text=target>0?Clock.Remaining(target-now):"--:--:--";
                Txt("ResetText").Text=target>0?(target<=now?"已到预计时间，等待服务端确认":"预计重置   "+Clock.Local(target,"MM-dd  HH:mm:ss")+"   ·   本地时间"):
                    c.Busy?"正在读取服务端时间":"等待有效的五小时窗口";
            }
            string last=Demonstrating?"演示数据  ·  不联网，不使用真实额度":lastLive>0?"上次检查  "+Clock.Local(lastLive,"HH:mm:ss"):"尚未取得额度";
            if(!Demonstrating && c.Busy)last+="   ·   正在连接";
            else if(!Demonstrating && c.CheckAt>0 && c.State.Monitoring)last+="   ·   下次检查  "+Clock.Local(c.CheckAt,"HH:mm:ss");
            Txt("LastRead").Text=last;
            if(tray!=null) {
                string tip=Brand.Name+" · "+(Demonstrating?"离线演示":c.State.Recover?"额度续跑已开启":c.State.Hourly?"每小时提醒已开启":c.State.Enabled?"打卡已开启":c.State.PhoneEnabled?"完成通知已开启":"仅查看");
                if(c.State.Enabled && !Demonstrating && target>0)tip+="\n预计重置 "+Clock.Local(target,"MM-dd HH:mm:ss");
                if(tray.Text!=tip)tray.Text=tip;
            }
        }
        void SetBar(string prefix,WindowInfo w,string empty) {
            Txt(prefix+"Left").Text=w==null?"—":w.Left+"%";
            Txt(prefix+"Text").Text=w==null?empty:(w.End==0?"等待重置时间":"重置于 "+Clock.Local(w.End,"MM-dd  HH:mm"));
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
            string mode=demo?"离线演示":c.Faulted?"已停止":on?(d!=null&&d.Kind==ActionKind.Hold?"等待复查":"自动打卡中"):q==null?(c.Busy?"正在连接":"未连接"):"仅查看";
            bool watch=!demo&&watchTab;
            bool resume=resumeTab;
            bool running=c.State.Running;
            if(c.State.Recover&&!demo)mode=c.Reserved?"正在续跑":"额度续跑中";
            if(c.State.Hourly)mode="每小时提醒";
            if(!running&&c.State.PhoneEnabled)mode="完成通知中";
            if(c.Testing)mode="测速中";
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
            Txt("ModeHint").Text=resume?"原会话  ·  不代审批":watch?"仅通知  ·  不自动发信":"每轮最多一次  ·  使用套餐额度";
            El<Border>("ResumeBox").Visibility=resume?Visibility.Visible:Visibility.Collapsed;
            El<Border>("WatchBox").Visibility=watch?Visibility.Visible:Visibility.Collapsed;
            Prompt.Visibility=watch||resume?Visibility.Collapsed:Visibility.Visible;
            El<CheckBox>("ScanOption").IsEnabled=!running;
            El<System.Windows.Shapes.Ellipse>("StatusDot").Fill=Paint(demo?"#FFE099":c.State.Monitoring||c.Testing?"#65F9C5":"#B7D6D7");
            Txt("PlanText").Text=q==null?"Codex CLI":"ChatGPT "+q.Label;
            string empty=q==null?"等待同步":"未提供此窗口";
            SetBar("Five",q==null?null:q.Five,pro?"当前套餐不适用":empty);
            SetBar("Week",q==null?null:q.Week,empty);
            if(q!=null && q.Five!=null && on && c.State.Anchor>0 && q.Five.End!=c.State.Anchor)
                Txt("FiveText").Text=q.Five.End>0?"最新读数 "+Clock.Local(q.Five.End,"MM-dd  HH:mm"):"等待重置时间";
            Prompt.IsReadOnly=on||demo;
            Prompt.Background=Paint(on?"#F2F6F6":"#F7F9FA");
            string title=d==null?"等待连接":d.Title;
            string note=d==null?"首次运行只读取额度。":d.Detail;
            if(demo){
                title=Offline.Count==0?"模拟 Plus 用户，等待重置":"演示完成，模拟发送 "+Offline.Count+" 条";
                note=Offline.Count==0?"倒计时结束后会模拟核对额度和发信。":"已切换到模拟的新窗口。本轮不会再发，没有使用真实额度。";
                if(resume) {
                    title=Offline.Count==0?"已检测到模拟额度耗尽":"模拟已向原会话发送“继续”";
                    note=Offline.Count==0?"即将模拟核对额度和原会话最后一轮的中断原因。":"模拟续跑 1 个任务，跳过 1 个手动停止的会话。没有使用真实额度。";
                }
            }else if(resume && !running && !c.Busy && q!=null && !c.Faulted && Engine.Unsupported(q)==""){
                title=c.State.HasPicks(q.User)?"额度恢复后，按优先级续跑已选对话":"先选择允许续跑的对话，再开启自动续跑";
                note="会消耗额度，并可能在原项目中修改文件。手动停止的任务将跳过。";
            }else if(watch && !running && !c.Busy && q!=null && !c.Faulted){
                title="开启时立即检查，之后每小时一次";
                note=pro?"Pro 没有五小时窗口，勾选上方选项可获取任务提醒。":"五小时剩余大于 0 时通知。勾选后也会提醒中断和失败的任务。";
            }else if(!resume&&!watch&&!on&&!Options.ValidMessage(Prompt.Text)){
                title="请填写一行有效消息";note="内容必须为 1 到 80 个字符。";
            }
            Txt("Explanation").Text=title;Txt("Hint").Text=note;Txt("Hint").ToolTip=note;
            Txt("Explanation").Foreground=Paint(d!=null && d.Kind==ActionKind.Hold&&!pro&&(!watch||running||q==null)?"#9D570A":"#1F4446");
            Btn("Settings").IsEnabled=!demo&&!c.Testing;
            Btn("Demo").IsEnabled=demo||(!c.State.Monitoring&&!c.Testing);
            Btn("Demo").Content=demo?"再演示一次":"离线演示";
            if(demo) {

                Btn("Toggle").Content=demoOnly?"退出演示":"返回我的账号";
            } else Btn("Toggle").Content=on?"关闭自动打卡":pro?"Pro 无需打卡":q==null?"等待连接":Engine.Unsupported(q)!=""?"暂不可开启":!Engine.ValidEnd(q.Five,Clock.Now,Engine.Period)?"等待有效窗口":"开启自动打卡";
            Btn("Toggle").IsEnabled=demo||on||(!c.Busy&&!c.Faulted&&Engine.Unsupported(q)==""&&Engine.ValidEnd(q.Five,Clock.Now,Engine.Period)&&Options.ValidMessage(Prompt.Text));
            if(resume&&!demo){
                Btn("Toggle").Content=c.State.Recover?"关闭自动续跑":pro?"Pro 无五小时窗口":q==null?"等待连接":Engine.Unsupported(q)!=""?"暂不可开启":"开启自动续跑";
                Btn("Toggle").IsEnabled=c.State.Recover||(!c.Busy&&!c.Faulted&&Engine.Unsupported(q)==""&&Engine.ValidEnd(q.Five,Clock.Now,Engine.Period));
            }
            if(watch) {
                Btn("Toggle").Content=c.State.Hourly?"关闭每小时提醒":"开启每小时提醒";
                Btn("Toggle").IsEnabled=c.State.Hourly||(!c.Busy&&!c.Faulted&&q!=null&&q.User!="");
            }
            Btn("Toggle").Background=Paint(running&&!demo?"#28525B":"#007667");
            Btn("Refresh").IsEnabled=!c.Busy&&!c.Faulted;
            Btn("Refresh").Visibility=demo?Visibility.Collapsed:Visibility.Visible;
            Txt("RefreshText").Text=c.Busy?"检查中":"刷新";
            RenderExtras();
            Btn("CloseButton").ToolTip=Live.State.Monitoring?"收起到系统托盘":"退出";
            if(stopItem!=null)stopItem.Enabled=Live.State.Monitoring;
            if(SheetVisible()&&El<StackPanel>("TaskBox").Visibility==Visibility.Visible)RenderTasks();
            UpdateCounter();
        }
        void SetupTray() {
            icon=Draw.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            tray=new Forms.NotifyIcon{Icon=icon,Text=Brand.Name,Visible=true};
            var list=new Forms.ContextMenuStrip();
            list.Items.Add("显示主窗口",null,delegate{Show();});
            list.Items.Add("刷新额度",null,async delegate{await Check();});
            stopItem=new Forms.ToolStripMenuItem("停止自动操作与手机通知");
            stopItem.Click+=delegate{
                Live.State.PhoneEnabled=false;
                if(Live.State.Running)Live.Pause();
                else {Live.Cancel();Live.State.Log("手机通知已关闭。");Live.Persist();Render();}
            };
            stopItem.Enabled=Live.State.Monitoring;list.Items.Add(stopItem);
            list.Items.Add(new Forms.ToolStripSeparator());
            list.Items.Add("退出程序",null,delegate{Exit();});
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
        internal void Hide(){if(tray==null)return;Win.Hide();if(!notified){Balloon("已收起到系统托盘。单击图标可打开窗口，右键可退出。");notified=true;}}
        void Balloon(string message) {if(tray!=null)tray.ShowBalloonTip(4500,Brand.Name,message,Forms.ToolTipIcon.Info);}
        internal void Exit(){exit=true;Win.Close();}
    }
}
