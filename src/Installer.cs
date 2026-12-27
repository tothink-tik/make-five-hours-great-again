using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Reflection;
using System.Windows.Forms;
[assembly: AssemblyTitle(AutoPilot.Brand.Name + " · 一键安装")]

namespace AutoPilot {
    internal static class Installer {
        const string Plugin="codex-autopilot@autopilot-local";
        static void Extract(string resource,string target) {
            byte[] data;
            using(var source=Assembly.GetExecutingAssembly().GetManifestResourceStream(resource))
            using(var stream=new MemoryStream()) { source.CopyTo(stream);data=stream.ToArray(); }
            if(File.Exists(target)&&File.ReadAllBytes(target).SequenceEqual(data))return;
            string temp=target+"."+Guid.NewGuid().ToString("N")+".tmp";
            File.WriteAllBytes(temp,data);
            try {
                if(File.Exists(target)) File.Replace(temp,target,null);
                else File.Move(temp,target);
            }finally{if(File.Exists(temp))File.Delete(temp);}
        }
        static string Run(string exe,string args,string dir) {
            var info=new ProcessStartInfo(exe,args) {WorkingDirectory=dir,UseShellExecute=false,CreateNoWindow=true,
                RedirectStandardError=true,RedirectStandardOutput=true,StandardOutputEncoding=new UTF8Encoding(false)};
            using(var p=Process.Start(info)) {
                var error=p.StandardError.ReadToEndAsync();
                var output=p.StandardOutput.ReadToEndAsync();
                if(!p.WaitForExit(60000)){try{p.Kill();}catch{}throw new Notice(L.T("installTimeout"));}
                if(p.ExitCode!=0)throw new Notice(L.T("installError"));
                error.GetAwaiter().GetResult();
                return output.GetAwaiter().GetResult();
            }
        }
        internal static string Install(string root) {
            string cli=CliPath.Find("");
            string market=Path.Combine(root,"market");
            string spec=Path.Combine(market,@".agents\plugins");
            string plugin=Path.Combine(market,@"plugins\codex-autopilot");
            string server=Path.Combine(plugin,"server",Brand.Version);
            string manifest=Path.Combine(plugin,".codex-plugin");
            Directory.CreateDirectory(server);Directory.CreateDirectory(spec);Directory.CreateDirectory(manifest);
            string app=Path.Combine(server,Brand.Panel);
            string bridge=Path.Combine(server,"CodexBridge.exe");
            Extract("dashboard",app);Extract("bridge",bridge);
            Extract("plugin",Path.Combine(manifest,"plugin.json"));
            Extract("license",Path.Combine(plugin,"LICENSE"));
            Extract("notice",Path.Combine(plugin,"NOTICE.md"));
            Extract("marketplace",Path.Combine(spec,"marketplace.json"));
            var mcp=new {mcpServers=new {codex_autopilot=new {command=bridge,args=new[]{"--mcp","--plugin"}}}};
            File.WriteAllText(Path.Combine(plugin,".mcp.json"),Json.Serializer().Serialize(mcp),new UTF8Encoding(false));
            var j=Json.Serializer();
            var result=j.Deserialize<System.Collections.Generic.Dictionary<string,object>>(
                Run(cli,"plugin marketplace add \""+market+"\" --json",root));
            string added=Json.Str(result,"installedRoot");
            if(added.StartsWith(@"\\?\")) added=added.Substring(4);
            if(Json.Str(result,"marketplaceName")!="autopilot-local"||
                !string.Equals(added.TrimEnd('\\'),market.TrimEnd('\\'),StringComparison.OrdinalIgnoreCase))
                throw new Notice(L.T("marketMismatch"));
            var installed=j.Deserialize<System.Collections.Generic.Dictionary<string,object>>(
                Run(cli,"plugin add "+Plugin+" --json",root));
            if(Json.Str(installed,"pluginId")!=Plugin||Json.Str(installed,"version")!=Brand.Version)
                throw new Notice(L.T("versionUnknown"));
            return app;
        }
        [STAThread]
        static int Main() {
            L.Use("");
            try {
                string home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),Brand.DataFolder);
                string app=Install(home);
                Process.Start(new ProcessStartInfo(app){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(app)});
                return 0;
            }catch(Exception e) {
                MessageBox.Show(e is Notice?e.Message:L.T("installerFallback"),
                    L.Name+L.T("installTitle"),MessageBoxButtons.OK,MessageBoxIcon.Warning);
                return 1;
            }
        }
    }
}
