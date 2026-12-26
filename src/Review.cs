using System;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using D=System.Collections.Generic.Dictionary<string,object>;

namespace AutoPilot {
    internal sealed class Candidate {
        internal string Id,Title,Status;
        internal long Updated;
        internal string Turn="",Code="",Folder="";
        internal long Finished;
        internal bool QuotaStop {get{return Status=="failed" && Code=="usageLimitExceeded" && !string.IsNullOrEmpty(Turn);}}
        internal string Ticket(string owner){return Json.Fingerprint(owner+"\n"+Id+"\n"+Turn);}
        internal string ShortId {get{return Id.Substring(0,Math.Min(Id.Length,8));}}
        internal string Description {get{return QuotaStop?"额度耗尽":Status=="interrupted"?"中断":Status=="completed"?"已完成":
            Status=="inProgress"?"进行中":Status=="older"?"未检查":Status=="failed"?"失败":Status=="empty"?"尚无记录":"未确认";}}
        internal string Ref {get{return Json.Fingerprint(Id).Substring(0,10);}}
    }
    internal sealed class Review {
        internal int Seen,Unknown;
        internal readonly List<Candidate> Tasks=new List<Candidate>();
        internal readonly List<Candidate> Dialogs=new List<Candidate>();
        internal int Interrupted {get{return Tasks.Count(t=>t.Status=="interrupted");}}
        internal int Failed {get{return Tasks.Count-Interrupted;}}
        internal int Exhausted {get{return Tasks.Count(t=>t.QuotaStop);}}
        internal string Summary {
            get {return string.Format("最近 {0} 个会话，{1} 个中断，{2} 个失败{3}",Seen,Interrupted,Failed,
                Unknown==0?"":"，"+Unknown+" 个未确认");}
        }
        static string Clean(string title) {
            var b=new StringBuilder();
            foreach(char c in title) {
                if(char.IsControl(c)||char.GetUnicodeCategory(c)==System.Globalization.UnicodeCategory.Format)continue;
                b.Append(c); if(b.Length>=100 && !char.IsHighSurrogate(c))break;
            }
            return b.ToString().Trim();
        }
        // Neither the preview nor a turn's messages are needed. Only consider the newest turn.
        internal static IEnumerable<D> Rows(Func<string,object,int,D> call,Func<string,bool> chosen=null,int target=0,bool only=false,bool expand=false) {
            string cursor=null;
            int hit=0;
            var seen=new HashSet<string>();
            var clock=Stopwatch.StartNew();
            for(int page=0;page<10;page++){
                var list=call("thread/list",new {limit=20,sortKey="updated_at",sortDirection="desc",cursor=cursor,
                    archived=false,useStateDbOnly=true,modelProviders=new[]{"openai"}},20);
                var data=Json.At(list,"data") as IList;
                if(data==null)throw new Notice("当前 CLI 无法列出本地会话，请更新后再试。");
                foreach(var row in data.OfType<D>().Take(20)){
                    string id=Json.Str(row,"id");
                    if(object.Equals(Json.At(row,"ephemeral"),true)||Json.Str(row,"parentThreadId")!=""||
                        (id!=""&&!seen.Add(id)))continue;
                    bool selected=chosen!=null&&chosen(id);
                    if(selected)hit++;
                    if(selected||(!only&&(page==0||expand)))yield return row;
                }
                cursor=Json.Str(list,"nextCursor");
                if(cursor==""||(!expand&&hit>=target)||clock.ElapsedMilliseconds>22000)yield break;
            }
        }
        internal static Review Get(Func<string,object,int,D> call,Func<string,bool> chosen=null,int target=0,bool only=false,bool expand=false) {
            var result=new Review();
            var clock=Stopwatch.StartNew();
            foreach(var row in Rows(call,chosen,target,only,expand)) {
                string id=Json.Str(row,"id");
                result.Seen++;
                if(string.IsNullOrEmpty(id)||id.Length>128||clock.ElapsedMilliseconds>30000){result.Unknown++;continue;}
                var entry=new Candidate{Id=id,Title=Clean(Json.Str(row,"name")),Status="unknown",
                    Updated=Json.Num(row,"updatedAt",0),Folder=Json.Str(row,"cwd")};
                result.Dialogs.Add(entry);
                if(Json.Str(Json.Child(row,"status"),"type")=="active"){entry.Status="inProgress";continue;}
                // More results are for local selection only. Do not open another 180 turn histories.
                if(expand&&result.Seen>20&&(chosen==null||!chosen(id))){entry.Status="older";continue;}
                try {
                    D page=call("thread/turns/list",new {threadId=id,limit=1,sortDirection="desc",itemsView="notLoaded"},5);
                    var recent=Json.At(page,"data") as IList;
                    if(recent==null) {result.Unknown++;continue;}
                    if(recent.Count==0){entry.Status="empty";continue;}
                    var last=recent[0] as D;
                    entry.Status=Json.Str(last,"status");
                    entry.Turn=Json.Str(last,"id");
                    entry.Code=Json.Str(Json.Child(last,"error"),"codexErrorInfo");
                    entry.Finished=Json.Num(last,"completedAt",0);
                    if(entry.Status=="completed"||entry.Status=="inProgress")continue;
                    if(entry.Status!="interrupted"&&entry.Status!="failed"){result.Unknown++;continue;}
                    result.Tasks.Add(entry);
                }catch(Notice e) {
                    // One unreadable thread must never be reported as successfully completed.
                    result.Unknown++;
                    if(e.Message.Contains("超时")||e.Message.Contains("不兼容")||e.Message.Contains("退出"))throw;
                }
            }
            if(!expand&&result.Seen>0&&result.Unknown==result.Seen)throw new Notice("无法确认最近轮次，请检查 Codex CLI 版本或登录状态。");
            return result;
        }
        internal static Review Sample(long now) {
            var r=new Review{Seen=6};
            r.Tasks.Add(new Candidate{Id="demo-001",Title="演示 · 整理测试报告",Status="interrupted",Updated=now-3100});
            r.Tasks.Add(new Candidate{Id="demo-002",Title="演示 · 检查导出功能",Status="failed",Updated=now-40,
                Finished=now-40,Turn="quota-demo",Code="usageLimitExceeded"});
            r.Dialogs.AddRange(r.Tasks);
            r.Dialogs.Add(new Candidate{Id="demo-003",Title="演示 · 首页加载性能",Status="inProgress",Updated=now-61});
            r.Dialogs.Add(new Candidate{Id="demo-004",Title="演示 · 汇总接口文档",Status="completed",Updated=now-500});
            return r;
        }
    }
    internal sealed partial class CodexSession {
        internal Review Selected(Options state,string owner,bool only,bool expand=false) {
            if(!state.HasPicks(owner))return only?new Review():Review.Get(Call,null,0,false,expand);
            var refs=new HashSet<string>(state.Picks.Select(p=>p.Key));
            return Review.Get(Call,id=>refs.Contains(Pick.KeyFor(owner,id)),refs.Count,only,expand);
        }
    }
}
