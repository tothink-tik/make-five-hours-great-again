using System;
using System.IO;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using Map=System.Collections.Generic.Dictionary<string,object>;

namespace AutoPilot {
    internal sealed class TelegramBot {
        static readonly byte[] Context=Encoding.UTF8.GetBytes("codex-autopilot-telegram-v1");
        internal readonly string Token,Chat;
        internal static bool ValidKey(string token){
            return token!=null&&Regex.IsMatch(token,@"\A[0-9]{5,20}:[a-zA-Z0-9_-]{20,160}\z");
        }
        internal static bool ValidChat(string chat){
            long n;
            return chat!=null&&Regex.IsMatch(chat,@"\A[1-9][0-9]{0,17}\z")&&long.TryParse(chat,out n);
        }
        internal TelegramBot(string token,string chat){
            if(!ValidKey(token)||!ValidChat(chat))throw new Notice("请填写有效的 Bot Token 和数字私聊 ID。");
            Token=token;Chat=chat;
        }
        internal string Protect(){
            byte[] bytes=Encoding.UTF8.GetBytes(Token+"\n"+Chat);
            try{return Convert.ToBase64String(ProtectedData.Protect(bytes,Context,DataProtectionScope.CurrentUser));}
            catch{throw new Notice("Windows 无法加密通知配置，未启用。");}
            finally{Array.Clear(bytes,0,bytes.Length);}
        }
        internal static TelegramBot Open(string secret){
            byte[] data=null;
            try{
                data=ProtectedData.Unprotect(Convert.FromBase64String(secret),Context,DataProtectionScope.CurrentUser);
                var p=Encoding.UTF8.GetString(data).Split('\n');
                if(p.Length!=2)throw new InvalidDataException();
                return new TelegramBot(p[0],p[1]);
            } catch{throw new Notice("无法读取已保存的机器人，请重新配置 Telegram。");}
            finally{if(data!=null)Array.Clear(data,0,data.Length);}
        }
        internal delegate Map Transport(string token,string method,object data);
        internal static Map Post(string token,string method,object data) {
            if(!ValidKey(token)||(method!="sendMessage"&&method!="getUpdates"))throw new Notice("机器人参数无效。");
            try{
                var req=(HttpWebRequest)WebRequest.Create("https://api.telegram.org/bot"+token+"/"+method);
                req.Method="POST";req.AllowAutoRedirect=false;req.ContentType="application/json; charset=utf-8";
                req.Timeout=9000;req.ReadWriteTimeout=9000;req.KeepAlive=false;
                var buf=Encoding.UTF8.GetBytes(Json.Serializer().Serialize(data));
                req.ContentLength=buf.Length;
                using(var s=req.GetRequestStream())s.Write(buf,0,buf.Length);
                using(var resp=(HttpWebResponse)req.GetResponse()){
                    if(resp.StatusCode!=HttpStatusCode.OK)throw new IOException();
                    using(var input=resp.GetResponseStream())
                    using(var mem=new MemoryStream()){
                        var part=new byte[8192];int n;
                        while((n=input.Read(part,0,part.Length))>0) {
                            if(mem.Length+n>2097152)throw new IOException();
                            mem.Write(part,0,n);
                        }
                        return Json.Serializer().Deserialize<Map>(Encoding.UTF8.GetString(mem.ToArray()));
                    }
                }
            }catch(WebException e){
                var response=e.Response as HttpWebResponse;
                int code=response==null?0:(int)response.StatusCode;
                if(response!=null)response.Close();
                if(code==401||code==404)throw new Notice("Telegram 拒绝了 Bot Token，请检查后再试。");
                if(code==403||code==400)throw new Notice("请在 Telegram 里先启动机器人，再检查私聊 ID。");
                if(code==409)throw new Notice("机器人正在使用其他接收方式，请手动填写私聊 ID。");
                throw new Notice("Telegram 暂时无法连接或请求受限，请检查网络。");
            }catch{throw new Notice("Telegram 没有返回可确认的结果。");}
        }
        internal static string Pair(string token,string code,Transport send){
            if(!ValidKey(token)||string.IsNullOrEmpty(code))throw new Notice("请先填写正确的 Bot Token。");
            var response=send(token,"getUpdates",new{limit=100,timeout=0});
            var list=Json.At(response,"result") as IList;
            if(!object.Equals(Json.At(response,"ok"),true)||list==null)throw new Notice("无法获取机器人私聊，请检查网络。");
            var matches=new HashSet<string>();
            foreach(var item in list.OfType<Map>()){
                var message=Json.Child(item,"message");
                var chat=Json.Child(message,"chat");
                if(Json.Str(chat,"type")!="private"||Json.Str(message,"text").Trim()!=code)continue;
                string value=Json.Num(chat,"id",0).ToString();
                if(ValidChat(value))matches.Add(value);
            }
            if(matches.Count!=1)throw new Notice("没有匹配到唯一私聊，请先把当前绑定码发给机器人。");
            return matches.First();
        }
        internal void Send(string text,Transport send){
            var answer=send(Token,"sendMessage",new{chat_id=Chat,text=text});
            var result=Json.Child(answer,"result");
            if(!object.Equals(Json.At(answer,"ok"),true)||Json.Num(result,"message_id",-1)<0||
                Json.Num(Json.Child(result,"chat"),"id",0).ToString()!=Chat)
                throw new Notice("Telegram 未确认送达，请检查机器人和私聊 ID。");
        }
    }
    internal sealed partial class Controller {
        internal TelegramBot.Transport PhoneTransport=TelegramBot.Post;
        internal long NextPhone;
        internal void KeepPhoneSchedule(){
            if(Faulted||!State.PhoneEnabled)return;
            var due=Math.Max(Now()+1,NextPhone);
            CheckAt=CheckAt<=0?due:Math.Min(CheckAt,due);
        }
        internal Review ScanSelected(ISession session,string owner,bool only,bool expand=false){
            var live=session as CodexSession;
            if(live!=null)return live.Selected(State,owner,only,expand);
            return session.Scan();
        }
        internal async Task PhoneDone(Candidate t,string turn,TurnSpeed speed,CancellationToken token) {
            if(!State.PhoneEnabled||Latest==null||State.PhoneOwner!=Latest.User||
               State.FindPick(Latest.User,t.Id)==null||string.IsNullOrEmpty(turn)||Faulted)return;
            var ticket=Json.Fingerprint("phone\n"+Latest.User+"\n"+t.Id+"\n"+turn);
            if(State.Notified.Contains(ticket))return;
            token.ThrowIfCancellationRequested();
            State.Notified.Add(ticket);if(State.Notified.Count>256)State.Notified.RemoveAt(0);
            if(!Persist())return;
            string text=Brand.Name+"\n"+(speed==null?"已选对话本轮完成":"自动续跑本轮完成")+
                " · "+t.Ref+"\n"+Clock.Local(speed==null?t.Finished:Now(),"MM-dd HH:mm");
            if(speed!=null&&speed.Measured)text+=" · "+speed.Display;
            var encrypted=State.PhoneSecret;
            try{
                await Task.Run(()=>{token.ThrowIfCancellationRequested();TelegramBot.Open(encrypted).Send(text,PhoneTransport);});
                State.Log("Telegram 已确认通知 · "+t.Ref+"。");
            } catch(OperationCanceledException){throw;}
            catch(Exception e){
                State.Log("Telegram 通知未确认 · "+t.Ref+"。"+(e is Notice?e.Message:"请检查网络和通知设置。"));
                if(State.Notifications)Alert("手机通知未确认，请查看本机记录。");
            }
            Persist();
        }
        internal async Task CheckPhone(CancellationToken token){
            if(!State.PhoneEnabled||Latest==null||client==null||Faulted||token.IsCancellationRequested)return;
            if(Latest.User!=State.PhoneOwner||!State.HasPicks(Latest.User)){
                State.PhoneEnabled=false;
                State.Log("账号或对话选择已变化，手机通知已停止。");Persist();return;
            }
            if(NextPhone<=Now()){
                NextPhone=Now()+120;
                try {
                    string owner=Latest.User;
                    var scan=await Task.Run(()=>ScanSelected(client,owner,true));
                    token.ThrowIfCancellationRequested();
                    foreach(var t in scan.Dialogs){
                        var pick=State.FindPick(owner,t.Id);
                        if(pick==null||t.Status!="completed"||t.Finished<=Math.Max(pick.Added,State.PhoneSince)||t.Finished>Now()+5)continue;
                        await PhoneDone(t,t.Turn,null,token);
                    }
                }catch(OperationCanceledException){return;}
                catch{State.Log("暂时无法检查手机通知，稍后再查。");Persist();}
            }
            KeepPhoneSchedule();
        }
    }
}
