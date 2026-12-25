using System;
using System.Collections.Generic;
using System.Linq;
using PacketAdventure.Net;

namespace PacketAdventure.Content
{
    /// <summary>構築モードの「自動設定」：つなぎ方から、IPアドレス・ゲートウェイ・経路をまとめて決める。</summary>
    public static class AutoConfig
    {
        private static bool L3(DeviceSpec d) => d.IsHost || d.IsRouter;

        /// <summary>同じLAN（ルーターを越えずに届く範囲）に入る「機器とポート」の組を集める。</summary>
        public static List<List<(DeviceSpec dev, int port)>> Segments(NetworkSpec n)
        {
            var result = new List<List<(DeviceSpec, int)>>();
            var done = new HashSet<string>();
            foreach (var l in n.links)
            {
                if (l.cut || done.Contains(l.id)) continue;
                var seg = new List<(DeviceSpec, int)>();
                var todo = new Queue<LinkSpec>(); todo.Enqueue(l); done.Add(l.id);
                while (todo.Count > 0)
                {
                    var x = todo.Dequeue();
                    foreach (var (id, port) in new[] { (x.a, x.ap), (x.b, x.bp) })
                    {
                        var d = n.Device(id);
                        if (d == null) continue;
                        if (L3(d)) { seg.Add((d, port)); continue; }
                        foreach (var y in n.links) if (!y.cut && (y.a == id || y.b == id) && done.Add(y.id)) todo.Enqueue(y);
                    }
                }
                if (seg.Count > 0) result.Add(seg);
            }
            return result;
        }

        public static void Apply(NetworkSpec n)
        {
            foreach (var r in n.devices.Where(d => d.IsRouter)) { r.routes.Clear(); foreach (var p in r.ports) p.ip = ""; }
            var segs = Segments(n);
            var nets = new List<(string cidr, List<(DeviceSpec dev, int port)> routers)>();
            for (var i = 0; i < segs.Count; i++)
            {
                var prefix = "192.168." + (i + 1) + ".";
                var routers = segs[i].Where(x => x.dev.IsRouter).ToList();
                for (var k = 0; k < routers.Count; k++) { routers[k].dev.ports[routers[k].port].ip = prefix + (k + 1); routers[k].dev.ports[routers[k].port].prefix = 24; }
                var host = Math.Max(10, routers.Count + 1);
                foreach (var (d, port) in segs[i].Where(x => x.dev.IsHost))
                {
                    d.ports[port].ip = prefix + host++; d.ports[port].prefix = 24;
                    d.gateway = routers.Count > 0 ? prefix + "1" : "";
                }
                nets.Add((prefix + "0/24", routers));
            }
            var dns = n.devices.FirstOrDefault(d => d.dnsServer && d.Ip != "");
            if (dns != null) foreach (var d in n.devices.Where(d => d.IsHost)) d.dns = dns.Ip;

            // 各ルーターから幅優先で、すべてのネットワークへの最短の道を書く
            foreach (var r in n.devices.Where(d => d.IsRouter))
            {
                var via = new Dictionary<DeviceSpec, string> { [r] = "" };
                var known = new HashSet<string>(nets.Where(s => s.routers.Any(x => x.dev == r)).Select(s => s.cidr));
                var queue = new Queue<DeviceSpec>(); queue.Enqueue(r);
                while (queue.Count > 0)
                {
                    var cur = queue.Dequeue();
                    foreach (var s in nets.Where(s => s.routers.Any(x => x.dev == cur)))
                    {
                        if (known.Add(s.cidr)) r.routes.Add(new RouteSpec { dest = s.cidr, via = via[cur] });
                        foreach (var (next, port) in s.routers)
                        {
                            if (via.ContainsKey(next)) continue;
                            via[next] = cur == r ? next.ports[port].ip : via[cur];
                            queue.Enqueue(next);
                        }
                    }
                }
            }
        }

        /// <summary>全端末の組み合わせで ping を試す。届かなかった組を返す。</summary>
        public static List<string> CheckAll(NetworkSpec spec, out int total)
        {
            var bad = new List<string>(); total = 0;
            var hosts = spec.devices.Where(d => d.IsHost).ToList();
            foreach (var a in hosts)
                foreach (var b in hosts)
                {
                    if (a == b) continue;
                    total++;
                    if (b.Ip == "") { bad.Add(a.name + " → " + b.name + "：宛先にIPアドレスが無い"); continue; }
                    var n = new NetworkSystem(spec.Copy());
                    var c = CommSystem.Ping(n, n.Node(a.id), b.Ip);
                    n.RunToEnd();
                    if (!c.Ok) bad.Add(a.name + " → " + b.name + "：" + c.Result);
                }
            return bad;
        }
    }
}
