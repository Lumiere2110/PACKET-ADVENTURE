using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using PacketAdventure.Content;
using PacketAdventure.Net;

namespace PacketAdventure.Tests
{
    /// <summary>全ミッションを、プレイヤーと同じ操作（通信・設定・閲覧・解答）で最初から最後まで解けることを確かめる。</summary>
    public class MissionTests
    {
        private MissionSystem ms;
        private NetworkSystem Net => ms.Net;
        private DeviceSpec D(string id) => Net.Node(id).Spec;

        private void Comm(Func<NetworkSystem, Comm> f) { Net.Comms.Clear(); var c = f(Net); Net.RunToEnd(); ms.Context.Comms.Add(c); }
        private void Ping(string from, string to) => Comm(n => CommSystem.Ping(n, n.Node(from), to));
        private void Trace(string from, string to) => Comm(n => CommSystem.Traceroute(n, n.Node(from), to));
        private void Http(string from, string url) => Comm(n => CommSystem.Http(n, n.Node(from), url));
        private void Tcp(string from, string to, int k = 5) => Comm(n => CommSystem.TcpTransfer(n, n.Node(from), to, k));
        private void See(string what) => ms.Context.Seen.Add(what);
        private void Answer() { var q = ms.Current.Quiz(ms.Context); Assert.That(q.Answer, Is.InRange(0, q.Options.Length - 1)); ms.Context.Answered = true; }
        private void Set(Action a) { a(); Net.Rebuild(); }
        private void SetRoute(string r, string dest, string via) => Set(() => { D(r).routes.RemoveAll(x => x.dest == dest); City.Route(D(r), dest, via); });

        private Dictionary<string, Action[]> Solutions() => new Dictionary<string, Action[]>
        {
            ["m1"] = new Action[] { () => ms.Context.Scans++, () => See("pc-a"), () => Ping("pc-a", "192.168.1.11"), () => See("sw1:mac") },
            ["m2"] = new Action[] { () => See("r1:routes"), () => Tcp("pc-a", "192.168.10.5"), () => ms.Context.ManualSteps = 5, Answer },
            ["s1"] = new Action[] { () => Ping("pc-g", "192.168.1.10"), () => Ping("pc-g", "192.168.10.5"), () => Set(() => D("pc-g").gateway = "192.168.1.1") },
            ["m3"] = new Action[] { () => Set(() => Net.Spec.Connect("pc-c", "sw-c1")), () => Set(() => Net.Spec.Connect("sw-c1", "pc-d")), () => Ping("pc-c", "192.168.2.12") },
            ["m4"] = new Action[] { () => See("sw-c1:mac"), () => Ping("pc-c", "192.168.2.12"), () => See("sw-c1:mac"), Answer },
            ["m5"] = new Action[] { () => Ping("pc-c", "192.168.2.13"), () => Set(() => D("sw-c2").ports[0].enabled = true), () => Set(() => D("pc-e").ports[0].ip = "192.168.2.13"), () => Http("pc-e", "http://192.168.10.5/") },
            ["s2"] = new Action[] { () => { Ping("pc-h1", "192.168.2.22"); Ping("pc-h1", "192.168.2.22"); }, () => See("pc-h3:log"), Answer },
            ["s3"] = new Action[] { () => See("tablet"), () => Set(() => D("ap").radio = 2), () => Http("tablet", "http://192.168.10.5/") },
            ["m6"] = new Action[] { () => Ping("pc-r", "192.168.4.80"), () => See("r2:routes"), () => SetRoute("r2", "192.168.4.0/24", "10.0.3.2"), () => Ping("pc-r", "192.168.4.80") },
            ["m7"] = new Action[] { () => Trace("pc-r", "192.168.4.80"), () => SetRoute("r2", "192.168.4.0/22", "10.0.4.2"), () => SetRoute("r5", "192.168.0.0/16", "10.0.6.1"), () => Ping("pc-r", "192.168.4.80") },
            ["s4"] = new Action[] { () => Trace("pc-r", "192.168.4.80"), Answer, () => SetRoute("r4", "192.168.4.0/22", "10.0.6.2") },
            ["s5"] = new Action[] { () => SetRoute("r2", "192.168.4.53/32", "10.0.4.2"), () => Comm(n => CommSystem.Dns(n, n.Node("pc-r"), "www.city.net")), Answer },
            ["m8"] = new Action[] { () => Http("pc-s", "http://www.city.net/"), () => Http("pc-s", "http://192.168.4.80/"), () => Set(() => D("dns").zone.Add(new DnsRecord { name = "www.city.net", ip = "192.168.4.80" })), () => Http("pc-s", "http://www.city.net") },
            ["m9"] = new Action[] { () => Http("pc-s", "http://www.city.net/"), () => Set(() => D("web").https = true), () => Http("pc-s", "https://www.city.net/"), Answer },
            ["s6"] = new Action[] { () => Comm(n => CommSystem.Dhcp(n, n.Node("pc-n"))), () => Set(() => D("dhcp").dhcp.gateway = "192.168.4.1"), () => { Comm(n => CommSystem.Dhcp(n, n.Node("pc-n"))); Http("pc-n", "http://www.city.net/map"); } },
            ["m10"] = new Action[] { () => { Tcp("lab-a", "192.168.6.10"); ms.Context.ManualSteps = 8; }, Answer, () => Tcp("lab-a", "192.168.6.10") },
            ["m11"] = new Action[] { () => Comm(n => CommSystem.UdpStream(n, n.Node("lab-a"), "192.168.6.10", 10)), () => Tcp("lab-a", "192.168.6.10", 10), Answer },
            ["s7"] = new Action[] { () => { Tcp("lab-a", "192.168.6.10", 10); Assert.That(ms.Context.Comms[0].Elapsed, Is.GreaterThan(1500)); }, () => { Set(() => D("lab-a").tcpWindow = 8); Tcp("lab-a", "192.168.6.10", 10); TestContext.WriteLine(ms.Context.Comms[0].Result); } },
            ["s8"] = new Action[] { Answer, Answer, Answer },
            ["m12"] = new Action[] { () => Http("sec", "http://192.168.7.80/"), () => See("fw:fwlog"), () => Set(() => D("fw").rules.RemoveAt(0)), () => Http("sec", "http://192.168.7.80/") },
            ["m13"] = new Action[] { () => See("fw:fwlog"), Answer, () => Set(() => D("fw").rules.Insert(0, new RuleSpec { allow = false, src = "198.51.100.66" })), () => See("fw:fwlog") },
            ["s9"] = new Action[] { () => See("fw:rules"), () => Set(() => D("fw").rules.RemoveAt(0)), Answer },
            ["m14"] = new Action[] { () => Http("sec", "http://198.51.100.80/"), () => Set(() => D("gw").nat = true), () => Http("pc-a", "http://198.51.100.80/"), () => See("gw:nat"), Answer },
            ["m15"] = new Action[] { () => Trace("sec", "198.51.100.80"), () => SetRoute("gw", "0.0.0.0/0", "203.0.113.1"), () => Http("sec", "http://www.world.example/") },
            ["s10"] = new Action[] { () => Http("guest", "http://203.0.113.17/"), () => Set(() => D("gw").staticNat.Add(new StaticNatSpec { publicIp = "203.0.113.17", privateIp = "192.168.7.80" })), () => Http("guest", "http://203.0.113.17/") },
            ["m16"] = new Action[] { () => Ping("dev1", "192.168.21.11"), () => Set(() => { D("sw-m2").ports[1].vlan = 20; D("sw-m2").ports[3].trunk = true; }), () => Ping("dev1", "192.168.21.11"), () => Ping("dev1", "192.168.20.10"), Answer },
            ["m17"] = new Action[] { () => SetRoute("r1", "0.0.0.0/0", "10.0.1.2"), () => Set(() => D("dns").zone.Find(z => z.name == "www.city.net").ip = "192.168.4.80"), () => Set(() => D("fw").rules.RemoveAt(0)), () => Set(() => D("gw").nat = true), () => Http("adm1", "http://www.world.example/") },
            ["s11"] = new Action[] { Answer, Answer, Answer },
        };

        [Test] public void WholeGameCanBeCompletedInOrder()
        {
            var p = new Progress();
            ms = new MissionSystem(p, new NetworkSystem(City.Healthy()));
            var solutions = Solutions();
            Assert.That(Missions.All.Select(m => m.Id), Is.EquivalentTo(solutions.Keys));
            while (true)
            {
                var m = Missions.All.FirstOrDefault(ms.Available);
                if (m == null) break;
                ms.Start(m);
                Net.RunToEnd();
                ms.Evaluate();
                var steps = solutions[m.Id];
                Assert.That(steps.Length, Is.EqualTo(m.Steps.Length), m.Id);
                for (var i = 0; i < steps.Length; i++)
                {
                    Assert.That(p.active, Is.EqualTo(m.Id), m.Id + " が早く終わった");
                    Assert.That(p.step, Is.EqualTo(i), $"{m.Id} の目標{i}「{m.Steps[Math.Min(i, m.Steps.Length - 1)].Text}」：何もしないのに達成になった／前の目標が達成にならない");
                    steps[i]();
                    ms.Evaluate();
                }
                Assert.That(p.Done(m.Id), $"{m.Id} が完了しない（目標{p.step}）" + string.Join("\n", ms.Context.Comms.Select(c => c.Result)));
            }
            Assert.That(p.completed.Count, Is.EqualTo(Missions.All.Length));
            Assert.That(p.areas, Is.EquivalentTo(City.MainOrder));
        }

        [Test] public void PediaReferencesExist()
        {
            foreach (var m in Missions.All) foreach (var id in m.Pedia) Assert.That(Pedia.Find(id), Is.Not.Null, m.Id + " → " + id);
            Assert.That(Pedia.All.Select(e => e.Id).Distinct().Count(), Is.EqualTo(Pedia.All.Length));
            foreach (var k in (DeviceKind[])Enum.GetValues(typeof(DeviceKind))) Assert.That(Pedia.Find(Pedia.ForKind(k)), Is.Not.Null, k.ToString());
            foreach (var pr in new[] { "ARP", "ICMP", "TCP", "UDP", "DNS", "DHCP", "HTTP", "HTTPS" }) Assert.That(Pedia.Find(Pedia.ForProtocol(pr)), Is.Not.Null, pr);
        }

        [Test] public void FragmentsAreThreePerArea() { foreach (var a in City.Areas) Assert.That(Fragments.All.Count(f => f.Area == a.Id), Is.EqualTo(3), a.Id); }
    }
}
