using System;
using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Threading;

namespace KingdomFrp
{
    internal sealed class JoinAttempt
    {
        internal readonly string Address;
        internal readonly ushort Port;
        internal readonly float Until;
        readonly IntPtr originalRouter, originalTransport;
        internal IntPtr Router, Transport;
        internal bool TransportActive, Cancelled;

        internal JoinAttempt(string address, ushort port, float until, IntPtr router, IntPtr transport)
        {
            Address = address;
            Port = port;
            Until = until;
            originalRouter = router;
            originalTransport = transport;
        }

        internal bool Matches(string address, float now) =>
            !TransportActive && now < Until && IPAddress.TryParse(address, out var ip) && ip.ToString() == Address;

        internal bool Owns(IntPtr router, IntPtr transport, bool client)
        {
            if (!client || router == IntPtr.Zero || transport == IntPtr.Zero ||
                router == originalRouter && transport == originalTransport) return false;
            // Prefer the transport captured by the constructor; the router is a
            // fallback only when the game actually dispatched our requested endpoint.
            return Transport != IntPtr.Zero ? transport == Transport :
                Router != IntPtr.Zero && router == Router;
        }
    }

    internal enum RelayState { Starting, Ready, Failed }

    internal sealed class RelayStatus
    {
        readonly string proxy;
        int state;
        internal RelayStatus(string proxy = null) => this.proxy = proxy;
        internal RelayState State => (RelayState)Volatile.Read(ref state);
        internal void Failed() => Interlocked.Exchange(ref state, (int)RelayState.Failed);

        internal void Observe(string line)
        {
            if (string.IsNullOrEmpty(line) || proxy == null) return;
            var label = "[" + proxy + "]";
            if (!line.Contains(label, StringComparison.Ordinal)) return;
            if (line.Contains("start proxy success", StringComparison.OrdinalIgnoreCase))
                Interlocked.Exchange(ref state, (int)RelayState.Ready);
            else if (line.Contains("start error", StringComparison.OrdinalIgnoreCase))
                Failed();
        }
    }

    internal static class RelayConfig
    {
        // The bundled sample uses [[proxies]] with simple string and integer values.
        // Never rewrite user TOML. If its layout is unsupported, the user can run
        // frpc separately rather than having the mod claim the room is public.
        internal static string CheckTomlLocalPort(string text, ushort port)
        {
            var sections = Regex.Split(text.Replace("\r\n", "\n"), @"(?m)^\s*\[\[\s*proxies\s*\]\]\s*(?:#.*)?$");
            for (var i = 1; i < sections.Length; ++i)
            {
                var block = sections[i];
                if (ReadTomlString(block, "type") != "udp") continue;
                var localPort = Regex.Match(block, @"(?m)^[ \t]*localPort[ \t]*=[ \t]*(\d+)[ \t]*(?:#.*)?$");
                var name = ReadTomlString(block, "name");
                if (!localPort.Success || !ushort.TryParse(localPort.Groups[1].Value, out var configured) ||
                    configured != port || string.IsNullOrWhiteSpace(name)) continue;
                return name;
            }
            throw new FormatException($"请在 frpc.toml 的 UDP 代理中设置 localPort = {port}。");
        }

        static string ReadTomlString(string block, string key)
        {
            var match = Regex.Match(block, "(?m)^[ \\t]*" + key +
                @"[ \t]*=[ \t]*(['""])([^'""\r\n]+)\1[ \t]*(?:#.*)?$");
            return match.Success ? match.Groups[2].Value : null;
        }

        internal static string RetargetLegacy(string text, ushort port, out string name)
        {
            var profile = JsonNode.Parse(text);
            if (profile?["serverAddr"] == null || profile["proxies"] is not JsonArray proxies || proxies.Count != 1 ||
                (string)proxies[0]?["type"] != "udp")
                throw new FormatException("旧版 FRP 配置不含单个 UDP 代理，请检查配置。");
            var proxy = proxies[0];
            name = (string)proxy["name"];
            if (string.IsNullOrWhiteSpace(name)) throw new FormatException("旧版 UDP 代理没有名称。");
            proxy["localPort"] = (int)port;
            return profile.ToJsonString();
        }
    }
}
