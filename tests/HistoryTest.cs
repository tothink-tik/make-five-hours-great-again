using System;
using System.IO;
using System.Threading;
using AutoPilot;
static class HistoryTest {
    static int Main(string[] args) {
        var home=Path.GetFullPath(args[0]);
        if(!home.StartsWith(Path.Combine(Environment.CurrentDirectory,"build","empty-probe-"),StringComparison.OrdinalIgnoreCase)
            ||File.Exists(Path.Combine(home,"auth.json"))||!Directory.Exists(Path.Combine(home,"empty")))return 4;
        Environment.SetEnvironmentVariable("CODEX_HOME",home);
        Environment.SetEnvironmentVariable("CODEX_SQLITE_HOME",home);
        using(var session=new CodexSession("",Path.Combine(home,"empty"),CancellationToken.None,true)){
            var scan=session.Scan();
            Console.WriteLine("History scan: "+scan.Seen+" candidates: "+scan.Tasks.Count+" usage limits: "+scan.Exhausted);
            if(scan.Tasks.Count!=1)return 1;
            var t=scan.Tasks[0];
            Console.WriteLine(t.Status+" "+t.Code+" "+t.Finished);
            bool expected=args[1]=="quota";
            if(expected!=t.QuotaStop)return 2;
            bool matched=session.Reopen(t);
            Console.WriteLine("Eligible empty resume preflight (no turn/start): "+matched);
            if(matched!=expected)return 3;
        }
        return 0;
    }
}
