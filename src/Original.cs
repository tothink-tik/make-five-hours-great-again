using System;
using System.Collections;
using System.IO;
using System.Linq;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace AutoPilot {
    internal sealed partial class CodexSession {
        string preparedTicket="";
        static bool SameDirectory(string a,string b) {
            if(string.IsNullOrEmpty(a)||string.IsNullOrEmpty(b)||!Path.IsPathRooted(a)||!Path.IsPathRooted(b))return false;
            return string.Equals(Path.GetFullPath(a).TrimEnd('\\'),Path.GetFullPath(b).TrimEnd('\\'),StringComparison.OrdinalIgnoreCase);
        }
        static bool MatchThread(Map th,Candidate c,bool resumed) {
            string status=Json.Str(Json.Child(th,"status"),"type");
            return Json.Str(th,"id")==c.Id&&Json.Str(th,"modelProvider")=="openai"&&
                object.Equals(Json.At(th,"ephemeral"),false)&&
                (status=="idle"||(!resumed&&status=="notLoaded"))&&
                Json.Str(th,"parentThreadId")==""&&SameDirectory(c.Folder,Json.Str(th,"cwd"));
        }
        bool StillFailed(Candidate c) {
            var page=Call("thread/turns/list",new {threadId=c.Id,limit=1,sortDirection="desc",itemsView="notLoaded"},15);
            var rows=Json.At(page,"data") as IList;
            if(rows==null||rows.Count==0)return false;
            var t=rows[0] as Map;
            return Json.Str(t,"id")==c.Turn && Json.Str(t,"status")=="failed" &&
                Json.Num(t,"completedAt",0)==c.Finished &&
                Json.Str(Json.Child(t,"error"),"codexErrorInfo")=="usageLimitExceeded";
        }
        public bool Reopen(Candidate c) {
            preparedTicket="";
            if(!recovery||c==null||!c.QuotaStop||c.Finished<=0||string.IsNullOrEmpty(c.Id)||
                string.IsNullOrEmpty(c.Folder)||c.Folder.StartsWith(@"\\")||!Directory.Exists(c.Folder))return false;
            var th=Json.Child(Call("thread/read",new {threadId=c.Id,includeTurns=false},20),"thread");
            if(!MatchThread(th,c,false)||!StillFailed(c))return false;
            // Use the recorded folder, model and permissions of the original CLI thread.
            // Never send the check-in instructions or create a new thread here.
            var res=Call("thread/resume",new {threadId=c.Id,excludeTurns=true,cwd=c.Folder},75);
            var box=Json.Child(res,"sandbox");
            string policy=Json.Str(box,"type");
            if(!MatchThread(Json.Child(res,"thread"),c,true) || !SameDirectory(c.Folder,Json.Str(res,"cwd")) ||
                (policy!="readOnly"&&policy!="workspaceWrite") || Json.Str(res,"modelProvider")!="openai" ||
                Json.At(res,"approvalPolicy")==null)return false;
            preparedTicket=c.Ticket("prepared");
            return true;
        }
        public bool Continue(Candidate c,string prompt) {
            if(!Options.ValidPrompt(prompt)||!recovery||c==null||preparedTicket!=c.Ticket("prepared")||!c.QuotaStop)throw new InvalidOperationException();
            preparedTicket="";
            var listed=Review.Rows(Call,id=>id==c.Id,1,true);
            if(!listed.Any(th=>MatchThread(th,c,false))||!StillFailed(c))
                return false;
            stop.ThrowIfCancellationRequested();
            Result=null;meter=new TurnMeter(c.Id);
            var r=Call("turn/start",new {threadId=c.Id,input=new[]{new {type="text",text=prompt,text_elements=new object[0]}}},50);
            AwaitTurn(r,c.Id,true);
            return true;
        }
    }
}
