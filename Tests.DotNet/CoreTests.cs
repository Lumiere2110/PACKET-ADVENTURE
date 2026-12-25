using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PacketAdventure.Content;
using PacketAdventure.Net;

namespace PacketAdventure.Tests
{
    public class CoreTests
    {
        private static NetworkSystem Healthy() => new NetworkSystem(City.Healthy());
        private static Comm Run(NetworkSystem n, Comm c) { n.RunToEnd(); return c; }
        private static string Dump(Comm c) => c.Result + "\n" + string.Join("\n", c.Records.Select(r => $"{r.Time:0} {r.NodeName}[{r.Verdict}] {string.Join(" / ", r.Actions)}"));

        [TestCase("0.0.0.0/0", "8.8.8.8", true)]
        [TestCase("192.168.4.0/22", "192.168.7.255", true)]
        [TestCase("192.168.4.0/22", "192.168.8.0", false)]
        [TestCase("any", "1.2.3.4", true)]
        [TestCase("10.0.0.1", "10.0.0.1", true)]
        public void Cidr(string cidr, string ip, bool expected) => Assert.That(Ip.InCidr(Ip.Parse(ip), cidr), Is.EqualTo(expected));

        [Test] public void BadAddresses() { foreach (var s in new[] { "", "1.2.3", "256.1.1.1", "a.b.c.d", "1.2.3.4.5", "-1.2.3.4", null }) Assert.That(Ip.TryParse(s, out _), Is.False, s); }

        [Test] public void EveryCityHostReachesEveryOther()
        {
            var hosts = City.Healthy().devices.Where(d => d.IsHost && d.ports[0].ip != "").ToList();
            foreach (var a in hosts.Where(h => !h.ports[0].ip.StartsWith("198.")))
                foreach (var b in hosts.Where(h => h != a))
                {
                    if (a.id == "lab-b" || b.id == "lab-b") continue; // わざと損失のある回線
                    var n = Healthy();
                    var c = Run(n, CommSystem.Ping(n, n.Node(a.id), b.ports[0].ip));
                    Assert.That(c.Ok, a.id + " → " + b.id + "\n" + Dump(c));
                }
        }

        [Test] public void SwitchLearnsAndStopsFlooding()
        {
            var n = Healthy();
            Run(n, CommSystem.Ping(n, n.Node("pc-a"), "192.168.1.11"));
            Assert.That(n.Node("sw1").MacTable.Count, Is.EqualTo(2));
            var c = Run(n, CommSystem.Ping(n, n.Node("pc-a"), "192.168.1.11"));
            Assert.That(c.Records.Any(r => r.Verdict == Verdict.Flood), Is.False, Dump(c));
            Assert.That(c.Visited, Is.EqualTo(new[] { "pc-a", "sw1", "pc-b" }));
        }

        [Test] public void RouterRewritesMacAndDecrementsTtl()
        {
            var n = Healthy();
            var c = Run(n, CommSystem.Ping(n, n.Node("pc-a"), "192.168.10.5"));
            var atServer = c.Records.First(r => r.NodeId == "data" && r.Frame?.Ip != null).Frame;
            Assert.That(atServer.Src, Is.EqualTo(n.Node("r1").Spec.Mac(1)));
            Assert.That(atServer.Ip.Src, Is.EqualTo(Ip.Parse("192.168.1.10")));
            Assert.That(atServer.Ip.Ttl, Is.EqualTo(63));
        }

        [Test] public void NatTranslatesBothWays()
        {
            var n = Healthy();
            var c = Run(n, CommSystem.Http(n, n.Node("pc-a"), "https://www.world.example/"));
            Assert.That(c.Ok, Dump(c));
            Assert.That(c.Records.Where(r => r.NodeId == "world" && r.Frame?.Ip != null).All(r => r.Frame.Ip.Src == Ip.Parse("203.0.113.2")));
            Assert.That(n.Node("gw").NatTable.Count, Is.GreaterThan(0));
            Assert.That(c.Records.Any(r => r.Actions.Any(a => a.Contains("接続を終了した"))), Dump(c));
        }

        [Test] public void TracerouteThroughNat()
        {
            var n = Healthy();
            var c = Run(n, CommSystem.Traceroute(n, n.Node("pc-a"), "198.51.100.80"));
            Assert.That(c.Ok, Dump(c));
            Assert.That(c.Hops.Count, Is.EqualTo(9), string.Join("\n", c.Hops));
        }

        [Test] public void OutsiderReachesOnlyTheWebPort()
        {
            var n = Healthy();
            Assert.That(Run(n, CommSystem.Http(n, n.Node("guest"), "http://203.0.113.17/")).Ok);
            n = Healthy();
            Assert.That(Run(n, CommSystem.PortScan(n, n.Node("guest"), "203.0.113.17", new[] { 22, 23, 25 })).Received, Is.EqualTo(0));
            n = Healthy();
            Assert.That(Run(n, CommSystem.Ping(n, n.Node("guest"), "192.168.1.10")).Ok, Is.False);
        }

        [Test] public void TcpSurvivesLossButUdpDoesNot()
        {
            var ok = 0; var udpLost = 0;
            for (var seed = 0; seed < 100; seed++)
            {
                var n = new NetworkSystem(City.Healthy(), seed);
                var t = Run(n, CommSystem.TcpTransfer(n, n.Node("lab-a"), "192.168.6.10", 10));
                if (t.Ok) { ok++; Assert.That(t.Received, Is.GreaterThanOrEqualTo(10), Dump(t)); }
                n = new NetworkSystem(City.Healthy(), seed);
                var u = Run(n, CommSystem.UdpStream(n, n.Node("lab-a"), "192.168.6.10", 10));
                Assert.That(u.Retransmits, Is.EqualTo(0));
                if (u.Received < 10) udpLost++;
            }
            Assert.That(ok, Is.GreaterThanOrEqualTo(97));
            Assert.That(udpLost, Is.GreaterThan(70));
        }

        [Test] public void DhcpGivesDifferentAddresses()
        {
            var n = new NetworkSystem(Presets.All.First(p => p.Id == "services").Make());
            Assert.That(Run(n, CommSystem.Dhcp(n, n.Node("PC-1"))).Ok);
            Assert.That(n.Node("PC-1").Spec.Ip, Is.EqualTo("192.168.1.100"));
            foreach (var u in new[] { "http://www.lab.test/", "https://www.lab.test/" }) { var c = Run(n, CommSystem.Http(n, n.Node("PC-1"), u)); Assert.That(c.Ok, Dump(c)); }
            var bad = Run(n, CommSystem.Http(n, n.Node("PC-1"), "https://192.168.1.80/"));
            Assert.That(bad.Result, Does.Contain("証明書"));
            Assert.That(Run(n, CommSystem.Http(n, n.Node("PC-1"), "http://www.lab.test/none")).Result, Does.Contain("404"));
        }

        [Test] public void HttpsHidesContent()
        {
            var n = Healthy();
            var c = Run(n, CommSystem.Http(n, n.Node("pc-s"), "https://www.city.net/"));
            Assert.That(c.Ok, Dump(c));
            Assert.That(c.Records.Where(r => r.Frame?.Ip?.Data?.Kind == "HTTP").All(r => r.Frame.Ip.Data.Visible.Contains("暗号化")));
        }

        [Test] public void LoopCausesStormAndStops()
        {
            var n = new NetworkSystem(Presets.All.First(p => p.Id == "loop").Make());
            Assert.That(Run(n, CommSystem.Ping(n, n.Node("PC-1"), "192.168.1.11")).Result, Does.Contain("ストーム"));
            n.Spec.links.Last().cut = true;
            n.ConfigChanged();
            var c = Run(n, CommSystem.Ping(n, n.Node("PC-1"), "192.168.1.11"));
            Assert.That(c.Ok, Dump(c));
        }

        [Test] public void NarrowLinkDropsWhenCongested()
        {
            var n = new NetworkSystem(Presets.All.First(p => p.Id == "narrow").Make());
            var c = Run(n, CommSystem.UdpStream(n, n.Node("PC-1"), "192.168.2.80", 50));
            Assert.That(c.Received, Is.InRange(5, 45));
            n.Spec.links.Last().bandwidth = 100;
            Assert.That(Run(n, CommSystem.UdpStream(n, n.Node("PC-1"), "192.168.2.80", 50)).Received, Is.EqualTo(50));
        }

        [Test] public void DetourPresetFailsOverOnlyWhenBothSidesKnow()
        {
            var n = new NetworkSystem(Presets.All.First(p => p.Id == "detour").Make());
            Assert.That(Run(n, CommSystem.Ping(n, n.Node("PC-1"), "192.168.2.80")).Ok);
            n.Spec.LinkBetween("R1", "R2").cut = true; n.ConfigChanged();
            Assert.That(Run(n, CommSystem.Ping(n, n.Node("PC-1"), "192.168.2.80")).Ok, Is.False);
            n.Node("R4").Spec.routes[0].metric = 9;
            Assert.That(Run(n, CommSystem.Ping(n, n.Node("PC-1"), "192.168.2.80")).Ok);
        }

        [Test] public void VlansAreSeparated()
        {
            var n = new NetworkSystem(Presets.All.First(p => p.Id == "vlan").Make());
            Assert.That(Run(n, CommSystem.Ping(n, n.Node("営業1"), "192.168.1.11")).Ok);
            Assert.That(Run(n, CommSystem.Ping(n, n.Node("営業1"), "192.168.1.20")).Ok, Is.False);
        }

        [Test] public void AdvanceAndStepReachTheSameResult()
        {
            var a = Healthy(); var ca = Run(a, CommSystem.Http(a, a.Node("pc-a"), "http://www.city.net/"));
            var b = Healthy(); var cb = CommSystem.Http(b, b.Node("pc-a"), "http://www.city.net/");
            for (var i = 0; i < 20000 && !b.Idle; i++) b.Advance(1.7);
            var s = Healthy(); var cs = CommSystem.Http(s, s.Node("pc-a"), "http://www.city.net/");
            while (s.StepOnce() != null) { }
            Assert.That(ca.Ok, Dump(ca));
            Assert.That(cb.Records.Count, Is.EqualTo(ca.Records.Count)); Assert.That(cs.Records.Count, Is.EqualTo(ca.Records.Count));
            Assert.That(cb.Elapsed, Is.EqualTo(ca.Elapsed).Within(0.001));
        }

        [Test] public void CommsSurviveMidwayReconfiguration()
        {
            var n = Healthy();
            var c = CommSystem.Http(n, n.Node("pc-a"), "http://www.city.net/");
            for (var i = 0; i < 5; i++) n.StepOnce();
            n.Spec.Remove("r3"); n.Rebuild();
            Assert.That(c.Status, Is.EqualTo(CommStatus.Failed));
            Assert.That(n.Idle);
        }

        // RFC 3021（/31 ポイントツーポイント回線は2アドレスとも使用可）と最長一致（/32 ホスト経路が /24 より優先）
        [Test] public void Slash31LinkAndSlash32RouteWork()
        {
            var spec = new NetworkSpec();
            var pc1 = spec.Add(DeviceKind.Pc, "pc1", "PC1", 1); pc1.ports[0].ip = "192.168.1.10"; pc1.gateway = "192.168.1.1";
            var r1 = spec.Add(DeviceKind.Router, "r1", "R1", 3);
            City.PortIp(r1, 0, "192.168.1.1/24"); City.PortIp(r1, 1, "10.0.0.0/31"); City.PortIp(r1, 2, "10.0.0.2/31");
            var r2 = spec.Add(DeviceKind.Router, "r2", "R2", 2);
            City.PortIp(r2, 0, "10.0.0.1/31"); City.PortIp(r2, 1, "192.168.2.1/24");
            var r3 = spec.Add(DeviceKind.Router, "r3", "R3", 2);
            City.PortIp(r3, 0, "10.0.0.3/31"); City.PortIp(r3, 1, "192.168.3.1/24");
            var pc2 = spec.Add(DeviceKind.Pc, "pc2", "PC2", 1); pc2.ports[0].ip = "192.168.2.10"; pc2.gateway = "192.168.2.1";
            spec.Connect("pc1", "r1", 0, 0); spec.Connect("r1", "r2", 1, 0); spec.Connect("r1", "r3", 2, 0); spec.Connect("r2", "pc2", 1, 0);
            City.Route(r1, "192.168.2.0/24", "10.0.0.3", 1);
            City.Route(r1, "192.168.2.10/32", "10.0.0.1", 10);
            City.Route(r2, "192.168.1.0/24", "10.0.0.0", 1);

            var n = new NetworkSystem(spec);
            var lookup = RouterSystem.Lookup(n, n.Node("r1"), Ip.Parse("192.168.2.10"));
            Assert.That(lookup.Prefix, Is.EqualTo(32));
            Assert.That(lookup.Via, Is.EqualTo(Ip.Parse("10.0.0.1")));
            var c = Run(n, CommSystem.Ping(n, n.Node("pc1"), "192.168.2.10"));
            Assert.That(c.Ok, Dump(c));
        }

        // RFC 1812：自分のインターフェースIPを次ホップにした静的経路は無効、同じプレフィックス長なら直結が静的（メトリック0含む）より優先
        [Test] public void SelfNextHopIsUnusableAndConnectedBeatsStatic()
        {
            var spec = new NetworkSpec();
            var r1 = spec.Add(DeviceKind.Router, "r1", "R1", 2);
            City.PortIp(r1, 0, "192.168.1.1/24"); City.PortIp(r1, 1, "10.0.0.1/30");
            var pc = spec.Add(DeviceKind.Pc, "pc", "PC", 1); pc.ports[0].ip = "192.168.1.10";
            var r2 = spec.Add(DeviceKind.Router, "r2", "R2", 1); City.PortIp(r2, 0, "10.0.0.2/30");
            spec.Connect("r1", "pc", 0, 0); spec.Connect("r1", "r2", 1, 0);
            City.Route(r1, "192.168.99.0/24", "10.0.0.1", 1); // 自分自身のIPを次ホップに指定
            City.Route(r1, "192.168.1.0/24", "10.0.0.2", 0);  // 直結と同じ/24かつメトリック0

            var n = new NetworkSystem(spec);
            var selfRoute = RouterSystem.Table(n, n.Node("r1")).First(r => r.Dest == "192.168.99.0/24");
            Assert.That(selfRoute.Usable, Is.False);
            Assert.That(RouterSystem.Lookup(n, n.Node("r1"), Ip.Parse("192.168.99.5")), Is.Null);
            var connRoute = RouterSystem.Lookup(n, n.Node("r1"), Ip.Parse("192.168.1.10"));
            Assert.That(connRoute.Connected, Is.True);
        }

        // RFC 1122 §3.2.1.3：127.0.0.0/8 ループバックと自分自身のIP宛てはケーブル無し・ARP無しで自端末内で折り返す
        [Test] public void LoopbackAndSelfIpWorkWithoutLinks()
        {
            var spec = new NetworkSpec();
            var pc = spec.Add(DeviceKind.Pc, "pc", "PC", 1);
            var sv = spec.Add(DeviceKind.Server, "sv", "SV", 1);
            sv.http = true; sv.pages.Add(new PageSpec { path = "/", body = "local ok" });
            var n = new NetworkSystem(spec);

            var loop = Run(n, CommSystem.Ping(n, n.Node("pc"), "127.0.0.1"));
            Assert.That(loop.Ok, Dump(loop));
            Assert.That(Run(n, CommSystem.Http(n, n.Node("sv"), "http://127.0.0.1/")).Ok);

            pc.ports[0].ip = "192.168.1.10";
            var self = Run(n, CommSystem.Ping(n, n.Node("pc"), "192.168.1.10"));
            Assert.That(self.Ok, Dump(self));
        }

        // RFC 1122 / RFC 9293 / RFC 2644：ブロードキャスト送信元IPの付与、ブロードキャスト宛てTCPの拒否、ルーターによるサブネットブロードキャスト転送禁止
        [Test] public void BroadcastHandlingRespectsRfcs()
        {
            var n = Healthy();
            var pingBc = Run(n, CommSystem.Ping(n, n.Node("pc-a"), "255.255.255.255"));
            Assert.That(pingBc.Ok, Dump(pingBc));
            Assert.That(pingBc.Records.Any(r => r.Frame?.Ip != null && r.Frame.Ip.Src == Ip.Parse("192.168.1.10")));

            n = Healthy();
            var tcpBc = Run(n, CommSystem.TcpTransfer(n, n.Node("pc-a"), "255.255.255.255", 2));
            Assert.That(tcpBc.Ok, Is.False);
            Assert.That(tcpBc.Records.Any(r => r.Frame?.Ip != null && (r.Frame.Ip.Flags & TcpFlags.Rst) != 0), Is.False);

            n = Healthy();
            var dirBc = Run(n, CommSystem.Ping(n, n.Node("pc-a"), "192.168.10.255"));
            Assert.That(dirBc.Ok, Is.False);
            Assert.That(dirBc.Visited, Does.Not.Contain("data"));
        }

        // IEEE 802.1Q：スイッチのポートVLAN変更後に古いVLANのMAC学習が残ってVLAN間漏れを起こさないこと
        [Test] public void VlanChangeClearsStaleMacTableEntries()
        {
            var n = new NetworkSystem(Presets.All.First(p => p.Id == "vlan").Make());
            Assert.That(Run(n, CommSystem.Ping(n, n.Node("営業1"), "192.168.1.11")).Ok);
            Assert.That(n.Node("SW-2").MacTable.Any(m => m.Port == 0 && m.Vlan == 10), Is.True);

            n.Node("SW-2").Spec.ports[0].vlan = 20;
            n.ConfigChanged();
            Assert.That(n.Node("SW-2").MacTable.Any(m => m.Port == 0 && m.Vlan == 10), Is.False);
            Assert.That(Run(n, CommSystem.Ping(n, n.Node("営業1"), "192.168.1.11")).Ok, Is.False);
        }

        // ARP待ちキューに複数パケットが並んだ場合、タイムアウト時に全員へ失敗通知が届くこと（6000msのICMPタイムアウトまで放置されない）
        [Test] public void ArpTimeoutNotifiesAllWaitingPackets()
        {
            var n = Healthy();
            var c1 = CommSystem.Ping(n, n.Node("pc-a"), "192.168.1.99");
            var c2 = CommSystem.Ping(n, n.Node("pc-a"), "192.168.1.99");
            n.RunToEnd();
            Assert.That(c1.Ok, Is.False);
            Assert.That(c2.Ok, Is.False);
            Assert.That(c1.Result, Does.Contain("ARP"));
            Assert.That(c2.Result, Does.Contain("ARP"));
            Assert.That(c2.Elapsed, Is.LessThan(3000));
        }

        // 1台の機器でファイアウォールとNATを併用したとき、復路はNAT変換後にステートフル検査され、返事が通ること
        [Test] public void FirewallAndNatOnSameDeviceWorkTogether()
        {
            var spec = new NetworkSpec();
            var pc = spec.Add(DeviceKind.Pc, "pc", "PC", 1); pc.ports[0].ip = "192.168.1.10"; pc.gateway = "192.168.1.1";
            var fw = spec.Add(DeviceKind.Firewall, "fw", "FW", 2);
            City.PortIp(fw, 0, "192.168.1.1/24"); City.PortIp(fw, 1, "203.0.113.2/30");
            fw.nat = true; fw.natPort = 1;
            fw.rules.Add(new RuleSpec { allow = true, src = "192.168.1.0/24" });
            var sv = spec.Add(DeviceKind.Server, "sv", "SV", 1);
            City.PortIp(sv, 0, "203.0.113.1/30"); sv.gateway = "203.0.113.2";
            sv.http = true; sv.pages.Add(new PageSpec { path = "/", body = "ok" });
            spec.Connect("pc", "fw", 0, 0); spec.Connect("fw", "sv", 1, 0);

            var n = new NetworkSystem(spec);
            var c = Run(n, CommSystem.Http(n, n.Node("pc"), "http://203.0.113.1/"));
            Assert.That(c.Ok, Dump(c));
            Assert.That(Run(n, CommSystem.Ping(n, n.Node("sv"), "192.168.1.10")).Ok, Is.False);
        }

        // ステートフルFW：確立済みTCPの後続パケットはログを溢れさせず、逆向きのICMPエコー要求は返事とみなさず遮断する
        [Test] public void FirewallStatefulLogsOnceAndBlocksReverseEchoRequest()
        {
            var n = Healthy();
            var http = Run(n, CommSystem.Http(n, n.Node("guest"), "http://203.0.113.17/"));
            Assert.That(http.Ok, Dump(http));
            Assert.That(n.Node("fw").FwLogs.Count, Is.EqualTo(1));

            var spec = new NetworkSpec();
            var inner = spec.Add(DeviceKind.Pc, "in", "IN", 1); inner.ports[0].ip = "192.168.1.10"; inner.gateway = "192.168.1.1";
            var fw = spec.Add(DeviceKind.Firewall, "fw", "FW", 2);
            City.PortIp(fw, 0, "192.168.1.1/24"); City.PortIp(fw, 1, "192.168.2.1/24");
            fw.rules.Add(new RuleSpec { allow = true, src = "192.168.1.0/24" });
            var outer = spec.Add(DeviceKind.Pc, "out", "OUT", 1); outer.ports[0].ip = "192.168.2.10"; outer.gateway = "192.168.2.1";
            spec.Connect("in", "fw", 0, 0); spec.Connect("fw", "out", 1, 0);

            var n2 = new NetworkSystem(spec);
            // 両端末とも最初のIcmpIdは49152になる。内側からのping直後でも外側からのエコー要求は遮断されること
            Assert.That(Run(n2, CommSystem.Ping(n2, n2.Node("in"), "192.168.2.10")).Ok);
            Assert.That(Run(n2, CommSystem.Ping(n2, n2.Node("out"), "192.168.1.10")).Ok, Is.False);
        }

        // RFC 4787：NAPT変換表のポート番号は有効な16ビット範囲内に収まり、無関係な外部ホストからの通信は変換されない
        [Test] public void NatPortStaysInRangeAndRejectsUnrelatedSource()
        {
            var n = Healthy();
            for (var i = 0; i < 45; i++)
                Assert.That(Run(n, CommSystem.Ping(n, n.Node("pc-a"), "198.51.100.80")).Ok);
            var gw = n.Node("gw");
            Assert.That(gw.NatTable.Count, Is.LessThanOrEqualTo(40));
            Assert.That(gw.NatTable.All(e => e.PublicPort >= 40000 && e.PublicPort <= 65000), Is.True);
            // 変換表が開いている状態でも、別の外部ホスト（attacker）からGWの公開IP宛ての通信が内部PCへ抜けないこと
            var probe = Run(n, CommSystem.Http(n, n.Node("attacker"), "http://203.0.113.2/"));
            Assert.That(probe.Ok, Is.False);
            Assert.That(probe.Visited, Does.Not.Contain("pc-a"));
        }

        // RFC 2131：DHCPは終了IP=255.255.255.255でも無限ループせず、複数サーバー時に選ばれなかった側がリースを消費しないこと
        [Test] public void DhcpBoundaryAndMultipleServers()
        {
            var spec = Presets.All.First(p => p.Id == "services").Make();
            spec.Device("DHCP").dhcp.start = "255.255.255.255";
            spec.Device("DHCP").dhcp.end = "255.255.255.255";
            var n = new NetworkSystem(spec);
            var fail = Run(n, CommSystem.Dhcp(n, n.Node("PC-1")));
            Assert.That(fail.Ok, Is.False);

            // 2台のDHCPサーバーと2台のクライアント（プール枯渇と非選択サーバーのリース非消費を確認）
            var spec2 = new NetworkSpec();
            spec2.Add(DeviceKind.Switch, "sw", "SW", 6);
            var c1 = spec2.Add(DeviceKind.Pc, "c1", "C1", 1); c1.dhcpClient = true;
            var c2 = spec2.Add(DeviceKind.Pc, "c2", "C2", 1); c2.dhcpClient = true;
            var d1 = spec2.Add(DeviceKind.Server, "d1", "D1", 1);
            d1.ports[0].ip = "192.168.1.67"; d1.dhcpServer = true;
            d1.dhcp = new DhcpSpec { start = "192.168.1.100", end = "192.168.1.100", prefix = 24 };
            var d2 = spec2.Add(DeviceKind.Server, "d2", "D2", 1);
            d2.ports[0].ip = "192.168.1.68"; d2.dhcpServer = true;
            d2.dhcp = new DhcpSpec { start = "192.168.1.200", end = "192.168.1.200", prefix = 24 };
            foreach (var id in new[] { "c1", "c2", "d1", "d2" }) spec2.Connect(id, "sw");

            var n2 = new NetworkSystem(spec2);
            Assert.That(Run(n2, CommSystem.Dhcp(n2, n2.Node("c1"))).Ok);
            Assert.That(n2.Node("d1").Leases.Count + n2.Node("d2").Leases.Count, Is.EqualTo(1));
            // 選ばれた側の1IPを使い切っても、もう1台のサーバーはリースを消費していないのでc2へ払い出せる
            Assert.That(Run(n2, CommSystem.Dhcp(n2, n2.Node("c2"))).Ok);
            Assert.That(n2.Node("c1").Spec.Ip, Is.Not.EqualTo(n2.Node("c2").Spec.Ip));
        }

        // RFC 1034（末尾ドットのFQDN）および不正URL・明示ポート・送信個数0の境界値処理
        [Test] public void DnsFqdnAndHttpAndTransferInputValidation()
        {
            var n = Healthy();
            Assert.That(Run(n, CommSystem.Dns(n, n.Node("pc-s"), "www.city.net.")).Ok);
            Assert.That(Run(n, CommSystem.Http(n, n.Node("pc-s"), "http://www.city.net:80/")).Ok);
            Assert.That(Run(n, CommSystem.Http(n, n.Node("pc-s"), "https://www.city.net:443/")).Ok);
            Assert.That(Run(n, CommSystem.Http(n, n.Node("pc-s"), "ftp://www.city.net/")).Ok, Is.False);
            Assert.That(Run(n, CommSystem.Http(n, n.Node("pc-s"), "http://www.city.net:99999/")).Ok, Is.False);
            Assert.That(Run(n, CommSystem.Http(n, n.Node("pc-s"), "http://192.168.4.80:8080/")).Result, Does.Contain("RST"));
            Assert.That(Run(n, CommSystem.UdpStream(n, n.Node("lab-a"), "192.168.6.10", 0)).Ok, Is.False);
            Assert.That(Run(n, CommSystem.TcpTransfer(n, n.Node("lab-a"), "192.168.6.10", 0)).Ok, Is.False);
            Assert.That(Run(n, CommSystem.PortScan(n, n.Node("guest"), "203.0.113.17", Array.Empty<int>())).Ok, Is.False);
        }

        // UDPはコネクションレスのため、送信元直結の細い回線で輻輳ドロップが起きても残りのパケットを送り続けること
        [Test] public void UdpStreamContinuesAcrossLocalLinkCongestion()
        {
            var spec = new NetworkSpec();
            var pc = spec.Add(DeviceKind.Pc, "pc", "PC", 1); pc.ports[0].ip = "192.168.1.10";
            var sv = spec.Add(DeviceKind.Server, "sv", "SV", 1); sv.ports[0].ip = "192.168.1.20"; sv.receiver = true;
            var l = spec.Connect("pc", "sv"); l.bandwidth = 1; l.delay = 20;
            var n = new NetworkSystem(spec);
            var c = Run(n, CommSystem.UdpStream(n, n.Node("pc"), "192.168.1.20", 50));
            Assert.That(c.Ok, Dump(c));
            Assert.That(c.Received, Is.InRange(5, 45));
            Assert.That(c.Lost, Is.GreaterThan(0));
        }

        // RFC 5681：損失のある回線でウィンドウ>=4のとき再送（高速再送・タイムアウト）で確実に完了し、接続も正常終了すること
        [Test] public void TcpRecoversAndClosesCleanlyWithLargeWindow()
        {
            var closed = 0; var retransmits = 0;
            for (var seed = 0; seed < 10; seed++)
            {
                var spec = City.Healthy();
                spec.Device("lab-a").tcpWindow = 6;
                var n = new NetworkSystem(spec, seed);
                var c = Run(n, CommSystem.TcpTransfer(n, n.Node("lab-a"), "192.168.6.10", 12));
                if (!c.Ok) continue;
                Assert.That(c.Received, Is.EqualTo(12), Dump(c));
                retransmits += c.Retransmits;
                if (c.Records.Any(r => r.Actions.Any(a => a.Contains("接続を終了した")))) closed++;
            }
            Assert.That(closed, Is.GreaterThanOrEqualTo(9));
            Assert.That(retransmits, Is.GreaterThan(0));
        }
    }
}

namespace PacketAdventure.Tests
{
    public class AutoConfigTests
    {
        [Test] public void AnyTreeOfRoutersBecomesFullyConnected()
        {
            for (var seed = 0; seed < 30; seed++)
            {
                var rnd = new Random(seed);
                var n = new NetworkSpec();
                var routers = rnd.Next(1, 5);
                for (var i = 0; i < routers; i++)
                {
                    n.Add(DeviceKind.Router, "R" + i, "R" + i, 6);
                    if (i > 0) n.Connect("R" + i, "R" + rnd.Next(i));
                    n.Add(DeviceKind.Switch, "S" + i, "S" + i, 6); n.Connect("S" + i, "R" + i);
                    for (var k = 0; k < rnd.Next(1, 4); k++) { n.Add(DeviceKind.Pc, "P" + i + k, "P" + i + k, 1); n.Connect("P" + i + k, "S" + i); }
                }
                AutoConfig.Apply(n);
                Assert.That(AutoConfig.CheckAll(n, out _), Is.Empty, "seed " + seed);
            }
        }
        [Test] public void PresetsWorkAsDescribed()
        {
            foreach (var id in new[] { "two", "detour", "services" })
            {
                var spec = Presets.All.First(p => p.Id == id).Make();
                if (id == "services") { AutoConfig.Apply(spec); }
                Assert.That(AutoConfig.CheckAll(spec, out var total), Is.Empty, id);
                Assert.That(total, Is.GreaterThan(0));
            }
        }

        // 切断されたケーブルが先にあっても無視して、有効な回線だけで自動設定・経路計算が行われること
        [Test] public void AutoConfigIgnoresCutLinks()
        {
            var spec = new NetworkSpec();
            spec.Add(DeviceKind.Pc, "p1", "P1", 1);
            spec.Add(DeviceKind.Pc, "p2", "P2", 1);
            spec.Add(DeviceKind.Router, "r1", "R1", 3);
            spec.Add(DeviceKind.Router, "r2", "R2", 3);
            spec.Connect("p1", "r1");
            spec.Connect("p2", "r2");
            var cut = spec.Connect("r1", "r2");
            cut.cut = true;
            spec.Connect("r1", "r2");
            AutoConfig.Apply(spec);
            Assert.That(AutoConfig.CheckAll(spec, out var total), Is.Empty);
            Assert.That(total, Is.EqualTo(2));
        }
    }
}
