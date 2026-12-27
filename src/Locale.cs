using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using Catalog=System.Collections.Generic.Dictionary<string,string>;

namespace AutoPilot {
    // Only compiled resource names are accepted. No file or network lookup at runtime.
    internal static class L {
        internal const string DefaultLanguage="en";
        static readonly Assembly Self=Assembly.GetExecutingAssembly();
        internal static readonly KeyValuePair<string,string>[] Languages=LoadLanguages();
        static KeyValuePair<string,string>[] LoadLanguages(){
            using(var stream=Self.GetManifestResourceStream("languages"))
            using(var reader=new StreamReader(stream,Encoding.UTF8)){
                var rows=Json.Serializer().Deserialize<string[][]>(reader.ReadToEnd());
                return rows.Select(a=>new KeyValuePair<string,string>(a[0],a[1])).ToArray();
            }
        }
        static readonly Catalog English=Read("en");
        static volatile Catalog current=English;
        internal static string Code {get;private set;}
        internal static string Preference {get;private set;}
        internal static bool IsChinese {get{return Code=="zh-CN"||Code=="zh-TW";}}
        internal static string Name {get{return Code=="zh-CN"?"让五小时再次伟大":Code=="zh-TW"?"讓五小時再次偉大":Brand.Name;}}
        internal static string ShortName {get{return IsChinese?Name:"Five Hours";}}
        internal static IEnumerable<string> Keys {get{return English.Keys;}}
        static L(){Use(DefaultLanguage);}
        internal static Catalog Read(string code) {
            using(var raw=Self.GetManifestResourceStream("loc."+code)){
                if(raw==null)throw new InvalidDataException("Missing embedded language "+code);
                using(var gzip=new GZipStream(raw,CompressionMode.Decompress))
                using(var reader=new StreamReader(gzip,Encoding.UTF8))
                    return Json.Serializer().Deserialize<Catalog>(reader.ReadToEnd());
            }
        }
        internal static string Normalize(string code) {
            return Languages.Where(p=>string.Equals(p.Key,code,StringComparison.OrdinalIgnoreCase))
                .Select(p=>p.Key).FirstOrDefault()??"";
        }
        internal static string Resolve(string pref,string system) {
            string id=Normalize(pref);
            if(id!="")return id;
            string raw=(system??"").Replace('_','-').ToLowerInvariant();
            string lang=raw.Split('-')[0];
            if(lang=="zh") {
                var parts=raw.Split('-');
                bool trad=parts.Contains("hant")||parts.Contains("cht")||
                    (!parts.Contains("hans")&&parts.Any(p=>p=="tw"||p=="hk"||p=="mo"));
                id=Normalize(trad?"zh-TW":"zh-CN");
            } else if(lang=="es") {
                // Spanish as used in Spain or Equatorial Guinea. The other regional
                // presets supplied by Windows, including es-US, use Latin American Spanish.
                var region=raw.Split('-').Skip(1).TakeWhile(p=>p.Length>1)
                    .FirstOrDefault(p=>p.Length==2||p=="419");
                id=Normalize(region==null||region=="es"||region=="gq"?"es-ES":"es-419");
            } else if(lang=="pt")id=Normalize("pt-BR");
            else if(lang=="tl")id=Normalize("fil");
            else if(lang=="in")id=Normalize("id");
            else id=Normalize(lang);
            return id==""?"en":id;
        }
        internal static void Use(string choice) {
            string pref=Normalize(choice);
            string code=Resolve(pref,CultureInfo.CurrentUICulture.Name);
            if(Code!=code){
                var next=English;
                if(code!="en"){
                    try{next=Read(code);}
                    catch(InvalidDataException){code="en";}
                    catch(ArgumentException){code="en";}
                }
                current=next;Code=code;
            }
            Preference=pref;
        }
        internal static string T(string key){
            string value;
            if(current.TryGetValue(key,out value)&&!string.IsNullOrWhiteSpace(value))return value;
            return English.TryGetValue(key,out value)?value:key;
        }
        internal static string F(string key,params object[] args){
            try{return string.Format(CultureInfo.InvariantCulture,T(key),args);}
            catch(FormatException){return string.Format(CultureInfo.InvariantCulture,English[key],args);}
        }
        // A count shown on its own needs a unit. Dashboard cells already have a label.
        internal static string WindowSummary(int count) {
            if(Code=="en")return count==1?"1 window":count.ToString(CultureInfo.InvariantCulture)+" windows";
            return F("windowsCount",count);
        }
        // Saved event categories are compatibility identifiers, not translated model input.
        internal static string Kind(string kind){
            return kind=="续跑"?T("resumes"):kind=="打卡"?T("ping"):kind=="测速"?T("tests"):kind;
        }
    }
}
