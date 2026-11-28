using System;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace KingdomFrp
{
    internal static class Endpoint
    {
        // 联机地址支持标准 IPv4 地址和域名。
        internal static bool ValidServer(string server)
        {
            if (IPAddress.TryParse(server, out var ip))
                return ip.AddressFamily == AddressFamily.InterNetwork && ip.ToString() == server;
            return Uri.CheckHostName(server) == UriHostNameType.Dns;
        }

        internal static ushort Port(string text)
        {
            if (!ushort.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture,
                out var port) || port == 0) throw new FormatException("端口须为 1 到 65535 的整数。");
            return port;
        }

    }
}
