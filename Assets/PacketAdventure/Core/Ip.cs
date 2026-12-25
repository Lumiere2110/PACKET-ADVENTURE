using System;

namespace PacketAdventure.Net
{
    /// <summary>IPv4 アドレスの計算。アドレスは uint（ネットワークの並び順のまま）で扱う。</summary>
    public static class Ip
    {
        public const uint Broadcast = 0xFFFFFFFF;

        public static bool TryParse(string text, out uint ip)
        {
            ip = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            var parts = text.Trim().Split('.');
            if (parts.Length != 4) return false;
            foreach (var p in parts)
            {
                if (p.Length == 0 || p.Length > 3) return false;
                foreach (var c in p) if (c < '0' || c > '9') return false;
                var v = int.Parse(p);
                if (v > 255) return false;
                ip = (ip << 8) | (uint)v;
            }
            return true;
        }

        public static uint Parse(string text) => TryParse(text, out var ip) ? ip : throw new FormatException("IPアドレスではない: " + text);
        public static string Text(uint ip) => (ip >> 24) + "." + ((ip >> 16) & 255) + "." + ((ip >> 8) & 255) + "." + (ip & 255);
        public static uint Mask(int prefix) => prefix <= 0 ? 0 : prefix >= 32 ? 0xFFFFFFFF : 0xFFFFFFFF << (32 - prefix);
        public static bool Same(uint a, uint b, int prefix) => (a & Mask(prefix)) == (b & Mask(prefix));

        /// <summary>「192.168.1.0/24」を読む。「any」は 0.0.0.0/0。/ が無ければ /32。</summary>
        public static bool TryCidr(string text, out uint net, out int prefix)
        {
            net = 0; prefix = 0;
            if (text == null) return false;
            text = text.Trim();
            if (text == "any") return true;
            var i = text.IndexOf('/');
            prefix = 32;
            if (i >= 0)
            {
                if (!int.TryParse(text.Substring(i + 1), out prefix) || prefix < 0 || prefix > 32) return false;
                text = text.Substring(0, i);
            }
            if (!TryParse(text, out net)) return false;
            net &= Mask(prefix);
            return true;
        }

        public static bool InCidr(uint ip, string cidr) => TryCidr(cidr, out var n, out var p) && Same(ip, n, p);

        /// <summary>RFC 1918 のプライベートアドレスか。</summary>
        public static bool IsPrivate(uint ip) => InCidr(ip, "10.0.0.0/8") || InCidr(ip, "172.16.0.0/12") || InCidr(ip, "192.168.0.0/16");
    }
}
