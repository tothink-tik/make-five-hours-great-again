using System;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
[assembly: AssemblyTitle(AutoPilot.Brand.Name)]
[assembly: AssemblyDescription("Codex 五小时额度监测与自动续跑 · 非官方本地工具")]

namespace AutoPilot {
    static class Program {
        [STAThread]
        public static int Main(string[] args) {
            bool demo=Array.Exists(args,a=>a=="--demo");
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
                MessageBox.Show("无法取得本机记录的独占访问权。请确认没有另一份程序在运行，且本地应用数据目录可写。",Brand.Name);
            } catch(Exception) {
                MessageBox.Show("无法打开程序。请确认已启用 .NET Framework 4.8，并允许程序写入本地应用数据目录。",Brand.Name);
            }
            return 1;
        }
        static int Launch(EventWaitHandle signal,Store store) {
            var app=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
            bool demo=store==null;
            Options state;
            try{state=demo?new Options():store.Load();}
            catch {
                if(MessageBox.Show("本机记录损坏，自动操作和手机通知已停止。要保留损坏文件并恢复默认设置吗？",Brand.Name,
                   MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return 1;
                File.Move(store.FileName,store.FileName+".invalid-"+Guid.NewGuid().ToString("N"));
                state=new Options {LastAttempt=Clock.Now};
                state.Log("已恢复默认设置，防重复保护暂时开启。");store.Save(state);
            }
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
