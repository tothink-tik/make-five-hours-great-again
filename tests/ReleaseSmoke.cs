using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Security.Principal;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

// Loads the unmodified deliverable in its offline demo. No user state, account or CLI access.
internal static class ReleaseSmoke {
    static int phase;
    static string result="Not started";
    static Window window;
    static DateTime started;
    static void Require(bool value,string name) {
        if(!value)throw new Exception(name);
        Console.WriteLine("OK "+name);
    }
    static void Click(string name) {
        var b=(Button)window.FindName(name);
        if(!b.IsEnabled)throw new Exception("disabled "+name);
        b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }
    [STAThread]
    static int Main(string[] args) {
        string exe=Path.GetFullPath(args.Length==0?@"release\1.3.2\让五小时再次伟大.exe":args[0]);
        var built=Assembly.LoadFrom(exe);
        string eventName=@"Local\CodexAutoPilot-"+WindowsIdentity.GetCurrent().User.Value+"-demo";
        EventWaitHandle existing;
        if(EventWaitHandle.TryOpenExisting(eventName,out existing)) {existing.Close();Console.WriteLine("Demo already active");return 2;}
        var timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(180)};
        timer.Tick+=delegate{
            try {
                if((DateTime.Now-started).TotalSeconds>22)throw new Exception("timeout");
                if(phase==0){
                    window=Application.Current.MainWindow;
                    if(window==null||!window.IsLoaded)return;
                    Require(window.Title=="让五小时再次伟大"&&((TextBlock)window.FindName("ProductName")).Text==window.Title,"renamed application title");
                    Require(((TextBlock)window.FindName("ModeText")).Text=="离线演示","standalone demo started");
                    Click("Minimize");
                    Require(!window.IsVisible,"minimize to tray");
                    using(var signal=EventWaitHandle.OpenExisting(eventName)){signal.Set();}
                    phase=1;
                } else if(phase==1) {
                    if(!window.IsVisible)return;
                    Require(window.IsVisible,"restore on duplicate launch signal");
                    window.Hide();
                    phase=2;
                } else if(phase==2) {
                    var title=((TextBlock)window.FindName("Explanation")).Text;
                    if(!title.Contains("模拟已向原会话"))return;
                    Require(((TextBlock)window.FindName("FiveLeft")).Text=="99%","simulated message and new countdown");
                    Require(((TextBlock)window.FindName("RecentSpeed")).Text=="40.0 tok/s","demo speed from simulated token count");
                    Click("Stats");
                    Require(((StackPanel)window.FindName("DayRows")).Children.Count==8&&
                         !((Button)window.FindName("RunSpeed")).IsEnabled,"daily table and disabled live test in offline demo");
                    Click("SheetClose");
                    Click("EditQueue");
                    Require(((TextBlock)window.FindName("PickTotal")).Text.StartsWith("已选 1")&&
                         ((TextBox)window.FindName("ResumePrompt")).IsReadOnly,"isolated demo selection");
                    Click("SheetClose");
                    Require(!((Button)window.FindName("Phone")).IsEnabled,"demo cannot contact Telegram");
                    Click("History");
                    Require(((TextBlock)window.FindName("Entries")).Text.Contains("原会话已收到"),"history view");
                    Click("SheetClose");
                    Click("Demo");
                    Require(((TextBlock)window.FindName("FiveLeft")).Text=="0%","simulation reset");
                    timer.Stop();result="PASS";Click("Toggle");
                }
            } catch(Exception e){timer.Stop();result=e.ToString();Application.Current.Shutdown();}
        };
        started=DateTime.Now;
        timer.Start();
        int status=(int)built.EntryPoint.Invoke(null,new object[]{new[]{"--demo"}});
        Console.WriteLine(result);
        return status==0 && result=="PASS"?0:1;
    }
}
