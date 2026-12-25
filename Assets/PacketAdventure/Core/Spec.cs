using System;
using System.Collections.Generic;

namespace PacketAdventure.Net
{
    public enum DeviceKind { Pc, Tablet, Server, Switch, Hub, Router, Firewall, AccessPoint, Gateway, Internet, Attacker }

    // ここにあるクラスは「機器の設定」。UnityのJsonUtilityでそのまま保存できるよう、公開フィールドだけで作る。
    [Serializable] public class PortSpec
    {
        public string name = "";
        public string ip = "";
        public int prefix = 24;
        public bool enabled = true;
        public int vlan = 1;
        public bool trunk;
    }
    [Serializable] public class RouteSpec { public string dest = "0.0.0.0/0"; public string via = ""; public int metric = 1; }
    [Serializable] public class RuleSpec
    {
        public bool allow = true;
        public string src = "any", dst = "any", proto = "any";
        public int port;
        public RuleSpec Copy() => (RuleSpec)MemberwiseClone();
        public override string ToString() => (allow ? "許可" : "拒否") + " " + src + " → " + dst + " " + proto + (port > 0 ? ":" + port : "");
    }
    [Serializable] public class StaticNatSpec { public string publicIp = "", privateIp = ""; }
    [Serializable] public class DnsRecord { public string name = "", ip = ""; }
    [Serializable] public class PageSpec { public string path = "/", body = ""; public int segments = 2; }
    [Serializable] public class DhcpSpec { public string start = "", end = "", gateway = "", dns = ""; public int prefix = 24; }

    [Serializable] public class DeviceSpec
    {
        public string id = "", name = "", area = "";
        public DeviceKind kind;
        public int num;
        public float x, z;
        public bool power = true;
        public List<PortSpec> ports = new List<PortSpec>();
        // 端末・サーバー
        public string gateway = "", dns = "";
        public bool dhcpClient;
        public bool http, https, dnsServer, dhcpServer, receiver;
        public string certName = "";
        public List<DnsRecord> zone = new List<DnsRecord>();
        public List<PageSpec> pages = new List<PageSpec>();
        public DhcpSpec dhcp = new DhcpSpec();
        public int tcpWindow = 3;
        // ルーター・ファイアウォール
        public List<RouteSpec> routes = new List<RouteSpec>();
        public List<RuleSpec> rules = new List<RuleSpec>();
        public bool nat;
        public int natPort;
        public List<StaticNatSpec> staticNat = new List<StaticNatSpec>();
        // アクセスポイント（電波の強さ 1〜3）
        public int radio = 2;

        public bool IsHost => kind == DeviceKind.Pc || kind == DeviceKind.Tablet || kind == DeviceKind.Server || kind == DeviceKind.Attacker;
        public bool IsRouter => kind == DeviceKind.Router || kind == DeviceKind.Firewall || kind == DeviceKind.Gateway || kind == DeviceKind.Internet;
        public bool IsBridge => kind == DeviceKind.Switch || kind == DeviceKind.Hub || kind == DeviceKind.AccessPoint;
        public float RadioRange => 7f + radio * 7f;
        public string Mac(int port) => "02:50:41:" + ((num >> 8) & 255).ToString("X2") + ":" + (num & 255).ToString("X2") + ":" + port.ToString("X2");
        public PortSpec Port(int i) => ports[i];
        public string Ip => ports.Count > 0 ? ports[0].ip : "";
    }

    [Serializable] public class LinkSpec
    {
        public string id = "", a = "", b = "";
        public int ap, bp;
        public bool cut, locked, wireless;
        public float delay = 10;       // ミリ秒
        public float loss;             // パーセント
        public float bandwidth = 100;  // Mbps
    }

    [Serializable] public class NetworkSpec
    {
        public List<DeviceSpec> devices = new List<DeviceSpec>();
        public List<LinkSpec> links = new List<LinkSpec>();
        public int nextNum = 1;

        public DeviceSpec Device(string id) => devices.Find(d => d.id == id);
        public LinkSpec Link(string id) => links.Find(l => l.id == id);
        public LinkSpec LinkBetween(string a, string b) => links.Find(l => (l.a == a && l.b == b) || (l.a == b && l.b == a));
        public LinkSpec LinkAt(string dev, int port) => links.Find(l => (l.a == dev && l.ap == port) || (l.b == dev && l.bp == port));

        public DeviceSpec Add(DeviceKind kind, string id, string name, int ports, float x = 0, float z = 0, string area = "")
        {
            var d = new DeviceSpec { id = id, name = name, kind = kind, num = nextNum++, x = x, z = z, area = area };
            var prefix = d.IsRouter ? "if" : d.IsHost ? "eth" : "";
            for (var i = 0; i < ports; i++) d.ports.Add(new PortSpec { name = d.IsBridge ? "ポート" + (i + 1) : prefix + i });
            devices.Add(d);
            return d;
        }

        /// <summary>空いているポート同士をつなぐ。空きが無ければ null。</summary>
        public LinkSpec Connect(string a, string b, int ap = -1, int bp = -1)
        {
            if (a == b) return null;
            var da = Device(a); var db = Device(b);
            if (da == null || db == null) return null;
            if (ap < 0) ap = FreePort(a);
            if (bp < 0) bp = FreePort(b);
            if (ap < 0 || bp < 0 || ap >= da.ports.Count || bp >= db.ports.Count) return null;
            if (LinkAt(a, ap) != null || LinkAt(b, bp) != null) return null;
            var wireless = (da.kind == DeviceKind.Tablet && db.kind == DeviceKind.AccessPoint) || (db.kind == DeviceKind.Tablet && da.kind == DeviceKind.AccessPoint);
            var l = new LinkSpec { id = a + ":" + ap + "-" + b + ":" + bp, a = a, ap = ap, b = b, bp = bp, wireless = wireless };
            links.Add(l);
            return l;
        }

        public int FreePort(string id)
        {
            var d = Device(id);
            if (d == null) return -1;
            for (var i = 0; i < d.ports.Count; i++) if (LinkAt(id, i) == null) return i;
            return -1;
        }

        public void Remove(string id)
        {
            devices.RemoveAll(d => d.id == id);
            links.RemoveAll(l => l.a == id || l.b == id);
        }

        public NetworkSpec Copy()
        {
            var n = new NetworkSpec { nextNum = nextNum };
            foreach (var d in devices) n.devices.Add(CopyDevice(d));
            foreach (var l in links)
                n.links.Add(new LinkSpec { id = l.id, a = l.a, ap = l.ap, b = l.b, bp = l.bp, cut = l.cut, locked = l.locked, wireless = l.wireless, delay = l.delay, loss = l.loss, bandwidth = l.bandwidth });
            return n;
        }

        public static DeviceSpec CopyDevice(DeviceSpec d)
        {
            var c = new DeviceSpec
            {
                id = d.id, name = d.name, area = d.area, kind = d.kind, num = d.num, x = d.x, z = d.z, power = d.power, gateway = d.gateway, dns = d.dns,
                dhcpClient = d.dhcpClient, http = d.http, https = d.https, dnsServer = d.dnsServer, dhcpServer = d.dhcpServer, receiver = d.receiver,
                certName = d.certName, tcpWindow = d.tcpWindow, nat = d.nat, natPort = d.natPort, radio = d.radio,
                dhcp = new DhcpSpec { start = d.dhcp.start, end = d.dhcp.end, gateway = d.dhcp.gateway, dns = d.dhcp.dns, prefix = d.dhcp.prefix }
            };
            foreach (var p in d.ports) c.ports.Add(new PortSpec { name = p.name, ip = p.ip, prefix = p.prefix, enabled = p.enabled, vlan = p.vlan, trunk = p.trunk });
            foreach (var r in d.routes) c.routes.Add(new RouteSpec { dest = r.dest, via = r.via, metric = r.metric });
            foreach (var r in d.rules) c.rules.Add(r.Copy());
            foreach (var r in d.zone) c.zone.Add(new DnsRecord { name = r.name, ip = r.ip });
            foreach (var r in d.pages) c.pages.Add(new PageSpec { path = r.path, body = r.body, segments = r.segments });
            foreach (var r in d.staticNat) c.staticNat.Add(new StaticNatSpec { publicIp = r.publicIp, privateIp = r.privateIp });
            return c;
        }
    }
}
