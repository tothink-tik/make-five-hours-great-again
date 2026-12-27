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
        string exe=Path.GetFullPath(args.Length==0?@"release\1.6.0\MakeFiveHoursGreatAgain.exe":args[0]);
        var built=Assembly.LoadFrom(exe);
        var file=System.Diagnostics.FileVersionInfo.GetVersionInfo(exe);
        Require(Path.GetFileName(exe)=="MakeFiveHoursGreatAgain.exe"&&file.ProductName=="Make Five Hours Great Again"&&
            file.FileDescription=="Make Five Hours Great Again","English portable filename and Windows file properties");
        // A new user on a non-English desktop should see English before changing preferences.
        Thread.CurrentThread.CurrentUICulture=new System.Globalization.CultureInfo("zh-CN");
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
                    Require(window.Title=="Make Five Hours Great Again"&&((TextBlock)window.FindName("ProductName")).Text=="Five Hours","English application title on a Chinese desktop");
                    Require(((TextBlock)window.FindName("ModeText")).Text=="Offline demo"&&
                            ((Button)window.FindName("Settings")).Content.ToString()=="Settings","offline demo starts in English without a language flag");
                    Click("LanguageButton");
                    phase=3;
                } else if(phase==3) {
                    var picker=(ComboBox)window.FindName("LanguagePicker");
                    Require(picker.Items.Count==built.GetManifestResourceNames().Count(n=>n.StartsWith("loc."))+1&&picker.IsVisible&&picker.IsDropDownOpen,"globe shows all languages and system default (count="+picker.Items.Count+", visible="+picker.IsVisible+", open="+picker.IsDropDownOpen+")");
                    Require((string)picker.SelectedValue=="en"&&((Button)window.FindName("LanguageButton")).ToolTip.ToString()=="Display language",
                            "English selected by default with an English tooltip");
                    picker.IsDropDownOpen=false;picker.SelectedValue="zh-CN";Click("SaveConfig");
                    Require(window.Title=="让五小时再次伟大"&&((Button)window.FindName("Settings")).Content.ToString()=="设置","live switch to Simplified Chinese");
                    Click("Settings");picker.SelectedValue="zh-TW";Click("SaveConfig");
                    Require(window.Title=="讓五小時再次偉大"&&((Button)window.FindName("Settings")).Content.ToString()=="設定","live switch to Traditional Chinese");
                    Click("Settings");picker.SelectedValue="ja";Click("SaveConfig");
                    Require(((Button)window.FindName("Settings")).Content.ToString()=="設定"&&
                            ((Button)window.FindName("History")).Content.ToString()=="履歴","live switch to Japanese");
                    Click("Settings");picker.SelectedValue="ko";Click("SaveConfig");
                    Require(((Button)window.FindName("Settings")).Content.ToString()=="설정","live switch to Korean");
                    foreach(string code in built.GetManifestResourceNames().Where(n=>n.StartsWith("loc.")).Select(n=>n.Substring(4))
                            .Except(new[]{"zh-CN","zh-TW","en","ja","ko"}).OrderBy(n=>n)){
                        Click("Settings");picker.SelectedValue=code;Click("SaveConfig");
                        Require(string.Equals(window.Language.IetfLanguageTag,code,StringComparison.OrdinalIgnoreCase)&&
                            ((Button)window.FindName("Settings")).Content.ToString()==(string)window.Resources["loc.settings"],
                            "live switch to "+code);
                    }
                    Click("Settings");picker.SelectedValue="en";Click("SaveConfig");
                    Require(window.Title=="Make Five Hours Great Again"&&((Button)window.FindName("Settings")).Content.ToString()=="Settings",
                            "switch back to English without restarting");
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
                    if(title!=(string)window.Resources["loc.demoResumed"])return;
                    Require(((TextBlock)window.FindName("FiveLeft")).Text=="99%","simulated message and new countdown");
                    Require(((TextBlock)window.FindName("RecentSpeed")).Text=="40.0 tok/s","demo speed from simulated token count");
                    Click("Stats");
                    Require(((StackPanel)window.FindName("DayRows")).Children.Count==8&&
                         !((Button)window.FindName("RunSpeed")).IsEnabled,"daily table and disabled live test in offline demo");
                    Click("SheetClose");
                    Click("EditQueue");
                    Require(((TextBlock)window.FindName("PickTotal")).Text.StartsWith("Selected 1")&&
                         ((TextBox)window.FindName("ResumePrompt")).IsReadOnly,"isolated demo selection");
                    Click("SheetClose");
                    Require(!((Button)window.FindName("Phone")).IsEnabled,"demo cannot contact Telegram");
                    Click("History");
                    Require(((TextBlock)window.FindName("Entries")).Text.Contains("Resume prompt delivered."),"history view");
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
