using System;
using System.Linq;
using System.Collections.Generic;
using KKChat;

internal static class Program
{
    static int passed;
    static void Check(bool actual, string name)
    {
        if (!actual) throw new Exception(name);
        Console.WriteLine("PASS " + name);
        passed++;
    }
    static Packet Round(Packet p, bool server) => Wire.Read(Wire.Write(p), server);
    static void Main()
    {
        var a = new Authority(250, 256, 6, 5);
        var roster = Enumerable.Range(1, 10).Select(i => a.Identify((ulong)i, "Same Name")).ToArray();
        Check(roster.Take(8).Select(p => p.Color).Distinct().Count() == 8, "unique first eight colors");
        Check(roster[8].Color < 8 && a.Identify(2, "Renamed").Color == roster[1].Color, "overflow and reconnect colors");
        Check(!a.Submit(null,"fake",0), "unbound sender rejected");
        Check(Rules.Clean(" \r\n ",256) == null && Rules.Clean("A\0B\u202EC",256) == "A BC", "controls, bidi and blanks");
        string emoji = string.Concat(Enumerable.Repeat("🐈", 256));
        Check(Rules.Clean(emoji,256) == emoji && Rules.Clean(emoji + "x",256) == null && Rules.Clean("\ud800",256) == null, "Unicode scalar boundary");
        Check(Rules.Literal("</noparse><size=200>") == "<noparse><</noparse>/noparse><noparse><</noparse>size=200>", "TMP literal delimiter escaping");
        Guid nonce = Guid.NewGuid();
        var clients = new[] {new Replica(), new Replica(), new Replica()};
        foreach (var client in clients) client.Install(Round(new(Kind.Snapshot, nonce, a.Id, Snapshot:a.Snapshot()), false).Snapshot);
        a.Published += m => {
            foreach (var client in clients)
            {
                var packet = Round(new(Kind.Live,nonce,a.Id,Message:m),false);
                if (!client.Receive(a.Id,packet.Message,1) || !client.Receive(a.Id,packet.Message,2)) throw new Exception("delivery");
            }
        };
        for (int i=0;i<300;i++)
        {
            string body = i == 0 ? emoji : i.ToString();
            var packet = Round(new(Kind.Submit,nonce,a.Id,body),true);
            if (!a.Submit(roster[i%3],packet.Text,i)) throw new Exception("submit");
        }
        Check(clients.All(c=>c.Sequence==300 && c.Rows.Count==250 && c.Rows[0].Message.Sequence==51), "three replicas, own echoes, duplicate delivery and FIFO");
        Check(clients.All(c=>c.Rows.Select(r=>r.Message).SequenceEqual(clients[0].Rows.Select(r=>r.Message))), "identical authoritative order");
        var snapshot = Round(new(Kind.Snapshot,nonce,a.Id,Snapshot:a.Snapshot()),false).Snapshot;
        var late = new Replica();
        a.Activity(null,"A deal was completed.");
        var live = a.Snapshot().History[^1];
        late.Install(snapshot);
        Check(late.Rows.All(r=>double.IsNegativeInfinity(r.Arrived)) && late.People.Count==10, "snapshot is silent and carries disconnected identities");
        Check(late.Receive(a.Id,live,20) && late.Receive(a.Id,live,21) && late.Sequence==301 && late.Rows.Count==250, "live traffic following snapshot watermark");
        late.Install(snapshot);
        Check(late.Sequence==301 && !late.Receive(Guid.NewGuid(),live,22) && !late.Receive(a.Id,live with { Sequence=303 },23), "stale snapshot, wrong session, gap recovery signal");
        var b = new Authority(2,8,2,5);
        var p1=b.Identify(1,"One"); var p2=b.Identify(2,"Two");
        Check(b.Submit(p1,"a",0) && b.Submit(p2,"b",0) && b.Submit(p1,"c",0) && !b.Submit(p1,"d",1) &&
            b.Submit(p1,"e",5), "per-identity sliding window and simultaneous sends");
        Check(!b.Submit(p2,"123456789",6) && !b.Submit(p2," ",6), "host validation independent of client");
        var throttle = new Authority(10, 256, 1, 5);
        var rider = throttle.Identify(5, "Rider");
        throttle.Submit(rider, "one", 1);
        Check(!throttle.Submit(rider, "two", 2.5, out int remaining) && remaining == 3500 &&
            !throttle.Submit(rider, "two", 4, out int later) && later == 2000 &&
            throttle.Submit(rider, "two", 6, out int ready) && ready == 0, "cooldown reports remaining time without extending it");
        var request = Round(new(Kind.Submit, nonce, throttle.Id, "two", Request: 17), true);
        var response = new Packet(Kind.SendResult, nonce, throttle.Id, Request: 17, RetryMs: remaining);
        Check(request.Request == 17 && request.Text == "two" && Round(response, false) == response &&
            Round(response, true) == null && Round(response with {RetryMs = 120001}, false) == null,
            "private send result preserves request and bounded host delay");
        throttle.EconomicActivity(rider, $"paid {new Currency("$1,250.50")} to {"Albert Hoover"} at {"West Gas Mart <b>"}. Remaining debt is {new Currency("$0")}.");
        var styled = throttle.Snapshot();
        var rich = Rules.Markup(styled.History[^1]);
        Check(rich.Contains("<color=#A9ADB2>[S]</color>") && rich.Contains("<color=#81D996>$1,250.50</color>") &&
            rich.Contains("<color=#81D996>$0</color>") && rich.Contains("<color=#FFAB52>Albert Hoover</color>") &&
            rich.Contains("<color=#FFAB52>West Gas Mart <noparse><</noparse>b></color>") &&
            rich.Contains($"<color=#{Rules.Palette[rider.Color]}>Rider</color>"), "system tag, both amounts, NPC, place and actor use their own colors");
        Check(Rules.Markup(Round(new(Kind.Live,nonce,styled.Session,Message:styled.History[^1]),false).Message) == rich &&
            Rules.Markup(Round(new(Kind.Snapshot,nonce,styled.Session,Snapshot:styled),false).Snapshot.History[^1]) == rich,
            "activity highlights survive live and historical delivery");
        Check(!Rules.Markup(new(2,0,false,rider,"[S] $100 <color=green>")).Contains("#81D996") &&
            Rules.Markup(new(2,0,false,rider,"<b>")).EndsWith("<noparse><</noparse>b>"), "player text remains literal and neutral");
        var bytes=Wire.Write(new(Kind.Submit,nonce,a.Id,"hello"));
        Check(Wire.Read(bytes,false)==null && Wire.Read(Wire.Write(new(Kind.Live,nonce,a.Id,Message:live)),true)==null, "direction restrictions prevent system spoofing");
        Check(Wire.Read(bytes[..^1],true)==null && Wire.Read(bytes.Concat(new byte[]{12}).ToArray(),true)==null && Wire.Read(new byte[Wire.MaxRequest+1],true)==null, "truncated, trailing and oversized requests");
        bytes[^1]=0xff;
        Check(Wire.Read(bytes,true)==null, "invalid UTF-8");
        bytes[4]=99;
        Check(Wire.Read(bytes,true)?.Kind==Kind.Incompatible, "protocol version mismatch");
        Check(Rules.Significant(120,1000,100,.05m) && !Rules.Significant(800,1000000,100,.05m), "economic progression examples");
        Check(Rules.Significant(250,5000,100,.05m) && !Rules.Significant(249.99f,5000,100,.05m), "inclusive threshold and fractional currency");
        Check(!Rules.Significant(120,null,100,.05m) && !Rules.Significant(120,float.NaN,100,.05m) &&
            Rules.Significant(100,-100,100,.05m) && Rules.Significant(100,0,100,.05m), "missing, nonfinite, negative and zero worth");
        Check(Rules.Alpha(5,5,1)==1 && Rules.Alpha(5.5,5,1)==.5f && Rules.Alpha(9,5,1)==0 && Rules.Alpha(double.PositiveInfinity,5,1)==0, "individual fade and expired history");
        var random=new Random(47);
        byte[] valid=Wire.Write(new(Kind.Snapshot,nonce,a.Id,Snapshot:snapshot));
        for(int i=0;i<2000;i++)
        {
            var fuzz=(byte[])valid.Clone();
            fuzz[random.Next(fuzz.Length)]=(byte)random.Next(256);
            Wire.Read(fuzz,false);
        }
        Check(true,"2,000 deterministic malformed snapshot mutations handled");
        Console.WriteLine($"{passed} checks passed.");
    }
}

