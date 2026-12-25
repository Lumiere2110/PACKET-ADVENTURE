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
    }
}
