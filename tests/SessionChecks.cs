using System;
using System.IO;
using System.Text.Json.Nodes;
using KingdomFrp;

static class SessionChecks
{
    static int count;
    static void Check(bool ok, string name)
    {
        if (!ok) throw new Exception("FAILED: " + name);
        ++count;
    }

    static void Rejected(Action action, string name)
    {
        try { action(); }
        catch (FormatException) { Check(true, name); return; }
        Check(false, name);
    }

    static void Main(string[] args)
    {
        var sample = File.ReadAllText(args[0]);
        Check(RelayConfig.CheckTomlLocalPort(sample, 37200) == "kingdom-two-crowns", "bundled TOML");
        Check(RelayConfig.CheckTomlLocalPort(sample.Replace("\r\n", "\n").Replace("\n", "\r\n"), 37200) == "kingdom-two-crowns", "Windows line endings");
        Rejected(() => RelayConfig.CheckTomlLocalPort(sample, 37201), "stale FRP target");
        Rejected(() => RelayConfig.CheckTomlLocalPort(sample.Replace("\"udp\"", "\"tcp\""), 37200), "TCP instead of UDP");
        var relay = new RelayStatus("kingdom-two-crowns");
        relay.Observe("[different] start proxy success");
        Check(relay.State == RelayState.Starting, "unrelated proxy cannot mark ready");
        relay.Observe("[kingdom-two-crowns] start proxy success");
        Check(relay.State == RelayState.Ready, "configured proxy confirmed");
        relay.Failed();
        Check(relay.State == RelayState.Failed, "exited relay not ready");
        var json = RelayConfig.RetargetLegacy("{\"serverAddr\":\"example.org\",\"proxies\":[{\"name\":\"game\",\"type\":\"udp\",\"localPort\":37200,\"remotePort\":45555}]}", 37201, out var name);
        var proxy = JsonNode.Parse(json)["proxies"][0];
        Check(name == "game" && (int)proxy["localPort"] == 37201 && (int)proxy["remotePort"] == 45555, "legacy target retargeted; public port preserved");

        var a = new JoinAttempt("192.0.2.10", 45555, 45, (IntPtr)10, (IntPtr)11);
        Check(a.Matches("192.0.2.10", 1) && a.Port == 45555, "exact address and mapped port");
        Check(!a.Matches("192.0.2.11", 1) && !a.Matches("192.0.2.10", 45), "unrelated and expired dispatch rejected");
        Check(a.Matches("192.0.2.10", 1) && a.Matches("192.0.2.10", 2), "retry stays on mapped port");
        a.Router = (IntPtr)10;
        Check(!a.Owns((IntPtr)10, (IntPtr)11, true), "previous transport not owned");
        Check(!a.Owns((IntPtr)20, (IntPtr)22, true), "unrelated router not owned");
        Check(a.Owns((IntPtr)10, (IntPtr)12, true), "owned native router dispatch");
        a.Transport = (IntPtr)12;
        Check(a.Owns((IntPtr)20, (IntPtr)12, true), "captured transport survives router swap");
        Check(!a.Owns((IntPtr)10, (IntPtr)13, true), "different transport cannot overwrite ownership");
        Check(!a.Owns((IntPtr)20, (IntPtr)12, false), "not a client");
        a.Cancelled = true;
        Check(a.Matches("192.0.2.10", 3) && a.Owns((IntPtr)10, (IntPtr)12, true), "late dispatch can be identified after cancel");
        a.TransportActive = true;
        Check(!a.Matches("192.0.2.10", 4), "active client no longer rewrites other calls");
        Check(Endpoint.ValidServer("example.org") && Endpoint.Port("45555") == 45555, "endpoint parsing");
        Rejected(() => Endpoint.Port("0"), "zero port");
        Console.WriteLine($"{count} checks passed.");
    }
}
