using System;
using System.IO;
using System.Threading;
using AutoPilot;
// Read the public usage fields and negotiate an EMPTY, ephemeral thread only. Never start a turn.
internal class CheckCli {
    static int Main(string[] args) {
        try {
            using(var c=new CodexSession("",Path.Combine(Environment.CurrentDirectory,"build","empty"),CancellationToken.None)) {
                var q=c.Read();
                Console.WriteLine("Usage: plan="+q.Label+"; permissionKnown="+q.Allowed.HasValue+"; 5h="+(q.Five!=null)+"; week="+(q.Week!=null));
                if(args.Length>0 && args[0]=="--empty-thread") {
                    c.Prepare();
                    Console.WriteLine("Read-only empty ephemeral thread: OK (no turn)");
                }
            }
            return 0;
        } catch(Exception ex){Console.WriteLine(ex.GetType().Name+": "+(ex is Notice?ex.Message:"CLI error"));return 2;}
    }
}
