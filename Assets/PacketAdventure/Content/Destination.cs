using System;
using System.Linq;
using PacketAdventure.Net;

namespace PacketAdventure.Content
{
    /// <summary>宛先（IPアドレス・名前・URL）が、どの機器のどこにあるものかを調べて文にする。</summary>
    public static class Destination
    {
        private static NetworkSpec design;
        private static NetworkSpec Design => design ??= City.Healthy();

        /// <summary>URL から http:// やパスを取り除き、宛先だけにする。</summary>
        public static string HostPart(string target)
        {
            var s = (target ?? "").Trim();
            var i = s.IndexOf("://", StringComparison.Ordinal); if (i >= 0) s = s.Substring(i + 3);
            i = s.IndexOf('/'); if (i >= 0) s = s.Substring(0, i);
            i = s.IndexOf(':'); if (i >= 0) s = s.Substring(0, i);
            return s.TrimEnd('.');
        }

        /// <summary>都市では本来の構成から探す（障害で設定が変わっていても、目的の機器がわかるように）。</summary>
        public static DeviceSpec Find(NetworkSpec now, string target, bool city) => (city ? Look(Design, target) : null) ?? Look(now, target);

        private static DeviceSpec Look(NetworkSpec n, string target)
        {
            var host = HostPart(target);
            if (!Ip.TryParse(host, out var ip))
            {
                var z = n.devices.Where(d => d.dnsServer).SelectMany(d => d.zone).FirstOrDefault(x => string.Equals(x.name, host, StringComparison.OrdinalIgnoreCase));
                if (z == null || !Ip.TryParse(z.ip, out ip)) return null;
            }
            foreach (var s in n.devices.SelectMany(d => d.staticNat)) if (Ip.TryParse(s.publicIp, out var pub) && pub == ip && Ip.TryParse(s.privateIp, out var pri)) { ip = pri; break; }
            return n.devices.FirstOrDefault(d => d.ports.Any(p => Ip.TryParse(p.ip, out var x) && x == ip));
        }

        /// <summary>例：中央広場の北西</summary>
        public static string Place(DeviceSpec d)
        {
            if (d == null || !City.Areas.Any(a => a.Id == d.area)) return "";
            var a = City.Area(d.area); float x = d.x - a.X * City.Spacing, z = d.z - a.Z * City.Spacing;
            return a.Name + "の" + (x * x + z * z < 64 ? "中央" : Compass((float)(Math.Atan2(x, z) * 180 / Math.PI)));
        }

        /// <summary>北を0度、東を90度とした向きの名前。</summary>
        public static string Compass(float degrees) => new[] { "北", "北東", "東", "南東", "南", "南西", "西", "北西" }[((int)Math.Round(degrees / 45f) % 8 + 8) % 8];

        /// <summary>例：PC-B（192.168.1.11）</summary>
        public static string Name(NetworkSpec now, string target, bool city)
        {
            var d = Find(now, target, city);
            return d == null ? target : d.name + "（" + target + "）";
        }
    }
}
