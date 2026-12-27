using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace AutoPilot {
    internal sealed class SpeedModelInfo {
        internal readonly string Id;
        internal readonly string[] Efforts;
        internal SpeedModelInfo(string id,params string[] efforts){
            Id=id;Efforts=efforts==null?null:efforts.Where(SpeedModels.ValidEffort).Distinct().ToArray();
        }
        internal bool Supports(string choice){
            return choice==""||Efforts==null||Efforts.Contains(choice);
        }
    }
    internal static class SpeedModels {
        // Empty means inherit the current CLI setting. "none", when advertised, is a separate choice.
        internal static readonly string[] CommonEfforts={"low","medium","high","xhigh","max","ultra"};
        internal static bool ValidEffort(string id){
            return id!=null&&Regex.IsMatch(id,@"\A[a-z][a-z0-9_-]{0,23}\z")&&!id.StartsWith("sk-",StringComparison.Ordinal)&&id!="auto";
        }
        internal static string EffortName(string id){
            switch(id){
                case "":return L.T("inherit");
                case "none":return L.T("effortNone");
                case "minimal":return L.T("effortMinimal");
                case "low":return L.T("effortLow");
                case "medium":return L.T("effortMedium");
                case "high":return L.T("effortHigh");
                case "xhigh":return "XHigh";
                case "max":return L.T("effortMax");
                case "ultra":return "Ultra";
                default:return id;
            }
        }
        internal static string ModelLabel(string model,string effort){
            return model+(model==""||string.IsNullOrEmpty(effort)?"":" · "+EffortName(effort)+(effort=="ultra"?" (CLI)":""));
        }
        internal const string Default="gpt-6.2-sol";
        static readonly Regex Identifier=new Regex(@"\A[a-z0-9][a-z0-9_.-]{0,79}\z",RegexOptions.CultureInvariant);
        internal static string Normalize(string input){
            var s=(input??"").Trim().ToLowerInvariant();
            if(s.Length>80)return "";
            if(Regex.IsMatch(s,@"\A(?:gpt[ -]?)?6\.2[ -]?sol\z",RegexOptions.CultureInvariant))return Default;
            if(s.StartsWith("sk-",StringComparison.Ordinal)||s.Contains("..")||!Identifier.IsMatch(s))return "";
            return s;
        }
        internal static List<SpeedModelInfo> Read(Func<string,object,int,Map> call){
            var result=new List<SpeedModelInfo>();
            string cursor=null;
            var seen=new HashSet<string>(StringComparer.Ordinal);
            for(int page=0;page<6;page++){
                var reply=call("model/list",new{limit=100,includeHidden=false,cursor=cursor},25);
                var rows=Json.At(reply,"data") as IList;
                if(rows==null)throw new Notice(L.T("modelListError"));
                foreach(var item in rows.OfType<Map>().Take(100)){
                    if(object.Equals(Json.At(item,"hidden"),true))continue;
                    string id=Json.Str(item,"model");
                    if(id=="")id=Json.Str(item,"id");
                    if(id==""||Normalize(id)!=id||result.Any(m=>m.Id==id))continue;
                    var data=Json.At(item,"supportedReasoningEfforts") as IList;
                    var levels=data==null?null:data.Cast<object>().Select(x=>x as string??Json.Str(x as Map,"reasoningEffort")).ToArray();
                    result.Add(new SpeedModelInfo(id,levels));
                }
                cursor=Json.Str(reply,"nextCursor");
                if(cursor==""||!seen.Add(cursor))break;
            }
            if(result.Count==0)throw new Notice(L.T("noModels"));
            return result;
        }
    }
    internal static partial class CliPath {
        // The desktop runtime and standalone CLI may expose different model lists.
        // Only benchmark operations use this preference. A manually set CLI always wins.
        internal static string ForSpeed(string manual) {
            if(!string.IsNullOrWhiteSpace(manual))return Find(manual);
            string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"OpenAI\Codex\bin");
            var desktop=DesktopRuntime(root,Environment.GetEnvironmentVariable("CODEX_APP_RUNTIME_CLI_PATH"));
            return desktop??Find("");
        }
        internal static string DesktopRuntime(string root,string active){
            if(!Directory.Exists(root))return null;
            try{
                var files=Directory.GetDirectories(root)
                    .Where(p=>Regex.IsMatch(Path.GetFileName(p),@"\A[0-9a-fA-F]{8,64}\z"))
                    .Select(p=>Path.Combine(p,"codex.exe")).Where(File.Exists).ToList();
                return files.FirstOrDefault(f=>string.Equals(f,active,StringComparison.OrdinalIgnoreCase)) ??
                    files.OrderByDescending(f=>File.GetLastWriteTimeUtc(f)).FirstOrDefault();
            }catch(UnauthorizedAccessException){return null;}
            catch(IOException){return null;}
        }
    }
    internal sealed partial class Controller {
        internal Func<CancellationToken,ISession> ConnectSpeed=null;
        ISession SpeedSession(CancellationToken ct){return (ConnectSpeed??Connect)(ct);}
        internal async Task<List<SpeedModelInfo>> ReadSpeedModels(){
            if(Busy||Faulted||State.Running)throw new Notice(L.T("busyAuto"));
            Busy=true;cancel=new CancellationTokenSource();
            var token=cancel.Token;
            Changed();
            try{
                using(var session=await Task.Run(()=>SpeedSession(token))){
                    var api=session as IBenchmark;
                    if(api==null)throw new Notice(L.T("listUnsupported"));
                    var result=await Task.Run(()=>api.ListSpeedModels());
                    token.ThrowIfCancellationRequested();return result;
                }
            }catch(Notice){throw;}
            catch{throw new Notice(L.T("noCliList"));}
            finally{Busy=false;cancel.Dispose();cancel=null;Changed();}
        }
    }
}
