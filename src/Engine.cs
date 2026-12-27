using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string,object>;

namespace AutoPilot {
    // Text that is safe to show. Raw RPC errors and process output never enter history.
    internal sealed class Notice : Exception {
        internal readonly bool StopsScan;
        internal Notice(string text,bool stopsScan=false) : base(text) {StopsScan=stopsScan;}
    }
    internal static class Json {
        internal static JavaScriptSerializer Serializer() {
            return new JavaScriptSerializer {MaxJsonLength = 8 * 1024 * 1024, RecursionLimit = 100};
        }
        internal static object At(Map map,string key) {
            object v; return map != null && map.TryGetValue(key,out v) ? v : null;
        }
        internal static Map Child(Map map,string key) {return At(map,key) as Map;}
        internal static string Str(Map map,string key) {return At(map,key) as string ?? "";}
        internal static long Num(Map map,string key,long fallback) {
            object v=At(map,key);
            return v is int ? (int)v : v is long ? (long)v : fallback;
        }
        internal static string Fingerprint(string s) {
            using (var h=SHA256.Create()) {
                return Convert.ToBase64String(h.ComputeHash(Encoding.UTF8.GetBytes("AutoPilot/v1\n"+s)));
            }
        }
    }
    internal static class Clock {
        internal static long Now {get{return DateTimeOffset.UtcNow.ToUnixTimeSeconds();}}
        internal static string Local(long t,string format) {
            if(t<=0 || t>253402300799L) return "—";
            return DateTimeOffset.FromUnixTimeSeconds(t).LocalDateTime.ToString(format);
        }
        internal static string Remaining(long seconds) {
            long t=Math.Max(0,seconds);
            return string.Format("{0:00}:{1:00}:{2:00}",t/3600,(t/60)%60,t%60);
        }
    }
    internal sealed class WindowInfo {
        internal int Used;
        internal long End;
        internal int Left {get{return 100-Used;}}
        internal static WindowInfo Parse(Map w) {
            if(w==null) return null;
            var used=Json.Num(w,"usedPercent",-1);
            var end=Json.Num(w,"resetsAt",Json.At(w,"resetsAt")==null?0:-1);
            if(used<0||used>100||end<0||end>253402300799L) throw new Notice(L.T("badQuota"));
            return new WindowInfo {Used=(int)used,End=end};
        }
    }
    internal sealed class Quota {
        internal WindowInfo Five,Week;
        internal string User="",Plan="";
        internal bool? Allowed;
        internal bool Blocked;
        internal long At;
        internal string Label {
            get {
                switch(Plan) {
                    case "plus":return "Plus";
                    case "pro":case "prolite":return "Pro";
                    case "free":return "Free";
                    case "go":return "Go";
                    case "business":case "team":return "Business";
                    case "enterprise":return "Enterprise";
                    default:return "ChatGPT";
                }
            }
        }
        internal static Quota Parse(Map acc,Map data,long now) {
            if(Json.Str(acc,"type")!="chatgpt") throw new Notice(L.T("needLogin"));
            var multi=Json.Child(data,"rateLimitsByLimitId");
            var b=Json.Child(multi,"codex");
            if(b==null) {
                b=Json.Child(data,"rateLimits");
                if(multi!=null && multi.Count>0 && Json.Str(b,"limitId")!="codex") b=null;
            }
            string id=Json.Str(b,"limitId");
            if(b==null || (id!="" && id!="codex")) throw new Notice(L.T("quotaMissing"));
            var q=new Quota {At=now,Plan=Json.Str(acc,"planType")};
            var plan=Json.Str(b,"planType");
            if(plan!="" && q.Plan!="" && plan!=q.Plan && !(q.Label=="Pro" && (plan=="pro"||plan=="prolite")))
                throw new Notice(L.T("planPending"));
            if(q.Plan=="") q.Plan=plan;
            var uid=Json.Str(data,"accountId");
            var mail=Json.Str(acc,"email").Trim().ToLowerInvariant();
            if(mail!="" || uid!="") q.User=Json.Fingerprint(uid+"\n"+mail);
            q.Allowed=Json.At(data,"ordinaryUsageAllowed") as bool?;
            q.Blocked=Json.At(b,"rateLimitReachedType")!=null ||
                object.Equals(Json.At(b,"spendControlReached"),true) ||
                Json.Num(Json.Child(b,"individualLimit"),"remainingPercent",100)<=0;
            foreach(var k in new[]{"primary","secondary"}) {
                Map w=Json.Child(b,k);
                switch(Json.Num(w,"windowDurationMins",0)) {
                    case 300:
                        if(q.Five!=null) throw new Notice(L.T("manyFive"));
                        q.Five=WindowInfo.Parse(w);break;
                    case 10080:
                        if(q.Week!=null) throw new Notice(L.T("manyWeek"));
                        q.Week=WindowInfo.Parse(w);break;
                }
            }
            return q;
        }
    }
    public sealed partial class Options {
        public int Version=2;
        public bool Enabled=false;
        public bool Hourly=false;
        public bool ScanRecent=false;
        public long NextHourly=0;
        public bool Recover=false;
        public long LimitedEnd=0;
        public List<string> Handled=new List<string>();
        internal bool Running {get{return Enabled||Hourly||Recover;}}
        public string User="";
        public string Cli="";
        public string Message=L.T("pingPrompt");
        public long Anchor=0;
        public long LastAttempt=0;
        public long LastBoundary=0;
        public bool Notifications=true;
        public string LastOutcome="";
        public List<string> History=new List<string>();
        public void Stop() {Enabled=false;Hourly=false;Recover=false;LimitedEnd=0;NextHourly=0;Anchor=0;}
        public void Log(string s) {
            History.Insert(0,DateTime.Now.ToString("MM-dd HH:mm:ss")+"   "+s);
            if(History.Count>60) History.RemoveRange(60,History.Count-60);
        }
        public static bool ValidMessage(string s) {
            return !string.IsNullOrWhiteSpace(s) && s.Length<=80 && s.IndexOfAny(new[]{'\r','\n','\0'})==-1;
        }
    }
    internal sealed class Store {
        internal readonly string Folder,FileName;
        internal Store(string path) {Folder=path;FileName=Path.Combine(Folder,"state.json");}
        internal Options Load() {
            if(!File.Exists(FileName)) return new Options();
            if(new FileInfo(FileName).Length>262144) throw new InvalidDataException();
            var s=Json.Serializer().Deserialize<Options>(File.ReadAllText(FileName,Encoding.UTF8));
            if(s==null||s.History==null||s.History.Count>60||s.Cli==null||s.User==null||
                !Options.ValidMessage(s.Message)||s.LastAttempt<0||s.LastBoundary<0||s.Anchor<0||
                s.Handled==null||s.Handled.Count>256||s.LimitedEnd<0||
                (s.Recover && (s.Enabled||s.Hourly||s.User.Length!=44)) ||
                (s.Hourly && (s.Enabled || s.NextHourly<0 || s.User.Length!=44)) ||
                (s.Enabled && (s.User.Length!=44 || (s.Anchor==0 && s.LastAttempt==0)))) throw new InvalidDataException();
            s.LoadProfile();
            return s;
        }
        // Persist the reservation BEFORE issuing turn/start. No subsequent retry on uncertain delivery.
        internal void Save(Options s) {
            Directory.CreateDirectory(Folder);
            string tmp=FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
            try {
                var bytes=Encoding.UTF8.GetBytes(Json.Serializer().Serialize(s));
                using(var stream=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                    stream.Write(bytes,0,bytes.Length);stream.Flush(true);
                }
                if(File.Exists(FileName)) File.Replace(tmp,FileName,null);
                else File.Move(tmp,FileName);
            } finally {if(File.Exists(tmp)) File.Delete(tmp);}
        }
    }
    internal enum ActionKind { Observe, Wait, Hold, Disconnect, Skip, Send }
    internal sealed class Decision {
        internal ActionKind Kind;
        internal string Title,Detail;
        internal long NextCheck,Anchor;
        internal Decision(ActionKind kind,string title,string detail,long next,long anchor) {
            Kind=kind;Title=title;Detail=detail;NextCheck=next;Anchor=anchor;
        }
    }
    internal static class Engine {
        internal const int Grace=5;
        internal const int Period=18000;
        internal static bool ValidEnd(WindowInfo w,long now,int duration) {
            return w!=null && w.End>now && w.End<=now+duration+180;
        }
        internal static string Unsupported(Quota q) {
            if(q==null) return L.T("waitQuota");
            if(q.Five==null) return q.Label=="Pro"?L.T("proUnlimited"):L.T("missingFive");
            if(q.Plan!="plus") return L.T("onlyPlus");
            if(q.User=="") return L.T("unknownUser");
            if(q.Week==null) return L.T("missingWeekly");
            if(!q.Allowed.HasValue) return L.T("noPermission");
            return "";
        }
        internal static bool CanArm(Quota q,long now) {
            return Unsupported(q)=="" && ValidEnd(q.Five,now,Period) && now>=q.At && now-q.At<=90;
        }
        internal static void Arm(Options s,Quota q,long now) {
            if(!CanArm(q,now)) throw new Notice(L.T("checkPlus"));
            s.User=q.User;s.Enabled=true;s.Hourly=false;s.Anchor=q.Five.End;
        }
        internal static Decision Decide(Options s,Quota q,long now) {
            var anchor=s.Anchor;
            if(s.Running && q.User!="" && s.User!=q.User)
                return new Decision(ActionKind.Disconnect,L.T("userChanged"),L.T("pausedAccount"),now+600,0);
            if(s.Hourly) {
                if(s.Enabled || q.User=="" || q.User!=s.User || now<q.At || now-q.At>90)
                    return new Decision(ActionKind.Hold,L.T("waitAccount"),L.T("skipAlert"),now+120,0);
                return new Decision(ActionKind.Observe,L.T("hourlyEnabled"),L.T("alertsOnly"),
                    s.NextHourly>now?Math.Min(now+3600,s.NextHourly):now+3600,0);
            }
            if(s.Enabled && q.Plan!="" && q.Plan!="plus" && q.Plan!="unknown")
                return new Decision(ActionKind.Disconnect,L.T("planChanged"),L.T("pausedPlan"),now+600,0);
            string problem=Unsupported(q);
            if(problem!="") return new Decision(ActionKind.Hold,problem,
                q.Label=="Pro"&&q.Five==null?L.T("proInfo"):
                !q.Allowed.HasValue?L.T("updateFirst"):L.T("insufficient"),
                now+(s.Enabled?180:900),anchor);
            if(q.At>now || now-q.At>90) return new Decision(ActionKind.Hold,L.T("needFresh"),L.T("stale"),now+10,anchor);
            var f=q.Five;
            bool future=ValidEnd(f,now,Period);
            if(!s.Enabled) {
                return new Decision(ActionKind.Observe,future?L.T("pingReady"):L.T("waitTimer"),
                    future?L.T("pingOnce"):L.T("startTimer"),
                    future?Math.Min(now+900,f.End+Grace):now+300,0);
            }
            // An idle, unused window may be reported as now+5h on each read.
            // Keep the first target, except when the server shows active usage or an earlier end.
            if(anchor==0 && future) anchor=f.End;
            if(anchor>now && future && (f.End<anchor || f.Used>0)) anchor=f.End;
            long poll=anchor>now ? Math.Min(now+600,anchor+Grace) : now+45;
            if(!ValidEnd(q.Week,now,604800))
                return new Decision(ActionKind.Hold,L.T("waitWeekly"),L.T("weeklyPending"),Math.Min(now+90,poll),anchor);
            if(q.Week.Used>=100)
                return new Decision(ActionKind.Hold,L.T("weeklyEmpty"),L.T("noPurchase"),Math.Min(q.Week.End+Grace,now+1800),anchor);
            if(q.Blocked || q.Allowed!=true || f.Used>=100)
                return new Decision(ActionKind.Hold,L.T("waitReset"),L.T("serverBlocked"),poll,anchor);
            if(!future && !(f.End==0 && f.Used==0 && anchor>0 && anchor<=now-Grace))
                return new Decision(ActionKind.Hold,L.T("waitResetTime"),L.T("serverOnly"),Math.Min(now+60,poll),anchor);
            if(anchor<=0) return new Decision(ActionKind.Hold,L.T("nextWindow"),L.T("nextUnknown"),now+90,0);
            if(now<anchor+Grace)
                return new Decision(ActionKind.Wait,L.T("pingEnabled"),L.T("pingAfterReset"),Math.Min(now+600,anchor+Grace),anchor);
            if(f.Used>0)
                return new Decision(ActionKind.Skip,L.T("alreadyActive"),L.T("skipActive"),Math.Min(now+600,f.End+Grace),f.End);
            // No backlog after sleep. Guard against clock skew, duplicate observations and restarts.
            if(anchor<=s.LastBoundary)
                return new Decision(ActionKind.Skip,L.T("handled"),L.T("avoidRepeat"),now+300,future?f.End:0);
            if(s.LastAttempt>0 && now-s.LastAttempt<Period-120)
                return new Decision(ActionKind.Hold,L.T("duplicateGuard"),L.T("recentSend"),Math.Min(now+600,s.LastAttempt+Period-120),anchor);
            if(!Options.ValidMessage(s.Message)) return new Decision(ActionKind.Hold,L.T("badPing"),L.T("oneLine"),now+300,anchor);
            return new Decision(ActionKind.Send,L.T("resetSeen"),L.T("preparing"),now+20,anchor);
        }
        internal static void Reserve(Options s,Decision d,Quota q,long now) {
            if(!s.Enabled||q.User!=s.User||d.Kind!=ActionKind.Send||Decide(s,q,now).Kind!=ActionKind.Send)
                throw new Notice(L.T("quotaChanged"));
            s.LastBoundary=d.Anchor;
            s.LastAttempt=now;
            s.Anchor=ValidEnd(q.Five,now,Period)?q.Five.End:0;
            s.LastOutcome=L.T("registered");
            s.Log(L.F("registeredAt",Clock.Local(d.Anchor,"MM-dd HH:mm:ss")));
            s.Log(L.F("beforeReset",q.Five.End==0?L.T("unknown"):Clock.Local(q.Five.End,"MM-dd HH:mm:ss")));
        }
    }
}
