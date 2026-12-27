using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AutoPilot {
    internal interface IRecovery {
        bool Reopen(Candidate c);
        bool Continue(Candidate c,string prompt);
    }

    internal static class RestoreRules {
        internal static bool Armable(Quota q,long now) {
            return q!=null&&q.Plan=="plus"&&q.User!=""&&q.Five!=null&&q.Week!=null&&
                now>=q.At&&now-q.At<=90&&Engine.ValidEnd(q.Five,now,Engine.Period)&&
                Engine.ValidEnd(q.Week,now,604800)&&q.Allowed.HasValue;
        }
        internal static bool Exhausted(Quota q,long now) {
            return Armable(q,now)&&q.Five.Used==100&&q.Week.Left>0;
        }
        internal static bool Available(Options s,Quota q,long now) {
            return s.Recover&&!s.Enabled&&!s.Hourly&&s.LimitedEnd>0&&q!=null&&s.User==q.User&&q.User!=""&&
                now>=s.LimitedEnd+Engine.Grace&&now<s.LimitedEnd+Engine.Period&&now>=q.At&&now-q.At<=90&&
                q.Plan=="plus"&&q.Five!=null&&q.Five.Left>0&&Engine.ValidEnd(q.Week,now,604800)&&
                q.Week.Left>0&&q.Allowed==true&&!q.Blocked&&
                (Engine.ValidEnd(q.Five,now,Engine.Period)||(q.Five.End==0&&q.Five.Used==0));
        }
        internal static bool Eligible(Options s,Candidate task) {
            if(!s.Recover||s.LimitedEnd<=0||task==null||!task.QuotaStop||string.IsNullOrEmpty(task.Id)||
                s.FindPick(s.User,task.Id)==null||!Options.ValidPrompt(s.ResumePrompt))return false;
            // A thread's updatedAt can change because of a title edit. Only a turn completion is evidence.
            return task.Finished>=s.LimitedEnd-Engine.Period && task.Finished<=s.LimitedEnd &&
                   !s.Handled.Contains(task.Ticket(s.User));
        }
        internal static long Next(Quota q,long now) {
            if(q==null||q.Five==null)return now+120;
            long end=q.Five.End;
            if(end<=now)return now+60;
            if(end-now>65)return Math.Min(now+(q.Five.Left<=10?60:300),end-60);
            if(end-now>10)return end-8;
            return end+Engine.Grace;
        }
    }

    internal sealed partial class Controller {
        internal void ArmRecovery() {
            if(Busy||Faulted||State.Running||!RestoreRules.Armable(Latest,Now()))
                throw new Notice(L.T("confirmLimits"));
            if(!State.HasPicks(Latest.User)||!Options.ValidPrompt(State.ResumePrompt))
                throw new Notice(L.T("needSelection"));
            State.User=Latest.User;
            State.Recover=true;State.LimitedEnd=0;
            State.Log(L.F("enabledFor",State.Picks.Count));
            RememberWindow(Latest);KeepPhoneSchedule();
            if(Persist())Changed();
        }
        bool VerifyUser(Quota q) {
            if(!State.Recover||Faulted)return false;
            Latest=q;
            if(State.Observe(q,Now())&&!Persist())return false;
            if(q.User!=State.User||q.Plan!="plus") {
                Recent=null;SpeedNote="";State.Stop();State.Log(L.T("resumeAccount"));
                CheckAt=Now()+900;
                if(Persist())Show(L.T("resumeOff"),L.T("confirmAccount"));
                return false;
            }
            return true;
        }
        void RememberWindow(Quota q) {
            long now=Now();
            CheckAt=RestoreRules.Next(q,now);
            if(RestoreRules.Exhausted(q,now)) {
                if(State.LimitedEnd!=q.Five.End) {
                    State.LimitedEnd=q.Five.End;
                    State.Log(L.F("checkAfter",Clock.Local(State.LimitedEnd,"MM-dd HH:mm:ss")));
                }
                CheckAt=Math.Min(now+600,State.LimitedEnd+Engine.Grace);
                Show(L.T("exhaustedWait"),L.T("quotaOnly"));
            } else if(State.LimitedEnd>0 && now>=State.LimitedEnd+Engine.Period) {
                State.LimitedEnd=0;State.Log(L.T("missed"));
                Show(L.T("staleSkipped"),L.T("watchNext"));
            } else if(q.Week==null||q.Week.Left==0||q.Five==null||q.Blocked||q.Allowed!=true) {
                Show(L.T("resumeBlocked"),L.T("awaitPermit"));
            } else if(State.LimitedEnd>0) {
                CheckAt=now<State.LimitedEnd+Engine.Grace?Math.Min(CheckAt,State.LimitedEnd+Engine.Grace):now+45;
                Show(L.T("verifyWindow"),L.T("requireBoth"));
            } else {
                Show(L.T("watching"),L.T("resumeAfter"));
            }
        }
        async Task RecoveryCheck(Quota q,CancellationToken token) {
            if(!VerifyUser(q))return;
            var runner=client as IRecovery;
            if(runner==null)throw new Notice(L.T("unsupportedResume"));
            if(!RestoreRules.Available(State,q,Now())) {
                long old=State.LimitedEnd;
                RememberWindow(q);if(old!=State.LimitedEnd)Persist();
                return;
            }
            long boundary=State.LimitedEnd;
            Show(L.T("checkingCause"),L.T("checkingPriority"));
            var report=await Task.Run(()=>ScanSelected(client,State.User,true));
            token.ThrowIfCancellationRequested();
            ScannedAt=Now();Recent=report;
            var batch=report.Tasks.Where(t=>RestoreRules.Eligible(State,t)).OrderByDescending(t=>State.FindPick(State.User,t.Id).Rank)
                .ThenByDescending(t=>t.Finished).ThenBy(t=>t.Id,StringComparer.Ordinal).ToList();
            int completed=0,uncertain=0,skipped=0;
            bool deferred=false;
            foreach(var t in batch) {
                token.ThrowIfCancellationRequested();
                if(!RestoreRules.Eligible(State,t))continue;
                if(State.LimitedEnd!=boundary||Now()>=boundary+Engine.Period)break;
                string label=t.Ref;
                Show(L.T("checkingOriginal")+" "+label,L.T("verifying"));
                try {
                    if(!await Task.Run(()=>runner.Reopen(t))) {
                        State.Log(label+" "+L.T("skipUnsafe"));skipped++;continue;
                    }
                    token.ThrowIfCancellationRequested();
                    var fresh=await Task.Run(()=>client.Read());
                    token.ThrowIfCancellationRequested();
                    if(!VerifyUser(fresh))return;
                    if(!RestoreRules.Available(State,fresh,Now())) {
                        deferred=true;RememberWindow(fresh);break;
                    }
                    if(!RestoreRules.Eligible(State,t))continue;
                    string prompt=State.ResumePrompt;
                    State.Handled.Add(t.Ticket(State.User));
                    if(State.Handled.Count>256)State.Handled.RemoveAt(0);
                    State.Log(label+" "+L.T("resumeRecorded"));
                    if(!Persist())return;
                    Reserved=true;
                    Show(L.T("continuing")+" "+label,L.T("fileRisk"));
                    bool accepted=await Task.Run(()=>{token.ThrowIfCancellationRequested();return runner.Continue(t,prompt);});
                    token.ThrowIfCancellationRequested();
                    if(!accepted) {
                        Reserved=false;skipped++;
                        State.Log(label+" "+L.T("skipChanged"));
                        if(!Persist())return;
                        continue;
                    }
                    completed++;
                    var speed=MarkTurn(client,State.User,"续跑");
                    State.Log(label+" "+L.T("resumeDone"));
                    Reserved=false;
                    if(!Persist())return;
                    if(speed!=null&&speed.Turn!="")await PhoneDone(t,speed.Turn,speed,token);
                    if(Faulted)return;
                } catch(OperationCanceledException) {throw;}
                catch(Exception e) {
                    token.ThrowIfCancellationRequested();
                    if(Reserved) {
                        uncertain++;
                        State.Log(label+" "+Failure(e)+" "+L.T("inspect"));
                        Reserved=false;
                    } else {
                        skipped++;State.Log(label+" "+Failure(e)+" "+L.T("notSent"));
                    }
                    // Stop this pass on connection or approval errors. Do not reuse a broken RPC stream.
                    deferred=true;CheckAt=Now()+180;break;
                }
            }
            token.ThrowIfCancellationRequested();
            if(!deferred&&State.LimitedEnd==boundary)State.LimitedEnd=0;
            if(!deferred)CheckAt=Now()+(completed>0?15:120);
            if(completed>0 && !deferred) {
                try {
                    var after=await Task.Run(()=>client.Read());
                    token.ThrowIfCancellationRequested();
                    if(!VerifyUser(after))return;
                    if(RestoreRules.Exhausted(after,Now()))RememberWindow(after);
                } catch(OperationCanceledException){throw;}
                catch{State.Log(L.T("resumeRefresh"));}
            }
            string title=uncertain>0?L.T("unknownResult"):deferred?L.T("pausedCheck"):completed>0?L.T("resumed"):L.T("noneEligible");
            string summary=L.F("totals",completed,uncertain,skipped);
            if(report.Unknown!=0)summary+=" "+L.F("unknownCount",report.Unknown);
            if(batch.Count==0) summary=L.T("skips");
            if(report.Seen<State.Picks.Count)summary+=" "+L.F("absent",State.Picks.Count-report.Seen);
            State.Log(title+(L.IsChinese?"。":" · ")+summary);
            if(!Persist())return;
            Show(title,summary);
            if(State.Notifications&&(completed+uncertain+skipped>0))Alert(title+(L.IsChinese?"。":" · ")+summary);
        }
    }
}
