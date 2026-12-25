using System.Collections.Generic;
using System.Linq;
using PacketAdventure.Net;

namespace PacketAdventure.Content
{
    public sealed class Area
    {
        public string Id, Name, Theme, About;
        public float X, Z;
        public int Color;           // 0xRRGGBB
        public string[] Next;       // 橋でつながる地区
    }

    /// <summary>都市の地区と、都市全体で1つにつながったネットワークの構成。</summary>
    public static class City
    {
        public const float Spacing = 84f, HalfSize = 32f;

        public static readonly Area[] Areas =
        {
            new Area { Id = "plaza", Name = "中央広場", Theme = "ネットワーク基礎", X = 0, Z = 0, Color = 0x35D6FF, Next = new[] { "connect", "server", "defense", "manage" },
                About = "PCや端末が集まる都市の玄関口。ここからすべての通信が始まる。" },
            new Area { Id = "connect", Name = "接続地区", Theme = "LAN・MACアドレス", X = 1, Z = 0, Color = 0x4DFFA6, Next = new[] { "plaza", "routing" },
                About = "スイッチ・ハブ・アクセスポイントが端末を1つのLANにまとめる地区。" },
            new Area { Id = "routing", Name = "通信地区", Theme = "IPアドレス・ルーティング", X = 1, Z = 1, Color = 0xFFC24D, Next = new[] { "connect", "server" },
                About = "4基のルーター塔が、地区と地区の間の道を決めている。" },
            new Area { Id = "server", Name = "サーバー地区", Theme = "DNS・DHCP・HTTP・HTTPS", X = 0, Z = 1, Color = 0xB48CFF, Next = new[] { "routing", "research", "plaza" },
                About = "DNS・DHCP・Web などのサーバーが並ぶ地区。" },
            new Area { Id = "research", Name = "通信研究地区", Theme = "TCP・UDP・OSI参照モデル", X = -1, Z = 1, Color = 0xFF7AC6, Next = new[] { "server", "defense" },
                About = "雑音の多い実験回線を使い、確実に届ける方法を研究している。" },
            new Area { Id = "defense", Name = "防衛地区", Theme = "ネットワークセキュリティ", X = -1, Z = 0, Color = 0xFF5B5B, Next = new[] { "research", "external", "plaza" },
                About = "都市の内と外の境目。ファイアウォールが通信を1つずつ調べる。" },
            new Area { Id = "external", Name = "外部ネットワーク地区", Theme = "WAN・NAT・インターネット", X = -1, Z = -1, Color = 0x5C8CFF, Next = new[] { "defense", "manage" },
                About = "都市の外、インターネットへつながる港。" },
            new Area { Id = "manage", Name = "管理地区", Theme = "VLAN・ネットワーク全体の管理", X = 0, Z = -1, Color = 0xF4F7FF, Next = new[] { "external", "plaza" },
                About = "都市のネットワーク全体を見守る管理センター。" },
        };

        public static Area Area(string id) => Areas.First(a => a.Id == id);
        public static readonly string[] MainOrder = { "plaza", "connect", "routing", "server", "research", "defense", "external", "manage" };

        private static DeviceSpec Dev(NetworkSpec n, string area, DeviceKind kind, string id, string name, float x, float z, int ports)
        {
            var a = Area(area);
            return n.Add(kind, id, name, ports, a.X * Spacing + x, a.Z * Spacing + z, area);
        }

        private static DeviceSpec Host(NetworkSpec n, string area, DeviceKind kind, string id, string name, float x, float z, string ip, string gw, int prefix = 24)
        {
            var d = Dev(n, area, kind, id, name, x, z, 1);
            d.ports[0].ip = ip; d.ports[0].prefix = prefix; d.gateway = gw; d.dns = ip == "" ? "" : "192.168.4.53";
            return d;
        }

        public static void PortIp(DeviceSpec d, int port, string cidr)
        {
            var s = cidr.Split('/');
            d.ports[port].ip = s[0]; d.ports[port].prefix = int.Parse(s[1]);
        }

        private static DeviceSpec Router(NetworkSpec n, string area, DeviceKind kind, string id, string name, float x, float z, params string[] ifs)
        {
            var d = Dev(n, area, kind, id, name, x, z, ifs.Length);
            for (var i = 0; i < ifs.Length; i++) PortIp(d, i, ifs[i]);
            return d;
        }

        public static void Route(DeviceSpec d, string dest, string via, int metric = 1) => d.routes.Add(new RouteSpec { dest = dest, via = via, metric = metric });
        private static PageSpec Page(string path, string body, int seg = 2) => new PageSpec { path = path, body = body, segments = seg };

        /// <summary>すべて正常に動いている状態の都市。</summary>
        public static NetworkSpec Healthy()
        {
            var n = new NetworkSpec();
            const string gw1 = "192.168.1.1", gw2 = "192.168.2.1", gw4 = "192.168.4.1";

            // 中央広場
            Host(n, "plaza", DeviceKind.Pc, "pc-a", "PC-A", -20, 12, "192.168.1.10", gw1);
            Host(n, "plaza", DeviceKind.Pc, "pc-b", "PC-B", -22, -3, "192.168.1.11", gw1);
            Host(n, "plaza", DeviceKind.Pc, "pc-g", "案内端末", -18, -19, "192.168.1.12", gw1);
            Dev(n, "plaza", DeviceKind.Switch, "sw1", "スイッチ SW-1", -6, 8, 6);
            var r1 = Router(n, "plaza", DeviceKind.Router, "r1", "ルーター R1", 10, 10, "192.168.1.1/24", "192.168.10.1/24", "10.0.1.1/30", "10.0.10.1/30");
            var data = Host(n, "plaza", DeviceKind.Server, "data", "データ保管サーバー", 22, 20, "192.168.10.5", "192.168.10.1");
            data.http = data.receiver = true;
            data.pages.Add(Page("/", "ようこそ、データ保管庫へ。都市の記録はすべてここに届く。"));
            n.Connect("pc-a", "sw1"); n.Connect("pc-b", "sw1"); n.Connect("pc-g", "sw1"); n.Connect("sw1", "r1", 5, 0); n.Connect("r1", "data", 1, 0);
            Route(r1, "192.168.20.0/23", "10.0.10.2"); Route(r1, "0.0.0.0/0", "10.0.1.2");

            // 接続地区
            Host(n, "connect", DeviceKind.Pc, "pc-c", "PC-C", -22, 16, "192.168.2.11", gw2);
            Host(n, "connect", DeviceKind.Pc, "pc-d", "PC-D", -23, 2, "192.168.2.12", gw2);
            Host(n, "connect", DeviceKind.Pc, "pc-e", "PC-E", 8, -24, "192.168.2.13", gw2);
            Dev(n, "connect", DeviceKind.Switch, "sw-c1", "スイッチ SW-C1", -8, 8, 6);
            Dev(n, "connect", DeviceKind.Switch, "sw-c2", "スイッチ SW-C2", 8, -10, 6);
            Dev(n, "connect", DeviceKind.Hub, "hub", "ハブ H-1", 21, -4, 4);
            Host(n, "connect", DeviceKind.Pc, "pc-h1", "PC-H1", 27, 8, "192.168.2.21", gw2);
            Host(n, "connect", DeviceKind.Pc, "pc-h2", "PC-H2", 28, -9, "192.168.2.22", gw2);
            Host(n, "connect", DeviceKind.Pc, "pc-h3", "PC-H3", 22, -21, "192.168.2.23", gw2);
            Dev(n, "connect", DeviceKind.AccessPoint, "ap", "アクセスポイント AP-1", -8, -14, 4);
            Host(n, "connect", DeviceKind.Tablet, "tablet", "巡回タブレット", -26, -24, "192.168.2.31", gw2);
            var rc = Router(n, "connect", DeviceKind.Router, "rc", "ルーター RC", 9, 18, "192.168.2.1/24", "10.0.2.1/30");
            n.Connect("pc-c", "sw-c1", 0, 0); n.Connect("pc-d", "sw-c1", 0, 1); n.Connect("sw-c1", "sw-c2", 4, 0); n.Connect("sw-c1", "rc", 5, 0);
            n.Connect("sw-c2", "pc-e", 1, 0); n.Connect("sw-c2", "hub", 2, 0); n.Connect("hub", "pc-h1", 1, 0); n.Connect("hub", "pc-h2", 2, 0); n.Connect("hub", "pc-h3", 3, 0);
            n.Connect("sw-c1", "ap", 3, 0); n.Connect("tablet", "ap", 0, 1);
            Route(rc, "0.0.0.0/0", "10.0.2.2");

            // 通信地区（ひし形に並ぶ4基のルーター）
            var r2 = Router(n, "routing", DeviceKind.Router, "r2", "ルーター R2", 16, -14, "10.0.1.2/30", "10.0.2.2/30", "10.0.3.1/30", "10.0.4.1/30", "192.168.3.1/24");
            var r3 = Router(n, "routing", DeviceKind.Router, "r3", "ルーター R3", 14, 16, "10.0.3.2/30", "10.0.5.1/30");
            var r4 = Router(n, "routing", DeviceKind.Router, "r4", "ルーター R4", -14, -16, "10.0.4.2/30", "10.0.6.1/30");
            var r5 = Router(n, "routing", DeviceKind.Router, "r5", "ルーター R5", -17, 14, "10.0.5.2/30", "10.0.6.2/30", "192.168.4.1/24", "10.0.7.1/30");
            Host(n, "routing", DeviceKind.Pc, "pc-r", "観測端末 PC-R", 25, -25, "192.168.3.10", "192.168.3.1");
            n.Connect("r1", "r2", 2, 0); n.Connect("rc", "r2", 1, 1); n.Connect("r2", "r3", 2, 0); n.Connect("r2", "r4", 3, 0); n.Connect("r2", "pc-r", 4, 0);
            n.Connect("r3", "r5", 1, 0); n.Connect("r4", "r5", 1, 1);
            Route(r2, "192.168.1.0/24", "10.0.1.1"); Route(r2, "192.168.10.0/24", "10.0.1.1"); Route(r2, "192.168.20.0/23", "10.0.1.1"); Route(r2, "192.168.2.0/24", "10.0.2.1");
            Route(r2, "192.168.4.0/22", "10.0.3.2"); Route(r2, "0.0.0.0/0", "10.0.3.2");
            Route(r3, "192.168.0.0/16", "10.0.3.1"); Route(r3, "192.168.4.0/22", "10.0.5.2"); Route(r3, "192.168.8.0/24", "10.0.5.2"); Route(r3, "0.0.0.0/0", "10.0.5.2");
            Route(r4, "192.168.0.0/16", "10.0.4.1"); Route(r4, "192.168.4.0/22", "10.0.6.2"); Route(r4, "192.168.8.0/24", "10.0.6.2"); Route(r4, "0.0.0.0/0", "10.0.6.2");
            Route(r5, "192.168.0.0/16", "10.0.5.1"); Route(r5, "192.168.5.0/24", "10.0.7.2"); Route(r5, "192.168.6.0/23", "10.0.7.2"); Route(r5, "192.168.8.0/24", "10.0.7.2"); Route(r5, "0.0.0.0/0", "10.0.7.2");

            // サーバー地区
            Dev(n, "server", DeviceKind.Switch, "sw-s", "スイッチ SW-S", 6, 2, 8);
            var dns = Host(n, "server", DeviceKind.Server, "dns", "DNSサーバー", -8, 20, "192.168.4.53", gw4);
            dns.dnsServer = true;
            void Name(string name, string ip) => dns.zone.Add(new DnsRecord { name = name, ip = ip });
            Name("www.city.net", "192.168.4.80"); Name("data.city.net", "192.168.10.5"); Name("portal.city.net", "192.168.7.80"); Name("lab.city.net", "192.168.6.10"); Name("www.world.example", "198.51.100.80");
            var web = Host(n, "server", DeviceKind.Server, "web", "Webサーバー", -20, 5, "192.168.4.80", gw4);
            web.http = web.https = true; web.certName = "www.city.net";
            web.pages.Add(Page("/", "未来都市 公式ページ：本日の通信量は正常です。", 3)); web.pages.Add(Page("/map", "都市の地図：8つの地区は橋と光の道でつながっている。", 4));
            var dhcp = Host(n, "server", DeviceKind.Server, "dhcp", "DHCPサーバー", -8, -20, "192.168.4.67", gw4);
            dhcp.dhcpServer = true; dhcp.dhcp = new DhcpSpec { start = "192.168.4.100", end = "192.168.4.120", gateway = gw4, dns = "192.168.4.53", prefix = 24 };
            Host(n, "server", DeviceKind.Pc, "pc-s", "運用端末 PC-S", 20, -14, "192.168.4.10", gw4);
            var pn = Host(n, "server", DeviceKind.Pc, "pc-n", "新入り端末 PC-N", -22, -14, "", "");
            pn.dhcpClient = true;
            n.Connect("sw-s", "r5", 7, 2); n.Connect("sw-s", "dns"); n.Connect("sw-s", "web"); n.Connect("sw-s", "dhcp"); n.Connect("sw-s", "pc-s"); n.Connect("sw-s", "pc-n");

            // 通信研究地区
            var r6 = Router(n, "research", DeviceKind.Router, "r6", "ルーター R6", 14, 4, "10.0.7.2/30", "192.168.5.1/24", "192.168.6.1/24", "10.0.8.1/30");
            Host(n, "research", DeviceKind.Pc, "lab-a", "実験端末 LAB-A", 16, 22, "192.168.5.10", "192.168.5.1");
            var lab = Host(n, "research", DeviceKind.Server, "lab-b", "受信施設 LAB-B", -20, 10, "192.168.6.10", "192.168.6.1");
            lab.receiver = lab.http = true; lab.pages.Add(Page("/", "通信研究所：届かなかったものにこそ、研究の種がある。"));
            n.Connect("r5", "r6", 3, 0); n.Connect("r6", "lab-a", 1, 0);
            n.Connect("r6", "lab-b", 2, 0).loss = 20;
            Route(r6, "192.168.0.0/16", "10.0.7.1"); Route(r6, "192.168.7.0/24", "10.0.8.2"); Route(r6, "192.168.8.0/24", "10.0.8.2"); Route(r6, "0.0.0.0/0", "10.0.8.2");

            // 防衛地区
            var fw = Router(n, "defense", DeviceKind.Firewall, "fw", "ファイアウォール FW", 0, 14, "10.0.8.2/30", "192.168.7.1/24", "10.0.9.1/30", "192.168.8.1/24");
            var portal = Host(n, "defense", DeviceKind.Server, "portal", "公開サーバー PORTAL", -21, 0, "192.168.7.80", "192.168.7.1");
            portal.http = portal.https = true; portal.certName = "portal.city.net"; portal.pages.Add(Page("/", "市民と旅行者のための窓口です。どなたでもどうぞ。"));
            Host(n, "defense", DeviceKind.Pc, "sec", "監視端末 SEC", 20, -4, "192.168.8.10", "192.168.8.1");
            n.Connect("r6", "fw", 3, 0); n.Connect("fw", "portal", 1, 0); n.Connect("fw", "sec", 3, 0);
            fw.rules.Add(new RuleSpec { allow = true, src = "192.168.0.0/16" });
            fw.rules.Add(new RuleSpec { allow = true, dst = "192.168.7.80", proto = "tcp", port = 80 });
            fw.rules.Add(new RuleSpec { allow = true, dst = "192.168.7.80", proto = "tcp", port = 443 });
            Route(fw, "192.168.0.0/16", "10.0.8.1"); Route(fw, "0.0.0.0/0", "10.0.9.2");

            // 外部ネットワーク地区（アドレスは文書用に予約された範囲）
            var gw = Router(n, "external", DeviceKind.Gateway, "gw", "ゲートウェイ GW", 12, 16, "10.0.9.2/30", "203.0.113.2/30");
            gw.nat = true; gw.natPort = 1; gw.staticNat.Add(new StaticNatSpec { publicIp = "203.0.113.17", privateIp = "192.168.7.80" });
            var isp = Router(n, "external", DeviceKind.Internet, "isp", "インターネット接続局 ISP", -6, 2, "203.0.113.1/30", "198.51.100.1/24");
            Dev(n, "external", DeviceKind.Switch, "sw-x", "国際交換スイッチ", -16, -10, 5);
            var world = Host(n, "external", DeviceKind.Server, "world", "世界のWebサーバー", -25, -22, "198.51.100.80", "198.51.100.1");
            world.http = world.https = true; world.certName = "www.world.example"; world.pages.Add(Page("/", "Hello from the outside world! 世界へようこそ。", 3));
            Host(n, "external", DeviceKind.Pc, "guest", "旅行者の端末", 0, -23, "198.51.100.20", "198.51.100.1").dns = "";
            Host(n, "external", DeviceKind.Attacker, "attacker", "正体不明の端末", -27, 4, "198.51.100.66", "198.51.100.1").dns = "";
            n.Connect("fw", "gw", 2, 0); n.Connect("gw", "isp", 1, 0); n.Connect("isp", "sw-x", 1, 4); n.Connect("sw-x", "world", 0, 0); n.Connect("sw-x", "guest", 1, 0); n.Connect("sw-x", "attacker", 2, 0);
            Route(gw, "192.168.0.0/16", "10.0.9.1"); Route(gw, "0.0.0.0/0", "203.0.113.1");
            Route(isp, "203.0.113.16/28", "203.0.113.2");

            // 管理地区（2つのVLAN）
            var rm = Router(n, "manage", DeviceKind.Router, "rm", "ルーター RM", 0, 20, "10.0.10.2/30", "192.168.20.1/24", "192.168.21.1/24");
            var m1 = Dev(n, "manage", DeviceKind.Switch, "sw-m1", "スイッチ SW-M1", -10, 4, 6);
            var m2 = Dev(n, "manage", DeviceKind.Switch, "sw-m2", "スイッチ SW-M2", 11, 4, 6);
            Host(n, "manage", DeviceKind.Pc, "adm1", "管理部 ADM-1", -24, 12, "192.168.20.10", "192.168.20.1");
            Host(n, "manage", DeviceKind.Pc, "adm2", "管理部 ADM-2", 25, 12, "192.168.20.11", "192.168.20.1");
            Host(n, "manage", DeviceKind.Pc, "dev1", "開発部 DEV-1", -22, -12, "192.168.21.10", "192.168.21.1");
            Host(n, "manage", DeviceKind.Pc, "dev2", "開発部 DEV-2", 23, -12, "192.168.21.11", "192.168.21.1");
            n.Connect("r1", "rm", 3, 0); n.Connect("rm", "sw-m1", 1, 4); n.Connect("rm", "sw-m1", 2, 5); n.Connect("sw-m1", "sw-m2", 3, 3);
            n.Connect("adm1", "sw-m1", 0, 0); n.Connect("dev1", "sw-m1", 0, 1); n.Connect("adm2", "sw-m2", 0, 0); n.Connect("dev2", "sw-m2", 0, 1);
            m1.ports[0].vlan = m2.ports[0].vlan = m1.ports[4].vlan = 10;
            m1.ports[1].vlan = m2.ports[1].vlan = m1.ports[5].vlan = 20;
            m1.ports[3].trunk = m2.ports[3].trunk = true;
            Route(rm, "0.0.0.0/0", "10.0.10.1");
            return n;
        }
    }

    /// <summary>実験モードで読み込める、条件を変えて試すためのネットワーク。</summary>
    public static class Presets
    {
        public sealed class Preset { public string Id, Name, Try; public System.Func<NetworkSpec> Make; }

        private static DeviceSpec H(NetworkSpec n, DeviceKind k, string id, string name, float x, float z, string ip, string gw)
        {
            var d = n.Add(k, id, name, 1, x, z);
            d.ports[0].ip = ip; d.gateway = gw;
            if (k == DeviceKind.Server) { d.http = d.receiver = true; d.pages.Add(new PageSpec { path = "/", body = "実験サーバーの応答です。", segments = 2 }); }
            return d;
        }
        private static DeviceSpec R(NetworkSpec n, DeviceKind k, string id, float x, float z, params string[] ifs)
        {
            var d = n.Add(k, id, id, ifs.Length, x, z);
            for (var i = 0; i < ifs.Length; i++) City.PortIp(d, i, ifs[i]);
            return d;
        }

        private static NetworkSpec TwoLans()
        {
            var n = new NetworkSpec();
            H(n, DeviceKind.Pc, "PC-1", "PC-1", -18, 6, "192.168.1.10", "192.168.1.1"); H(n, DeviceKind.Pc, "PC-2", "PC-2", -18, -6, "192.168.1.11", "192.168.1.1");
            n.Add(DeviceKind.Switch, "SW-1", "SW-1", 6, -9, 0);
            R(n, DeviceKind.Router, "R1", 0, 0, "192.168.1.1/24", "192.168.2.1/24");
            n.Add(DeviceKind.Switch, "SW-2", "SW-2", 6, 9, 0);
            H(n, DeviceKind.Server, "SV-1", "SV-1", 18, 6, "192.168.2.80", "192.168.2.1"); H(n, DeviceKind.Pc, "PC-3", "PC-3", 18, -6, "192.168.2.10", "192.168.2.1");
            n.Connect("PC-1", "SW-1"); n.Connect("PC-2", "SW-1"); n.Connect("SW-1", "R1", 5, 0); n.Connect("R1", "SW-2", 1, 5); n.Connect("SW-2", "SV-1"); n.Connect("SW-2", "PC-3");
            return n;
        }

        private static NetworkSpec Detour()
        {
            var n = new NetworkSpec();
            H(n, DeviceKind.Pc, "PC-1", "PC-1", -21, 0, "192.168.1.10", "192.168.1.1");
            var a = R(n, DeviceKind.Router, "R1", -12, 0, "192.168.1.1/24", "10.0.1.1/30", "10.0.2.1/30");
            var b = R(n, DeviceKind.Router, "R2", 0, 9, "10.0.1.2/30", "10.0.3.1/30");
            var c = R(n, DeviceKind.Router, "R3", 0, -9, "10.0.2.2/30", "10.0.4.1/30");
            var d = R(n, DeviceKind.Router, "R4", 12, 0, "10.0.3.2/30", "10.0.4.2/30", "192.168.2.1/24");
            H(n, DeviceKind.Server, "SV-1", "SV-1", 21, 0, "192.168.2.80", "192.168.2.1");
            n.Connect("PC-1", "R1", 0, 0); n.Connect("R1", "R2", 1, 0); n.Connect("R1", "R3", 2, 0); n.Connect("R2", "R4", 1, 0); n.Connect("R3", "R4", 1, 1); n.Connect("R4", "SV-1", 2, 0);
            City.Route(a, "192.168.2.0/24", "10.0.1.2", 1); City.Route(a, "192.168.2.0/24", "10.0.2.2", 5);
            City.Route(d, "192.168.1.0/24", "10.0.3.1", 1); City.Route(d, "192.168.1.0/24", "10.0.4.1", 5);
            City.Route(b, "192.168.2.0/24", "10.0.3.2"); City.Route(b, "192.168.1.0/24", "10.0.1.1");
            City.Route(c, "192.168.2.0/24", "10.0.4.2"); City.Route(c, "192.168.1.0/24", "10.0.2.1");
            return n;
        }

        private static NetworkSpec Line(float loss, float bandwidth, float delay)
        {
            var n = new NetworkSpec();
            H(n, DeviceKind.Pc, "PC-1", "PC-1", -16, 0, "192.168.1.10", "192.168.1.1");
            R(n, DeviceKind.Router, "R1", 0, 0, "192.168.1.1/24", "192.168.2.1/24");
            H(n, DeviceKind.Server, "SV-1", "SV-1", 16, 0, "192.168.2.80", "192.168.2.1");
            n.Connect("PC-1", "R1", 0, 0);
            var l = n.Connect("R1", "SV-1", 1, 0);
            l.loss = loss; l.bandwidth = bandwidth; l.delay = delay;
            return n;
        }

        private static NetworkSpec Guard()
        {
            var n = new NetworkSpec();
            H(n, DeviceKind.Pc, "社員", "社員PC", -16, 7, "192.168.1.10", "192.168.1.1");
            H(n, DeviceKind.Attacker, "不審", "不審な端末", -16, -7, "192.168.3.66", "192.168.3.1");
            var f = R(n, DeviceKind.Firewall, "FW", 0, 0, "192.168.1.1/24", "192.168.3.1/24", "192.168.2.1/24");
            H(n, DeviceKind.Server, "SV-1", "SV-1", 16, 0, "192.168.2.80", "192.168.2.1");
            n.Connect("社員", "FW", 0, 0); n.Connect("不審", "FW", 0, 1); n.Connect("FW", "SV-1", 2, 0);
            f.rules.Add(new RuleSpec { allow = false, src = "192.168.3.0/24" }); f.rules.Add(new RuleSpec());
            return n;
        }

        private static NetworkSpec Vlans()
        {
            var n = new NetworkSpec();
            var a = n.Add(DeviceKind.Switch, "SW-1", "SW-1", 4, -8, 0); var b = n.Add(DeviceKind.Switch, "SW-2", "SW-2", 4, 8, 0);
            H(n, DeviceKind.Pc, "営業1", "営業1", -18, 7, "192.168.1.10", ""); H(n, DeviceKind.Pc, "開発1", "開発1", -18, -7, "192.168.1.20", "");
            H(n, DeviceKind.Pc, "営業2", "営業2", 18, 7, "192.168.1.11", ""); H(n, DeviceKind.Pc, "開発2", "開発2", 18, -7, "192.168.1.21", "");
            n.Connect("営業1", "SW-1", 0, 0); n.Connect("開発1", "SW-1", 0, 1); n.Connect("営業2", "SW-2", 0, 0); n.Connect("開発2", "SW-2", 0, 1); n.Connect("SW-1", "SW-2", 3, 3);
            a.ports[0].vlan = b.ports[0].vlan = 10; a.ports[1].vlan = b.ports[1].vlan = 20; a.ports[3].trunk = b.ports[3].trunk = true;
            return n;
        }

        private static NetworkSpec Loop()
        {
            var n = new NetworkSpec();
            n.Add(DeviceKind.Switch, "SW-1", "SW-1", 4, -8, 6); n.Add(DeviceKind.Switch, "SW-2", "SW-2", 4, 8, 6); n.Add(DeviceKind.Switch, "SW-3", "SW-3", 4, 0, -8);
            H(n, DeviceKind.Pc, "PC-1", "PC-1", -18, 6, "192.168.1.10", ""); H(n, DeviceKind.Pc, "PC-2", "PC-2", 18, 6, "192.168.1.11", "");
            n.Connect("PC-1", "SW-1"); n.Connect("PC-2", "SW-2"); n.Connect("SW-1", "SW-2"); n.Connect("SW-2", "SW-3"); n.Connect("SW-3", "SW-1");
            return n;
        }

        private static NetworkSpec Services()
        {
            var n = new NetworkSpec();
            n.Add(DeviceKind.Switch, "SW-1", "SW-1", 8, 0, 0);
            var pc = H(n, DeviceKind.Pc, "PC-1", "PC-1", -16, 0, "", ""); pc.dhcpClient = true;
            var dh = H(n, DeviceKind.Server, "DHCP", "DHCP", 0, 12, "192.168.1.67", ""); dh.http = dh.receiver = false; dh.dhcpServer = true;
            dh.dhcp = new DhcpSpec { start = "192.168.1.100", end = "192.168.1.110", dns = "192.168.1.53", prefix = 24 };
            var dn = H(n, DeviceKind.Server, "DNS", "DNS", 14, 8, "192.168.1.53", ""); dn.http = dn.receiver = false; dn.dnsServer = true;
            dn.zone.Add(new DnsRecord { name = "www.lab.test", ip = "192.168.1.80" });
            var w = H(n, DeviceKind.Server, "WEB", "WEB", 14, -8, "192.168.1.80", ""); w.https = true; w.certName = "www.lab.test";
            foreach (var id in new[] { "PC-1", "DHCP", "DNS", "WEB" }) n.Connect(id, "SW-1");
            return n;
        }

        public static readonly Preset[] All =
        {
            new Preset { Id = "two", Name = "2つのLANとルーター", Make = TwoLans, Try = "PC-1 から PC-2（192.168.1.11）と SV-1（192.168.2.80）へ ping を送り、TTL の違いを比べる。次に PC-1 のデフォルトゲートウェイを消し、どちらに届かなくなるかを確かめる。" },
            new Preset { Id = "detour", Name = "う回路", Make = Detour, Try = "R1 と R2 の間のケーブルを切り、PC-1 から SV-1（192.168.2.80）へ ping を送る。行きは予備の経路に切り替わる。返事も戻るように、R4 の経路を直す。" },
            new Preset { Id = "loss", Name = "雑音の多い回線", Make = () => Line(25, 100, 20), Try = "UDP と TCP で SV-1（192.168.2.80）へ20個ずつ送り、届いた数と時間を比べる。ケーブルを押すと、損失率を変えられる。" },
            new Preset { Id = "narrow", Name = "細い回線と混雑", Make = () => Line(0, 1, 20), Try = "UDP で SV-1（192.168.2.80）へ50個送ると、送信待ちの列があふれて一部が捨てられる。帯域を 100Mbps に広げ、届く数の違いを比べる。" },
            new Preset { Id = "guard", Name = "ファイアウォール", Make = Guard, Try = "ファイアウォールのルールの順番を入れ替え、不審な端末から SV-1 のページ（http://192.168.2.80/）を開けるかを比べる。" },
            new Preset { Id = "vlan", Name = "VLANで分ける", Make = Vlans, Try = "営業1 から、同じ VLAN の営業2（192.168.1.11）と、違う VLAN の開発1（192.168.1.20）へ ping を送り、結果を比べる。" },
            new Preset { Id = "loop", Name = "輪になったスイッチ", Make = Loop, Try = "PC-1 から PC-2（192.168.1.11）へ ping を送り、同じフレームが回り続ける様子を見る。ケーブルを1本切ると直る。実際の機器は、STP という仕組みで防ぐ。" },
            new Preset { Id = "services", Name = "DHCP・DNS・Web", Make = Services, Try = "PC-1 で「アドレスをもらう(DHCP)」を実行する。次に http://www.lab.test/ と https://www.lab.test/ を開き、データの中身が読めるかを比べる。" },
        };
    }
}
