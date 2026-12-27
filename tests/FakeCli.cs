using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;
using D=System.Collections.Generic.Dictionary<string,object>;
// A protocol fixture. No network calls, config files or credentials.
static class FakeCli {
    static JavaScriptSerializer codec=new JavaScriptSerializer();
    static void Output(object o) {Console.WriteLine(codec.Serialize(o));Console.Out.Flush();}
    static int Main(string[] args) {
        Console.InputEncoding=new UTF8Encoding(false);Console.OutputEncoding=new UTF8Encoding(false);
        if(args.Length==0 || args[0]!="app-server")return 5;
        string test=Environment.GetEnvironmentVariable("AUTOPILOT_TEST_CASE")??"";
        string line;bool hello=false;bool ready=false;
        int n=0, turnReads=0,lists=0;
        long start=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string dir=Directory.GetCurrentDirectory();
        var original=new {id="original-test",cwd=dir,modelProvider="openai",ephemeral=false,status=new {type="idle"},updatedAt=start-20,name="demo"};
        bool resumed=false;
        bool restore=test.StartsWith("restore");
        string strength=test.StartsWith("bench-effort-")?test.Substring("bench-effort-".Length):"";
        string[] levels={"low","medium","high","xhigh","max","ultra"};
        if(strength=="mismatch"||strength=="missing")strength="medium";
        while((line=Console.ReadLine())!=null) {
            D msg=codec.Deserialize<D>(line);
            string m=(string)msg["method"];
            var p=(D)msg["params"];
            if(m=="initialized"){if(!hello)return 4;ready=true;continue;}
            object id=msg["id"];
            if(m=="initialize"){hello=true;Output(new {id,result=new {userAgent="fixture"}});continue;}
            if(!ready)return 1;
            if(m=="account/read") {
                Output(new {id,result=new {account=new {type=test=="key"?"apiKey":"chatgpt",planType="plus",email="abc@example.invalid"}}});
            } else if(m=="account/rateLimits/read") {
                if(!(bool)p["excludeResetCreditDetails"])return 10;
                if(test=="err"){Output(new {id,error=new {code=-32000,message="401 SECRET_VALUE"}});continue;}
                n++;
                long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                Output(new {method="account/rateLimits/updated",@params=new {rateLimits=new {}}});
                Output(new {id,result=new {accountId="test",ordinaryUsageAllowed=true,
                    rateLimitsByLimitId=new {codex=new {limitId="codex",planType="plus",
                    primary=new {usedPercent=(n>2?1:0),windowDurationMins=300,resetsAt=now+17999},
                    secondary=new {usedPercent=33,windowDurationMins=10080,resetsAt=now+80500}}}}});
            } else if(m=="model/list"&&test.StartsWith("bench")) {
                if((bool)p["includeHidden"])return 40;
                if(p["cursor"]==null)Output(new {id,result=new {data=new[]{new {model="gpt-6.2-sol",hidden=false,supportedReasoningEfforts=levels.Select(name=>new{reasoningEffort=name}).ToArray()},new {model="hidden",hidden=true,supportedReasoningEfforts=levels.Select(name=>new{reasoningEffort=name}).ToArray()}},nextCursor="next"}});
                else Output(new {id,result=new {data=new[]{new {model="gpt-6.2-sol"},new {model="gpt-6-sol"}}}});
            } else if(restore && m=="thread/list") {
                lists++;
                object[] records=(lists>1&&test=="restore-archive")?new object[0]:new object[]{original};
                Output(new {id,result=new {data=records}});
            } else if(restore && m=="thread/read") {
                if((string)p["threadId"]!="original-test"||(bool)p["includeTurns"])return 21;
                Output(new {id,result=new {thread=original}});
            } else if(restore && m=="thread/turns/list") {
                if((string)p["threadId"]!="original-test"||(int)p["limit"]!=1||(string)p["itemsView"]!="notLoaded")return 22;
                turnReads++;
                var status=(test=="restore-manual"?"interrupted":test=="restore-race"&&turnReads>2?"completed":"failed");
                string code=test=="restore-rate"?"rateLimitExceeded":"usageLimitExceeded";
                Output(new {id,result=new {data=new[]{new {id="old-turn",completedAt=start-45,status=status,error=new {codexErrorInfo=code}}}}});
            } else if(restore && m=="thread/resume") {
                if((string)p["threadId"]!="original-test"||!(bool)p["excludeTurns"]||p.ContainsKey("sandbox")||p.ContainsKey("developerInstructions"))return 23;
                resumed=true;
                Output(new {id,result=new {thread=original,modelProvider="openai",approvalPolicy="on-request",
                    sandbox=new {type=test=="restore-unsafe"?"dangerFullAccess":"workspaceWrite"},cwd=dir}});
            } else if(restore && m=="turn/start") {
                File.AppendAllText("resumed.txt","1");
                var inputs=(System.Collections.IList)p["input"];
                if(!resumed||inputs.Count!=1||((D)inputs[0])["text"].ToString()!="继续"||
                    (string)p["threadId"]!="original-test"||p.Count!=2||turnReads!=3||n<2)return 24;
                if(test=="restore-drop")return 0;
                Output(new {id,result=new {turn=new {id="resumed-turn",status="inProgress"}}});
                if(test=="restore-approval"){Output(new {id=812,method="item/commandExecution/requestApproval",@params=new {}});continue;}
                Output(new {method="turn/completed",@params=new {threadId="original-test",turn=new {id="resumed-turn",status="completed"}}});
            } else if(restore){return 25;}
            else if(m=="thread/start") {
                if((bool)p["ephemeral"]!=true || (string)p["approvalPolicy"]!="never" || (string)p["sandbox"]!="read-only"||
                    (string)p["modelProvider"]!="openai"||!p.ContainsKey("developerInstructions"))return 3;
                string selected=test=="bench-custom"?"gpt-6-sol":"gpt-6.2-sol";
                var config=(D)p["config"];
                if(strength==""){if(config.ContainsKey("model_reasoning_effort"))return 45;}
                else if(!config.ContainsKey("model_reasoning_effort")||(string)config["model_reasoning_effort"]!=strength)return 46;
                if(test.StartsWith("bench")){
                    if(!p.ContainsKey("model")||!selected.Equals(p["model"]))return 41;
                    if(test=="bench-reject"){Output(new{id,error=new{code=-32000,message="unavailable"}});continue;}
                }else if(p.ContainsKey("model"))return 43;
                string actual=test=="bench-effort-mismatch"?"xhigh":test=="bench-effort-missing"?null:strength==""?"ultra":strength;
                Output(new {id,result=new {reasoningEffort=actual,model=test=="bench-mismatch"?"gpt-6-astra":test=="bench-noid"?"":selected,thread=new {id="t",ephemeral=true},approvalPolicy="never",
                    sandbox=new {type="readOnly",networkAccess=test=="unsafe"},modelProvider="openai"}});
            } else if(m=="turn/start"&&test.StartsWith("bench")){
                var entries=(System.Collections.IList)p["input"];
                if(entries.Count!=1||((D)entries[0])["text"].ToString()!="List 001 through 120 as three-digit numbers separated by spaces. Nothing else."||
                    (string)p["threadId"]!="t"|| (string)((D)p["sandboxPolicy"])["type"]!="readOnly")return 42;
                if(strength==""){if(p.ContainsKey("effort"))return 47;}
                else if(!p.ContainsKey("effort")||(string)p["effort"]!=strength)return 48;
                File.AppendAllText("bench.count","1");
                Output(new {id,result=new {turn=new {id="turn1",status="inProgress"}}});
                if(test=="bench-switch")Output(new {method="model/rerouted",@params=new{threadId="t",turnId="turn1",toModel="gpt-6-sol"}});
                var meter=new {outputTokens=240};
                Output(new {method="thread/tokenUsage/updated",@params=new {threadId="t",turnId="turn1",tokenUsage=new{last=meter,total=meter}}});
                Output(new {method="turn/completed",@params=new {threadId="t",turn=new {id="turn1",status="completed",durationMs=3000}}});
            } else if(m=="turn/start") {
                if(p.ContainsKey("effort"))return 49;
                var inputs=(System.Collections.IList)p["input"];
                if(inputs.Count!=1 || (string)p["threadId"]!="t" || ((D)inputs[0])["text"].ToString()!="请只回复 OK。" ||
                   (string)((D)p["sandboxPolicy"])["type"]!="readOnly")return 4;
                if(test=="e2e")File.AppendAllText("fixture-attempts.txt","1");
                if(test=="drop")return 0;
                var done=new {method="turn/completed",@params=new {threadId="t",turn=new {id="turn1",status=test=="fail"?"failed":"completed"}}};
                if(test=="early")Output(done);
                Output(new {id,result=new {turn=new {id="turn1",status="inProgress"}}});
                if(test=="prompt") {Output(new {id=887,method="item/commandExecution/requestApproval",@params=new {}});return 0;}
                Output(new {method="turn/completed",@params=new {threadId="else",turn=new {id="turn1",status="failed"}}});
                Output(new {method="turn/completed",@params=new {threadId="t",turn=new {id="bad",status="failed"}}});
                if(test!="early")Output(done);
            } else return 9;
        }
        return 0;
    }
}
