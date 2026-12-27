using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.IO;

namespace AutoPilot {
    // The queue contains only opaque, account-bound thread references and priorities.
    public sealed class Pick {
        public string Key="";
        public int Rank=2;
        public long Added;
        public static string KeyFor(string owner,string id){return Json.Fingerprint("queue\n"+owner+"\n"+id);}
        internal static Pick For(string owner,string id,int rank,long now){
            return new Pick{Key=KeyFor(owner,id),Rank=rank,Added=now};
        }
    }
    public sealed class Daily {
        public string Owner="",Date="";
        public List<long> Ends=new List<long>();
        public bool HasWindow;
        public int Resumes,Checkins,Tests,Samples;
        public long Output,Milliseconds,LastOutput,LastMs,LastAt;
        public string LastKind="",LastModel="",LastEffort="";
        internal string LastModelLabel {get{return SpeedModels.ModelLabel(LastModel,LastEffort);}}
        internal double Rate {get{return Milliseconds>0?1000.0*Output/Milliseconds:0;}}
        internal string Speed {get{return LastMs>0?Format(LastOutput,LastMs):"—";}}
        internal static string Format(long output,long ms){
            return ms<=0||output<=0?"—":(1000.0*output/ms).ToString("0.0",CultureInfo.InvariantCulture)+" tok/s";
        }
        internal static string Stamp(long time){return DateTimeOffset.FromUnixTimeSeconds(time).LocalDateTime.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);}
        internal bool Sound(){
            DateTime date;
            return Owner!=null && Owner.Length==44 && DateTime.TryParseExact(Date,"yyyy-MM-dd",CultureInfo.InvariantCulture,DateTimeStyles.None,out date)
                && Ends!=null && Ends.Count<=16 && Ends.All(v=>v>0&&v<=253402300799L) && Resumes>=0 && Checkins>=0 && Tests>=0
                && Samples>=0 && Output>=0 && Milliseconds>=0 && LastMs>=0 && LastOutput>=0 && LastAt>=0
                && (LastKind==""||LastKind=="续跑"||LastKind=="打卡"||LastKind=="测速");
        }
    }
    public sealed partial class Options {
        public string PickOwner="";
        public List<Pick> Picks=new List<Pick>();
        public string ResumePrompt=L.T("continuePrompt");
        // Empty is a saved opt-in to the system language. New profiles use the initial English selection.
        public string Language=L.Preference;
        public string SpeedModel=SpeedModels.Default,SpeedEffort="";
        public List<Daily> Days=new List<Daily>();
        public bool PhoneEnabled;
        public string PhoneOwner="",PhoneSecret="";
        public long PhoneSince;
        public List<string> Notified=new List<string>();
        internal bool Monitoring {get{return Running||PhoneEnabled;}}
        internal static bool ValidPrompt(string s){
            return !string.IsNullOrWhiteSpace(s) && s.Length<=1500 &&
                s.All(c=>!char.IsControl(c)||c=='\r'||c=='\n'||c=='\t');
        }
        internal bool HasPicks(string owner){return !string.IsNullOrEmpty(owner)&&owner==PickOwner&&Picks.Count!=0;}
        internal Pick FindPick(string owner,string id) {
            if(!HasPicks(owner)||string.IsNullOrEmpty(id))return null;
            var key=Pick.KeyFor(owner,id);
            return Picks.FirstOrDefault(p=>p.Key==key);
        }
        static bool ValidPicks(string owner,List<Pick> picks){
            return owner!=null && (owner.Length==44||owner=="") && picks!=null && picks.Count<=20 &&
                (picks.Count==0||owner.Length==44) &&
                picks.All(p=>p!=null&&p.Key!=null&&p.Key.Length==44&&p.Rank>=1&&p.Rank<=3&&p.Added>0) &&
                picks.Select(p=>p.Key).Distinct().Count()==picks.Count;
        }
        internal void Select(string owner,List<Pick> picks,string prompt) {
            if(string.IsNullOrEmpty(owner)||!ValidPrompt(prompt)||!ValidPicks(owner,picks))
                throw new Notice(L.T("invalidChoice"));
            if(Recover&&(owner!=User||picks.Count==0)) Stop();
            if(owner!=PickOwner||picks.Count==0)PhoneEnabled=false;
            PickOwner=owner;Picks=picks;ResumePrompt=prompt.Trim();
        }
        internal bool LoadProfile(){
            // Older settings have no benchmark model. Only reset a malformed model, never discard the queue.
            Language=L.Normalize(Language);
            SpeedModel=SpeedModels.Normalize(SpeedModel);
            if(SpeedModel==""){SpeedModel=SpeedModels.Default;SpeedEffort="";}
            if(!SpeedModels.ValidEffort(SpeedEffort))SpeedEffort="";
            if(Days!=null)foreach(var row in Days)if(row!=null){
                row.LastModel=SpeedModels.Normalize(row.LastModel);
                if(row.LastModel==""||!SpeedModels.ValidEffort(row.LastEffort))row.LastEffort="";
            }
            bool upgraded=Version==1;
            if(upgraded){
                Version=2;
                if(Recover){Stop();Log(L.T("migrated"));}
            }
            if(Version!=2||!ValidPicks(PickOwner,Picks)||!ValidPrompt(ResumePrompt)||
               (Recover&&!HasPicks(User))||Days==null||Days.Count>128||Days.Any(d=>d==null||!d.Sound())||
               PhoneOwner==null||PhoneSecret==null||PhoneSecret.Length>4096||Notified==null||Notified.Count>256||
               Notified.Any(s=>s==null||s.Length!=44)||PhoneSince<0||
               (PhoneEnabled&&(!HasPicks(PhoneOwner)||PhoneSecret==""||PhoneSince<=0)))
                throw new InvalidDataException();
            return upgraded;
        }
        internal Daily Day(string owner,string date){
            return Days.FirstOrDefault(d=>d.Owner==owner&&d.Date==date);
        }
        internal Daily LastSample(string owner){
            return Days.Where(d=>d.Owner==owner&&d.LastMs>0).OrderByDescending(d=>d.LastAt).FirstOrDefault();
        }
        Daily AddDay(string owner,long now) {
            var today=Daily.Stamp(now);
            var existing=Day(owner,today);
            if(existing!=null)return existing;
            var since=DateTimeOffset.FromUnixTimeSeconds(now).LocalDateTime.Date.AddDays(-30).ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);
            Days.RemoveAll(d=>string.CompareOrdinal(d.Date,since)<0);
            if(Days.Count>=128)Days.RemoveAt(0);
            var day=new Daily{Owner=owner,Date=today};
            Days.Add(day);return day;
        }
        // Attribute a window to the local day on which non-zero usage was first observed.
        // An unused sliding reset estimate, or a bare countdown reaching zero, never counts.
        internal bool Observe(Quota q,long now){
            if(q==null||string.IsNullOrEmpty(q.User)||q.User.Length!=44||now<q.At||now-q.At>90)return false;
            bool changed=Day(q.User,Daily.Stamp(now))==null;
            var day=AddDay(q.User,now);
            if(q.Five==null||(!Engine.ValidEnd(q.Five,now,Engine.Period)&&(q.Five.Used!=0||q.Five.End!=0)))return changed;
            if(!day.HasWindow){day.HasWindow=true;changed=true;}
            if(q.Five.Used<=0)return changed;
            long end=q.Five.End;
            if(day.Ends.Count>=16||Days.Where(d=>d.Owner==q.User).Any(d=>d.Ends.Any(e=>Math.Abs(e-end)<=90||e>now)))return changed;
            day.Ends.Add(end);return true;
        }
        internal void Finish(string owner,string kind,TurnSpeed speed,long now) {
            if(string.IsNullOrEmpty(owner)||owner.Length!=44)return;
            var day=AddDay(owner,now);
            if(kind=="续跑")day.Resumes++;
            else if(kind=="打卡")day.Checkins++;
            else if(kind=="测速")day.Tests++;
            if(speed==null||!speed.Measured)return;
            day.Samples++;day.Output+=speed.Output;day.Milliseconds+=speed.Ms;
            day.LastOutput=speed.Output;day.LastMs=speed.Ms;day.LastAt=now;day.LastKind=kind;
            day.LastModel=kind=="测速"?SpeedModels.Normalize(speed.Model):"";
            day.LastEffort=day.LastModel!=""&&SpeedModels.ValidEffort(speed.Effort)?speed.Effort:"";
        }
    }
}
