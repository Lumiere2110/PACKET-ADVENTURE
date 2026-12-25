using System;
using System.Collections.Generic;
using System.Linq;

namespace PacketAdventure.Net
{
    public enum CommStatus { Running, Ok, Failed }

    /// <summary>プレイヤーが実行した1回の通信（ping・Web閲覧など）と、その全記録。</summary>
    public sealed class Comm
    {
        private readonly NetworkSystem net;
        public readonly int Id;
        public readonly string Kind, FromId, FromName, Target;
        public CommStatus Status = CommStatus.Running;
        public string Result = "通信中…", Body = "", HttpStatus = "";
        public double Started, FinishedAt;
        public readonly List<StepRecord> Records = new List<StepRecord>();
        public readonly List<string> Visited = new List<string>();
        public readonly List<string> Hops = new List<string>();
        public int Sent, Received, Lost, Retransmits;
        public uint ResolvedIp;
        public string TargetId => net.ByIp(ResolvedIp)?.Id ?? "";
        public bool Ok => Status == CommStatus.Ok;
        public double Elapsed => (Status == CommStatus.Running ? net.Now : FinishedAt) - Started;

        internal Comm(NetworkSystem net, int id, string kind, Node from, string target)
        {
            this.net = net; Id = id; Kind = kind; FromId = from.Id; FromName = from.Name; Target = target; Started = net.Now;
        }
        internal void Visit(string id) { if (!Visited.Contains(id)) Visited.Add(id); }
        internal void CountLost() => Lost++;
        internal void CountReceived() => Received++;
        internal void CountRetransmit() => Retransmits++;
        internal void Done(string result) => Finish(CommStatus.Ok, result);
        internal void Fail(string result) => Finish(CommStatus.Failed, result);
        private void Finish(CommStatus s, string result)
        {
            if (Status != CommStatus.Running) return;
            Status = s; Result = result; FinishedAt = net.Now;
            net.Finished(this);
        }
    }

    /// <summary>通信を始める入口。</summary>
    public static class CommSystem
    {
        private static void Record(NetworkSystem net, Node node, Comm c, Action<StepRecord> act)
        {
            var r = net.Begin(node, null, c.Id);
            act(r);
            net.End(node, r);
        }

        /// <summary>名前なら DNS で調べ、IP アドレスならそのまま使う。</summary>
        private static void Resolve(NetworkSystem net, Node node, Comm c, string target, Action<uint> then)
        {
            target = (target ?? "").Trim();
            if (target == "") { c.Fail("宛先が空"); return; }
            if (Ip.TryParse(target, out var ip)) { c.ResolvedIp = ip; then(ip); return; }
            if (!Ip.TryParse(node.Spec.dns, out var server)) { c.Fail("DNSサーバーが設定されていないので、名前「" + target + "」をIPアドレスに変換できない"); return; }
            var port = node.NewPort();
            var done = false;
            node.Udp[port] = (p, rec) =>
            {
                if (done) return;
                done = true;
                node.Udp.Remove(port);
                if (p.Proto == Proto.Icmp) { c.Fail("DNSサーバーに届かない：" + p.Summary); return; }
                rec.Add("DNSの回答：" + p.Data.Text, Verdict.Deliver);
                if (!Ip.TryParse(p.Data.Value, out var found)) { c.Fail("名前「" + target + "」はDNSに登録されていない（NXDOMAIN）"); return; }
                c.ResolvedIp = found;
                then(found);
            };
            void Ask(int left) => Record(net, node, c, rec =>
            {
                rec.Add("「" + target + "」のIPアドレスをDNSサーバー " + node.Spec.dns + " に問い合わせる", Verdict.Send);
                IpLayer.HostSend(net, node, new Packet
                {
                    Dst = server, Proto = Proto.Udp, SPort = port, DPort = ServerSystem.DnsPort, DataLen = 40,
                    Data = new Msg { Kind = "DNS", Name = target, Text = target + " の A レコードは？" }
                }, c.Id, rec, why => { if (!done) { done = true; node.Udp.Remove(port); c.Fail("DNSサーバーに問い合わせできない：" + why); } });
                net.After(2500, () =>
                {
                    if (done || c.Status != CommStatus.Running) return;
                    if (left > 0) Ask(left - 1);
                    else { done = true; node.Udp.Remove(port); c.Fail("DNSサーバー " + node.Spec.dns + " から回答が無い"); }
                });
            });
            Ask(1);
        }

        public static Comm Ping(NetworkSystem net, Node node, string target)
        {
            var c = net.NewComm("ping", node, target);
            Resolve(net, node, c, target, ip => Echo(net, node, c, ip, 64, 1, (p, ok) =>
            {
                if (p == null) c.Fail("応答が返ってこなかった（タイムアウト）");
                else if (ok) { c.Received++; c.Done("応答あり：" + Ip.Text(p.Src) + "　往復 " + c.Elapsed.ToString("0") + " ms　TTL=" + p.Ttl); }
                else c.Fail(Ip.Text(p.Src) + " からの通知：" + p.Summary);
            }));
            return c;
        }

        private static void Echo(NetworkSystem net, Node node, Comm c, uint ip, int ttl, int seq, Action<Packet, bool> then)
        {
            var id = node.NewPort();
            var done = false;
            void End(Packet p, bool ok) { if (done) return; done = true; node.IcmpWait.Remove(id); then(p, ok); }
            node.IcmpWait[id] = (p, rec) => End(p, p.Icmp == IcmpType.EchoReply);
            c.Sent++;
            Record(net, node, c, rec => IpLayer.HostSend(net, node, new Packet
            {
                Dst = ip, Proto = Proto.Icmp, Icmp = IcmpType.EchoRequest, IcmpId = id, IcmpSeq = seq, Ttl = ttl, DataLen = 32
            }, c.Id, rec, why => { if (!done) { done = true; node.IcmpWait.Remove(id); c.Fail(why); } }));
            net.After(6000, () => End(null, false));
        }

        public static Comm Traceroute(NetworkSystem net, Node node, string target)
        {
            var c = net.NewComm("traceroute", node, target);
            Resolve(net, node, c, target, ip =>
            {
                var silent = 0;
                void Probe(int ttl) => Echo(net, node, c, ip, ttl, ttl, (p, ok) =>
                {
                    if (p == null) { c.Hops.Add(ttl + "： ＊（応答なし）"); silent++; }
                    else
                    {
                        silent = 0;
                        c.Hops.Add(ttl + "： " + Ip.Text(p.Src) + "　" + (net.ByIp(p.Src)?.Name ?? ""));
                        if (ok) { c.Done(ttl + " ホップで " + Ip.Text(ip) + " に到達"); return; }
                        if (p.Icmp != IcmpType.TimeExceeded) { c.Fail(Ip.Text(p.Src) + " からの通知：" + p.Summary); return; }
                    }
                    if (silent >= 2) c.Fail("途中から応答が無い（" + (ttl - 1) + "ホップ目以降）");
                    else if (ttl >= 12) c.Fail("12ホップで届かなかった。同じ機器が繰り返し出ていれば、ルーティングループ");
                    else Probe(ttl + 1);
                });
                Probe(1);
            });
            return c;
        }

        public static Comm Dns(NetworkSystem net, Node node, string name)
        {
            var c = net.NewComm("DNS", node, name);
            if (Ip.TryParse(name, out _)) { c.Fail("IPアドレスではなく、名前（例：www.city.net）を入力する"); return c; }
            Resolve(net, node, c, name, ip => c.Done(name + " = " + Ip.Text(ip)));
            return c;
        }

        /// <summary>「http://名前/パス」「https://…」を開く。</summary>
        public static Comm Http(NetworkSystem net, Node node, string url)
        {
            url = (url ?? "").Trim();
            var tls = url.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
            var http = url.StartsWith("http://", StringComparison.OrdinalIgnoreCase);
            var rest = tls ? url.Substring(8) : http ? url.Substring(7) : url;
            var c = net.NewComm(tls ? "HTTPS" : "HTTP", node, url);
            if (!tls && !http && rest.Contains("://")) { c.Fail("http:// または https:// で始まるURLを入力する"); return c; }
            var slash = rest.IndexOf('/');
            var hostPort = slash >= 0 ? rest.Substring(0, slash) : rest;
            var path = slash >= 0 ? rest.Substring(slash) : "/";
            var host = hostPort;
            var port = tls ? ServerSystem.HttpsPort : ServerSystem.HttpPort;
            var colon = hostPort.IndexOf(':');
            if (colon >= 0)
            {
                host = hostPort.Substring(0, colon);
                if (!int.TryParse(hostPort.Substring(colon + 1), out port) || port < 1 || port > 65535) { c.Fail("ポート番号が正しくない"); return c; }
            }
            if (host == "") { c.Fail("URLが空"); return c; }
            Resolve(net, node, c, host, ip =>
            {
                var t = TcpSystem.Open(net, node, ip, port, c.Id);
                t.OnFail = c.Fail;
                void Get(StepRecord rec)
                {
                    rec.Add((tls ? "暗号化して" : "") + "HTTP要求「GET " + path + "」を送る", Verdict.Send);
                    c.Sent++;
                    t.Send(new Msg { Kind = "HTTP", Name = "GET " + path, Value = path, Encrypted = tls, Text = "GET " + path + " HTTP/1.1  Host: " + host }, 200, rec);
                }
                t.OnOpen = (x, rec) =>
                {
                    if (!tls) { Get(rec); return; }
                    rec.Add("TLS：ClientHelloを送り、暗号化の相談を始める", Verdict.Send);
                    t.Send(new Msg { Kind = "TLS", Name = "ClientHello", Text = "使える暗号の一覧、鍵交換の材料" }, 300, rec);
                };
                t.OnData = (x, m, rec) =>
                {
                    if (m.Kind == "TLS")
                    {
                        if (!string.Equals(m.Value, host, StringComparison.OrdinalIgnoreCase))
                        {
                            rec.Add("証明書の名前「" + m.Value + "」が接続先「" + host + "」と違う → 中止", Verdict.Drop);
                            c.Fail("証明書の名前が一致しない（なりすましの恐れ）");
                            t.Close(rec);
                            return;
                        }
                        rec.Add("証明書は「" + host + "」のもの。共通の鍵を作り、以後は暗号化する");
                        t.Send(new Msg { Kind = "TLS", Name = "Finished", Text = "鍵の確認" }, 100, rec);
                        Get(rec);
                        return;
                    }
                    c.Received++;
                    if (m.Part < m.Parts) return;
                    c.HttpStatus = m.Name; c.Body = m.Value;
                    rec.Add("応答をすべて受信：" + m.Name);
                    if (m.Name.StartsWith("200")) c.Done("表示成功（" + m.Name + "）"); else c.Fail("サーバーには届いたが " + m.Name);
                    t.Close(rec);
                };
                Record(net, node, c, t.Connect);
            });
            return c;
        }

        /// <summary>UDP で count 個を送りっぱなしにする。届いた数は受信側で数える。</summary>
        public static Comm UdpStream(NetworkSystem net, Node node, string target, int count)
        {
            var c = net.NewComm("UDP", node, target);
            if (count <= 0) { c.Fail("送信個数は1以上"); return c; }
            Resolve(net, node, c, target, ip =>
            {
                var port = node.NewPort();
                void Fail(string why) { node.Udp.Remove(port); c.Fail(why); }
                node.Udp[port] = (p, rec) => Fail(p.Summary);
                void Send(int i)
                {
                    if (c.Status != CommStatus.Running) return;
                    c.Sent++;
                    Record(net, node, c, rec => IpLayer.HostSend(net, node, new Packet
                    {
                        Dst = ip, Proto = Proto.Udp, SPort = port, DPort = ServerSystem.UdpDataPort, DataLen = TcpConnection.Mss,
                        Data = new Msg { Kind = "DATA", Name = i + "/" + count, Part = i, Parts = count, Text = "データ " + i + "/" + count }
                    }, c.Id, rec, why => { if (!why.Contains("輻輳")) Fail(why); }));
                    if (c.Status != CommStatus.Running) return;
                    if (i < count) net.After(6, () => Send(i + 1));
                    else net.After(4000, () =>
                    {
                        if (c.Status != CommStatus.Running) return;
                        node.Udp.Remove(port);
                        if (c.Received == 0) c.Fail("1個も届かなかった");
                        else c.Done(c.Sent + "個中 " + c.Received + "個が到着（" + (c.Sent - c.Received) + "個は失われたまま）");
                    });
                }
                Send(1);
            });
            return c;
        }

        /// <summary>TCP で count 個を送る。失われた分は再送される。</summary>
        public static Comm TcpTransfer(NetworkSystem net, Node node, string target, int count)
        {
            var c = net.NewComm("TCP", node, target);
            if (count <= 0) { c.Fail("送信個数は1以上"); return c; }
            Resolve(net, node, c, target, ip =>
            {
                var t = TcpSystem.Open(net, node, ip, ServerSystem.TcpDataPort, c.Id);
                t.OnFail = c.Fail;
                t.OnOpen = (x, rec) =>
                {
                    for (var i = 1; i <= count; i++)
                    {
                        c.Sent++;
                        t.Send(new Msg { Kind = "DATA", Name = i + "/" + count, Part = i, Parts = count, Text = "データ " + i + "/" + count }, TcpConnection.Mss, rec);
                    }
                };
                t.OnData = (x, m, rec) =>
                {
                    c.Done(count + "個すべて到着　再送 " + c.Retransmits + "回　" + c.Elapsed.ToString("0") + " ms");
                    t.Close(rec);
                };
                Record(net, node, c, t.Connect);
            });
            return c;
        }

        public static Comm Dhcp(NetworkSystem net, Node node)
        {
            var c = net.NewComm("DHCP", node, "ブロードキャスト");
            var spec = node.Spec;
            if (!spec.power) { c.Fail(node.Name + "の電源が切れている"); return c; }
            var mac = spec.Mac(0);
            spec.ports[0].ip = ""; spec.gateway = ""; spec.dns = "";
            net.ConfigChanged();
            void Fail(string why) { node.Udp.Remove(ServerSystem.DhcpClientPort); c.Fail(why); }
            void Say(string type, DhcpOffer o, StepRecord rec) => IpLayer.HostSend(net, node, new Packet
            {
                Dst = Ip.Broadcast, Proto = Proto.Udp, SPort = ServerSystem.DhcpClientPort, DPort = ServerSystem.DhcpServerPort, DataLen = 240,
                Data = new Msg { Kind = "DHCP", Name = type, Text = type == "DISCOVER" ? "アドレスを貸してください" : Ip.Text(o.Address) + " を使います", Dhcp = new DhcpOffer { Type = type, ClientMac = mac, Address = o?.Address ?? 0, Server = o?.Server ?? 0 } }
            }, c.Id, rec, Fail);
            var asked = false;
            node.Udp[ServerSystem.DhcpClientPort] = (p, rec) =>
            {
                var d = p.Data?.Dhcp;
                if (d == null || d.ClientMac != mac) { rec.Add("他の端末宛てのDHCPなので無視", Verdict.Discard); return; }
                if (d.Type == "OFFER" && !asked)
                {
                    asked = true;
                    rec.Add("DHCP OFFER：" + Ip.Text(d.Address) + " の提案を受ける → REQUESTで正式に頼む", Verdict.Reply);
                    Say("REQUEST", d, rec);
                }
                else if (d.Type == "ACK" && c.Status == CommStatus.Running)
                {
                    spec.ports[0].ip = Ip.Text(d.Address); spec.ports[0].prefix = d.Prefix;
                    spec.gateway = d.Gateway == 0 ? "" : Ip.Text(d.Gateway); spec.dns = d.Dns == 0 ? "" : Ip.Text(d.Dns);
                    node.Udp.Remove(ServerSystem.DhcpClientPort);
                    rec.Add("DHCP ACK：" + Ip.Text(d.Address) + "/" + d.Prefix + " を自分に設定", Verdict.Deliver);
                    c.Done("IPアドレス " + Ip.Text(d.Address) + "/" + d.Prefix + " を取得");
                }
            };
            Record(net, node, c, rec =>
            {
                rec.Add("DHCP DISCOVER：「アドレスをください」とLAN全体に呼びかける", Verdict.Send);
                Say("DISCOVER", null, rec);
            });
            net.After(5000, () => { if (c.Status != CommStatus.Running) return; Fail("DHCPサーバーから応答が無い"); });
            return c;
        }

        /// <summary>防衛ミッション用：1つの送信元が多数のポートへ順に接続を試みる（ポートスキャン）。</summary>
        public static Comm PortScan(NetworkSystem net, Node node, string target, int[] ports)
        {
            var c = net.NewComm("ポートスキャン", node, target);
            if (ports == null || ports.Length == 0) { c.Fail("調べるポートが無い"); return c; }
            Resolve(net, node, c, target, ip =>
            {
                var left = ports.Length;
                void Next(int i)
                {
                    if (i >= ports.Length) return;
                    var t = TcpSystem.Open(net, node, ip, ports[i], c.Id);
                    c.Sent++;
                    void End() { if (--left == 0) { if (c.Received > 0) c.Done(c.Received + "個の開いたポートを発見された"); else c.Fail("開いているポートは見つからなかった"); } }
                    t.OnOpen = (x, rec) => { c.Received++; End(); t.Close(rec); };
                    t.OnFail = _ => End();
                    Record(net, node, c, t.Connect);
                    net.After(8, () => Next(i + 1));
                }
                Next(0);
            });
            return c;
        }
    }
}
