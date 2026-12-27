using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
internal static class InstallerCheck {
    static int Main(string[] args) {
        Console.OutputEncoding=new UTF8Encoding(false);
        string path=Path.Combine(Directory.GetCurrentDirectory(),"build","插件 安装验证-"+Guid.NewGuid().ToString("N"));
        string home=Path.Combine(path,"home");Directory.CreateDirectory(home);
        Environment.SetEnvironmentVariable("CODEX_HOME",home);
        Environment.SetEnvironmentVariable("CODEX_SQLITE_HOME",home);
        foreach(string s in new[]{"OPENAI_API_KEY","CODEX_API_KEY","OPENAI_BASE_URL"})Environment.SetEnvironmentVariable(s,null);
        string installer=Path.GetFullPath(args.Length>0?args[0]:@"release\1.4.1\让五小时再次伟大-一键安装.exe");
        var asm=Assembly.LoadFrom(installer);
        var method=asm.GetType("AutoPilot.Installer").GetMethod("Install",BindingFlags.Static|BindingFlags.NonPublic);
        try {
            if(args.Length==2){
                string legacy=Path.GetFullPath(args[1]);
                string releases=Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(),"release"))+Path.DirectorySeparatorChar;
                if(!legacy.StartsWith(releases,StringComparison.OrdinalIgnoreCase) ||
                    Path.GetFileName(legacy)!="让五小时再次伟大-一键安装.exe")return 5;
                var previous=Assembly.Load(File.ReadAllBytes(legacy));
                var legacyInstall=previous.GetType("AutoPilot.Installer").GetMethod("Install",BindingFlags.Static|BindingFlags.NonPublic);
                var priorPath=(string)legacyInstall.Invoke(null,new object[]{path});
                if(!File.Exists(priorPath))return 6;
                Console.WriteLine("Installed previous version "+previous.GetName().Version);
            }
            for(int i=1;i<=2;i++){
                var app=(string)method.Invoke(null,new object[]{path});
                if(!File.Exists(app)||!File.Exists(Path.Combine(Path.GetDirectoryName(app),"CodexBridge.exe")))return 3;
                if(!File.ReadAllBytes(app).SequenceEqual(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(installer),"让五小时再次伟大.exe"))))return 4;
                Console.WriteLine("Installed "+i);
            }
            var checkedPath=Path.Combine(Directory.GetCurrentDirectory(),"build","installed-home.txt");
            File.WriteAllText(checkedPath,home,new UTF8Encoding(false));
            return 0;
        }catch(Exception e){Console.WriteLine(e.ToString());return 1;}
    }
}
