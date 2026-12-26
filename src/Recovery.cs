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
                throw new Notice("请先刷新并确认 Plus 的五小时和周额度。");
            if(!State.HasPicks(Latest.User)||!Options.ValidPrompt(State.ResumePrompt))
                throw new Notice("先选择允许续跑的对话，保存提示词后再开启。");
            State.User=Latest.User;
            State.Recover=true;State.LimitedEnd=0;
            State.Log("已开启额度续跑，仅检查已选的 "+State.Picks.Count+" 个对话。");
            RememberWindow(Latest);KeepPhoneSchedule();
            if(Persist())Changed();
        }
        bool VerifyUser(Quota q) {
            if(!State.Recover||Faulted)return false;
            Latest=q;
            if(State.Observe(q,Now())&&!Persist())return false;
            if(q.User!=State.User||q.Plan!="plus") {
                Recent=null;SpeedNote="";State.Stop();State.Log("账号或套餐变更，已停止自动续跑。");
                CheckAt=Now()+900;
                if(Persist())Show("自动续跑已停止","请确认当前账号后再开启。");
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
                    State.Log("五小时额度耗尽，等待 "+Clock.Local(State.LimitedEnd,"MM-dd HH:mm:ss")+" 之后复查。");
                }
                CheckAt=Math.Min(now+600,State.LimitedEnd+Engine.Grace);
                Show("额度耗尽，等待恢复","恢复后只向已选且因额度耗尽而失败的对话发送续跑提示词。");
            } else if(State.LimitedEnd>0 && now>=State.LimitedEnd+Engine.Period) {
                State.LimitedEnd=0;State.Log("已错过一整个窗口，不追发旧任务。");
                Show("已跳过过期任务","继续监测下一次五小时额度耗尽。");
            } else if(q.Week==null||q.Week.Left==0||q.Five==null||q.Blocked||q.Allowed!=true) {
                Show("暂时无法续跑","等待额度和服务端许可恢复，不会额外购买额度。");
            } else if(State.LimitedEnd>0) {
                CheckAt=now<State.LimitedEnd+Engine.Grace?Math.Min(CheckAt,State.LimitedEnd+Engine.Grace):now+45;
                Show("等待确认新窗口","需要服务端许可、五小时余额和周余额均可用。");
            } else {
                Show("正在监测五小时额度","任务因额度耗尽失败后，将在额度恢复时自动继续。");
            }
        }
        async Task RecoveryCheck(Quota q,CancellationToken token) {
            if(!VerifyUser(q))return;
            var runner=client as IRecovery;
            if(runner==null)throw new Notice("此连接不支持恢复会话。");
            if(!RestoreRules.Available(State,q,Now())) {
                long old=State.LimitedEnd;
                RememberWindow(q);if(old!=State.LimitedEnd)Persist();
                return;
            }
            long boundary=State.LimitedEnd;
            Show("正在核对中断原因","按优先级检查选中对话的最后一轮。");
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
                Show("正在核对原会话 "+label,"检查最新轮次、所在目录和权限。");
                try {
                    if(!await Task.Run(()=>runner.Reopen(t))) {
                        State.Log(label+" 已变化、正在运行或权限不适合，跳过。");skipped++;continue;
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
                    State.Log(label+" 已登记本次续跑，结果不明也不重复提交。");
                    if(!Persist())return;
                    Reserved=true;
                    Show("正在续跑原会话 "+label,"本轮可能修改原项目文件。关闭续跑会结束本机连接。");
                    bool accepted=await Task.Run(()=>{token.ThrowIfCancellationRequested();return runner.Continue(t,prompt);});
                    token.ThrowIfCancellationRequested();
                    if(!accepted) {
                        Reserved=false;skipped++;
                        State.Log(label+" 会话已变化，未发送，已跳过。");
                        if(!Persist())return;
                        continue;
                    }
                    completed++;
                    var speed=MarkTurn(client,State.User,"续跑");
                    State.Log(label+" 原会话已收到续跑提示词，本轮执行结束。");
                    Reserved=false;
                    if(!Persist())return;
                    if(speed!=null&&speed.Turn!="")await PhoneDone(t,speed.Turn,speed,token);
                    if(Faulted)return;
                } catch(OperationCanceledException) {throw;}
                catch(Exception e) {
                    token.ThrowIfCancellationRequested();
                    if(Reserved) {
                        uncertain++;
                        State.Log(label+" "+Failure(e)+" 请检查原会话，不自动重发。");
                        Reserved=false;
                    } else {
                        skipped++;State.Log(label+" "+Failure(e)+" 未提交。");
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
                catch{State.Log("本轮续跑完成，稍后重新读取余额。");}
            }
            string title=uncertain>0?"续跑结果待确认":deferred?"已暂停本次检查":completed>0?"原会话续跑完成":"本轮没有可自动续跑的任务";
            string summary="完成 "+completed+" 个，未确认 "+uncertain+" 个，跳过 "+skipped+" 个。";
            if(report.Unknown!=0)summary+="另有 "+report.Unknown+" 个状态未知。";
            if(batch.Count==0) summary="手动中断、未勾选和已恢复的对话均跳过。";
            if(report.Seen<State.Picks.Count)summary+=" "+(State.Picks.Count-report.Seen)+" 个已选对话不在列表中。";
            State.Log(title+"。"+summary);
            if(!Persist())return;
            Show(title,summary);
            if(State.Notifications&&(completed+uncertain+skipped>0))Alert(title+"。"+summary);
        }
    }
}
