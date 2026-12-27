using System;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
[assembly: AssemblyTitle(AutoPilot.Brand.Name)]
[assembly: AssemblyDescription("Monitor Codex usage and resume selected conversations on Windows. Independent community software.")]

namespace AutoPilot {
    static class Program {
        [STAThread]
        public static int Main(string[] args) {
            bool demo=Array.Exists(args,a=>a=="--demo");
            L.Use(L.DefaultLanguage);  // Saved profiles can still opt into the Windows display language.
            if(demo)foreach(string arg in args)if(arg.StartsWith("--lang=",StringComparison.OrdinalIgnoreCase))
                L.Use(L.Normalize(arg.Substring(7))==""?L.DefaultLanguage:arg.Substring(7));
            string ident=WindowsIdentity.GetCurrent().User.Value;
            string key=@"Local\CodexAutoPilot-"+ident+(demo?"-demo":"");
            try {
                bool first;
                using(var signal=new EventWaitHandle(false,EventResetMode.AutoReset,key,out first)) {
                    if(!first) {signal.Set();return 0;}
                    if(demo) return Launch(signal,null);
                    string home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Brand.DataFolder);
                    Directory.CreateDirectory(home);
                    using(var held=new FileStream(Path.Combine(home,"session.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None))
                        return Launch(signal,new Store(home));
                }
            } catch(IOException) {
                MessageBox.Show(L.T("fileLock"),L.Name);
            } catch(Exception) {
                MessageBox.Show(L.T("startupError"),L.Name);
            }
            return 1;
        }
        static int Launch(EventWaitHandle signal,Store store) {
            var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
            bool demo=store==null;
            Options state;
            try{state=demo?new Options():store.Load();}
            catch {
                if(MessageBox.Show(L.T("corrupt"),L.Name,
                   MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return 1;
                File.Move(store.FileName,store.FileName+".invalid-"+Guid.NewGuid().ToString("N"));
                state=new Options {LastAttempt=Clock.Now};
                state.Log(L.T("resetConfig"));store.Save(state);
            }
            if(demo)state.Language=L.Preference;
            else L.Use(state.Language);
            var c=new Controller(state,o=>{if(!demo)store.Save(o);},token=>{
                if(demo)throw new InvalidOperationException();
                return new CodexSession(state.Cli,Path.Combine(store.Folder,"empty"),token,state.Recover);
            });
            if(!demo)c.ConnectSpeed=token=>new CodexSession(CliPath.ForSpeed(state.Cli),Path.Combine(store.Folder,"empty"),token,false);
            var dashboard=new Dashboard(c,demo);
            app.MainWindow=dashboard.Win;
            var registration=ThreadPool.RegisterWaitForSingleObject(signal,delegate{
                app.Dispatcher.BeginInvoke(new Action(dashboard.Show));
            },null,Timeout.Infinite,false);
            try {dashboard.Run();}finally{registration.Unregister(null);}
            return 0;
        }
    }
}
