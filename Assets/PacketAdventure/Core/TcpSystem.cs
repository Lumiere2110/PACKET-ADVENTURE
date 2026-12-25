using System;
using System.Collections.Generic;
using System.Linq;

namespace PacketAdventure.Net
{
    /// <summary>
    /// TCP の1本の接続。3ウェイハンドシェイク・シーケンス番号・確認応答・送信ウィンドウ・再送・切断を行う。
    /// 省略しているもの：輻輳制御（ウィンドウは固定）、受信ウィンドウの通知、乱数の初期シーケンス番号。
    /// </summary>
    public sealed class TcpConnection
    {
        public const int Mss = 1000;
        private sealed class Item { public int Seq, Len, Tries; public TcpFlags Flags; public Msg Data; public double SentAt = -1; }

        private readonly NetworkSystem net;
        public readonly Node Node;
        public readonly uint RemoteIp;
        public readonly int LocalPort, RemotePort, CommId;
        public string State = "CLOSED";
        public string Stage = "";
        private readonly List<Item> outbox = new List<Item>();
        private readonly SortedDictionary<int, Packet> early = new SortedDictionary<int, Packet>();
        private int next, una, expect = -1, dup;
        private bool finSent, finSeen;
        internal Action<TcpConnection, StepRecord> OnOpen;
        internal Action<TcpConnection, Msg, StepRecord> OnData;
        internal Action<string> OnFail;

        internal TcpConnection(NetworkSystem net, Node node, uint remote, int local, int remotePort, int commId, int isn)
        {
            this.net = net; Node = node; RemoteIp = remote; LocalPort = local; RemotePort = remotePort; CommId = commId;
            next = una = isn;
            node.Tcp.Add(this);
            if (node.Tcp.Count > 40) node.Tcp.RemoveAll(c => c.State == "CLOSED" && c != this);
        }

        internal void Connect(StepRecord rec) { State = "SYN_SENT"; Queue(TcpFlags.Syn, 1, null); Pump(rec); }

        internal void Send(Msg m, int bytes, StepRecord rec) { Queue(TcpFlags.Psh, bytes, m); Pump(rec); }
        internal void Close(StepRecord rec)
        {
            if (finSent || State == "CLOSED") return;
            finSent = true;
            State = "FIN_WAIT";
            Queue(TcpFlags.Fin, 1, null);
            Pump(rec);
        }

        private void Queue(TcpFlags flags, int len, Msg m) { outbox.Add(new Item { Seq = next, Len = len, Flags = flags, Data = m }); next += len; }

        private void Pump(StepRecord rec)
        {
            var window = Math.Max(1, Node.Spec.tcpWindow);
            foreach (var it in outbox.ToList())
            {
                if (it.SentAt >= 0) { if (--window <= 0) return; continue; }
                if (window <= 0) return;
                Transmit(it, rec);
                if ((it.Flags & TcpFlags.Syn) != 0) return;
                window--;
            }
        }

        private void Transmit(Item it, StepRecord rec)
        {
            it.SentAt = net.Now;
            it.Tries++;
            var stamp = it.Tries;
            var flags = it.Flags | (expect >= 0 ? TcpFlags.Ack : 0);
            Emit(flags, it.Seq, it.Data, (it.Flags & (TcpFlags.Syn | TcpFlags.Fin)) != 0 ? 0 : it.Len, rec);
            net.After(700 * Math.Pow(2, it.Tries - 1), () =>
            {
                if (!outbox.Contains(it) || it.Tries != stamp || State == "CLOSED") return;
                var r = net.Begin(Node, null, CommId);
                if (it.Tries >= 7)
                {
                    r.Add("何度再送しても確認応答が来ない → 接続をあきらめる", Verdict.Drop);
                    Kill("相手から確認応答が来ない（タイムアウト）");
                }
                else
                {
                    r.Add("確認応答が来ないので再送する（" + it.Tries + "回目）：シーケンス番号 " + it.Seq, Verdict.Send);
                    net.Comm(CommId)?.CountRetransmit();
                    Transmit(it, r);
                }
                net.End(Node, r);
            });
        }

        private void Emit(TcpFlags flags, int seq, Msg data, int len, StepRecord rec) =>
            IpLayer.HostSend(net, Node, new Packet
            {
                Dst = RemoteIp, Proto = Proto.Tcp, SPort = LocalPort, DPort = RemotePort, Flags = flags, Seq = seq, Ack = Math.Max(0, expect), Data = data, DataLen = len
            }, CommId, rec, why => { if (State == "SYN_SENT") Kill(why); });

        internal void Receive(Packet p, StepRecord rec)
        {
            if ((p.Flags & TcpFlags.Rst) != 0)
            {
                if (State == "CLOSED") return;
                rec.Add("RSTを受信：接続を拒否された", Verdict.Drop);
                Kill("接続を拒否された（RST：そのポートで待つサービスが無い）");
                return;
            }

            if ((p.Flags & TcpFlags.Ack) != 0) Acked(p, rec);

            if ((p.Flags & TcpFlags.Syn) != 0)
            {
                if (expect < 0)
                {
                    if (State == "SYN_SENT")
                    {
                        if ((p.Flags & TcpFlags.Ack) == 0 || una != next) { rec.Add("SYNに対する正しいACKが無いので無視", Verdict.Discard); return; }
                        expect = p.Seq + 1;
                        State = "ESTABLISHED";
                        rec.Add("SYN+ACKを受信 → ACKを返して接続確立（3ウェイハンドシェイク完了）", Verdict.Reply);
                        Emit(TcpFlags.Ack, next, null, 0, rec);
                        OnOpen?.Invoke(this, rec);
                    }
                    else
                    {
                        expect = p.Seq + 1;
                        State = "SYN_RCVD";
                        rec.Add("SYN（接続要求）を受信 → SYN+ACKを返す", Verdict.Reply);
                        Queue(TcpFlags.Syn, 1, null);
                        Pump(rec);
                    }
                }
                else if (State != "SYN_RCVD")
                {
                    rec.Add("再送されたSYNを受信 → ACKを返す", Verdict.Reply);
                    Emit(TcpFlags.Ack, next, null, 0, rec);
                }
                return;
            }
            if (expect < 0) { rec.Add("接続確立前のパケットなので無視", Verdict.Discard); return; }

            var len = p.DataLen + ((p.Flags & TcpFlags.Fin) != 0 ? 1 : 0);
            if (len == 0) { Pump(rec); return; }
            if (p.Seq > expect)
            {
                if (early.Count < 64 || early.ContainsKey(p.Seq)) early[p.Seq] = p;
                rec.Add("順番が飛んでいる（" + expect + " を待っているのに " + p.Seq + " が来た）→ 取っておき、" + expect + " をもう一度要求", Verdict.Reply);
                Emit(TcpFlags.Ack, next, null, 0, rec);
                return;
            }
            if (p.Seq < expect)
            {
                rec.Add("受信済みのデータがまた届いた → 確認応答だけ返す", Verdict.Reply);
                Emit(TcpFlags.Ack, next, null, 0, rec);
                return;
            }
            var ready = new List<Packet>();
            Accept(p, ready);
            while (early.Count > 0 && early.First().Key <= expect)
            {
                var e = early.First().Value;
                early.Remove(early.First().Key);
                if (e.Seq == expect) Accept(e, ready);
            }
            rec.Add("データを受信（シーケンス番号 " + p.Seq + "）→ 次は " + expect + " が欲しいと確認応答", Verdict.Deliver);
            Emit(TcpFlags.Ack, next, null, 0, rec);
            foreach (var r in ready)
            {
                if (r.Data != null) OnData?.Invoke(this, r.Data, rec);
                if ((r.Flags & TcpFlags.Fin) != 0)
                {
                    rec.Add("FINを受信：相手は送信を終えた");
                    finSeen = true;
                    if (!finSent) Close(rec);
                }
            }
            CheckClosed(rec);
            if (State != "CLOSED") Pump(rec);
        }

        private void Accept(Packet p, List<Packet> ready)
        {
            expect = p.Seq + p.DataLen + ((p.Flags & TcpFlags.Fin) != 0 ? 1 : 0);
            ready.Add(p);
        }

        private void Acked(Packet p, StepRecord rec)
        {
            if (p.Ack > una && p.Ack <= next)
            {
                una = p.Ack; dup = 0;
                outbox.RemoveAll(i => i.SentAt >= 0 && i.Seq + i.Len <= una);
                if (State == "SYN_RCVD") { State = "ESTABLISHED"; rec.Add("ACKを受信 → 接続確立（3ウェイハンドシェイク完了）", Verdict.Deliver); }
                else if ((p.Flags & TcpFlags.Syn) == 0 && p.DataLen == 0) rec.Add("確認応答を受信：" + una + " の手前まで届いた", Verdict.Deliver);
                CheckClosed(rec);
            }
            else if (p.Ack == una && p.DataLen == 0 && (p.Flags & (TcpFlags.Syn | TcpFlags.Fin)) == 0)
            {
                var first = outbox.FirstOrDefault(i => i.SentAt >= 0);
                if (first == null) return;
                rec.Add("同じ確認応答がまた来た（" + p.Ack + "）", Verdict.Deliver);
                if (++dup != 3) return;
                rec.Add("3回重複した → " + first.Seq + " は失われたと判断し、すぐ再送（高速再送）", Verdict.Send);
                net.Comm(CommId)?.CountRetransmit();
                Transmit(first, rec);
            }
        }

        private void CheckClosed(StepRecord rec)
        {
            if (State == "CLOSED" || !finSent || !finSeen || outbox.Count > 0) return;
            State = "CLOSED";
            rec.Add("接続を終了した");
        }

        internal void Abort(StepRecord rec, string why) { if (State == "CLOSED") return; rec.Add("接続を中止", Verdict.Drop); Kill("届かなかった：" + why); }
        private void Kill(string why) { if (State == "CLOSED") return; State = "CLOSED"; outbox.Clear(); OnFail?.Invoke(why); }
    }

    public static class TcpSystem
    {
        internal static void Receive(NetworkSystem net, Node node, Packet p, int commId, StepRecord rec)
        {
            var c = node.Tcp.LastOrDefault(t => t.RemoteIp == p.Src && t.RemotePort == p.SPort && t.LocalPort == p.DPort);
            if (c != null && c.State == "CLOSED" && (p.Flags & (TcpFlags.Syn | TcpFlags.Ack)) == TcpFlags.Syn)
            {
                node.Tcp.Remove(c);
                c = null;
            }
            if (c != null) { c.Receive(p, rec); return; }
            if ((p.Flags & TcpFlags.Rst) != 0) return;
            if ((p.Flags & (TcpFlags.Syn | TcpFlags.Ack)) == TcpFlags.Syn && ServerSystem.Listens(node.Spec, p.DPort))
            {
                c = new TcpConnection(net, node, p.Src, p.DPort, p.SPort, commId, 5000) { State = "LISTEN", OnData = (t, m, r) => ServerSystem.ReceiveTcp(net, node, t, m, r) };
                c.Receive(p, rec);
                return;
            }
            rec.Add("TCPポート " + p.DPort + " で待っているサービスが無い → RSTで拒否", Verdict.Drop);
            IpLayer.HostSend(net, node, new Packet { Dst = p.Src, Proto = Proto.Tcp, SPort = p.DPort, DPort = p.SPort, Flags = TcpFlags.Rst | TcpFlags.Ack, Ack = p.Seq + 1 }, commId, rec);
        }

        internal static TcpConnection Open(NetworkSystem net, Node node, uint ip, int port, int commId) =>
            new TcpConnection(net, node, ip, node.NewPort(), port, commId, 1000);
    }

    /// <summary>サーバーのサービス（DNS・DHCP・HTTP・HTTPS・データ受信）。</summary>
    public static class ServerSystem
    {
        public const int DnsPort = 53, DhcpServerPort = 67, DhcpClientPort = 68, HttpPort = 80, HttpsPort = 443, UdpDataPort = 9000, TcpDataPort = 9001;

        public static bool Listens(DeviceSpec s, int port) =>
            (port == HttpPort && s.http) || (port == HttpsPort && s.https) || (port == TcpDataPort && s.receiver);

        internal static bool ReceiveUdp(NetworkSystem net, Node node, Packet p, int commId, StepRecord rec, Action<Packet> reply)
        {
            var s = node.Spec;
            if (p.DPort == UdpDataPort && s.receiver)
            {
                var label = p.Data != null ? p.Data.Part + "/" + p.Data.Parts + " " : "";
                rec.Add("UDPデータ " + label + "を受信（確認応答は返さない）", Verdict.Deliver);
                net.Comm(commId)?.CountReceived();
                return true;
            }
            if (p.DPort == DnsPort && s.dnsServer)
            {
                var name = (p.Data?.Name ?? "").Trim().TrimEnd('.').ToLowerInvariant();
                var z = s.zone.Find(r => (r.name ?? "").Trim().TrimEnd('.').ToLowerInvariant() == name);
                rec.Add("DNSの問い合わせ「" + name + "」→ " + (z != null ? "Aレコード " + z.ip + " を回答" : "登録が無い（NXDOMAIN）と回答"), Verdict.Reply);
                reply(new Packet
                {
                    Proto = Proto.Udp, SPort = DnsPort, DPort = p.SPort, DataLen = 60,
                    Data = new Msg { Kind = "DNS", Name = name, Value = z?.ip ?? "", Text = z != null ? name + " の A レコード = " + z.ip : name + " は存在しない (NXDOMAIN)" }
                });
                return true;
            }
            if (p.DPort == DhcpServerPort && s.dhcpServer) { Dhcp(net, node, p, commId, rec); return true; }
            return false;
        }

        private static void Dhcp(NetworkSystem net, Node node, Packet p, int commId, StepRecord rec)
        {
            var d = p.Data?.Dhcp;
            if (d == null || (d.Type != "DISCOVER" && d.Type != "REQUEST")) return;
            var cfg = node.Spec.dhcp;
            var self = IpLayer.PortIp(node, 0);
            if (self == 0) { rec.Add("DHCP：自分のIPアドレスが設定されていないので応答できない", Verdict.Drop); return; }
            if (d.Type == "REQUEST" && d.Server != self) { rec.Add("別のDHCPサーバーが選ばれたので何もしない", Verdict.Discard); return; }
            if (!Ip.TryParse(cfg.start, out var from) || !Ip.TryParse(cfg.end, out var to) || from > to || cfg.prefix < 1 || cfg.prefix > 30)
            {
                rec.Add("DHCP：貸し出し範囲の設定がおかしいので応答できない", Verdict.Drop);
                return;
            }
            Ip.TryParse(cfg.gateway, out var gw); Ip.TryParse(cfg.dns, out var dns);
            var lease = node.Leases.Find(l => l.Mac == d.ClientMac);
            if (lease != null && (lease.Ip < from || lease.Ip > to)) { node.Leases.Remove(lease); lease = null; }
            uint assigned = 0;
            if (d.Type == "REQUEST")
            {
                if (d.Address >= from && d.Address <= to && d.Address != 0 && d.Address != Ip.Broadcast && d.Address != self &&
                    node.Leases.All(l => l.Ip != d.Address || l.Mac == d.ClientMac))
                {
                    assigned = d.Address;
                    if (lease != null) lease.Ip = assigned;
                    else node.Leases.Add(new Lease { Mac = d.ClientMac, Ip = assigned });
                }
                else if (lease != null) assigned = lease.Ip;
                else { rec.Add("DHCP：要求されたアドレスはすでに使われている", Verdict.Drop); return; }
            }
            else
            {
                if (lease != null) assigned = lease.Ip;
                else
                {
                    for (ulong ip = from; ip <= to; ip++)
                    {
                        var x = (uint)ip;
                        if (x != 0 && x != Ip.Broadcast && x != self && node.Leases.All(l => l.Ip != x)) { assigned = x; break; }
                    }
                    if (assigned == 0) { rec.Add("DHCP：貸し出せるアドレスが残っていない", Verdict.Drop); return; }
                }
            }
            var type = d.Type == "DISCOVER" ? "OFFER" : "ACK";
            rec.Add("DHCP " + d.Type + " を受信 → " + type + "：" + Ip.Text(assigned) + "/" + cfg.prefix + (type == "OFFER" ? " を提案" : " の貸し出しを確定"), Verdict.Reply);
            IpLayer.HostSend(net, node, new Packet
            {
                Src = self, Dst = Ip.Broadcast, Proto = Proto.Udp, SPort = DhcpServerPort, DPort = DhcpClientPort, DataLen = 240,
                Data = new Msg
                {
                    Kind = "DHCP", Name = type, Text = "IP " + Ip.Text(assigned) + "/" + cfg.prefix + "、GW " + cfg.gateway + "、DNS " + cfg.dns,
                    Dhcp = new DhcpOffer { Type = type, ClientMac = d.ClientMac, Address = assigned, Prefix = cfg.prefix, Gateway = gw, Dns = dns, Server = self }
                }
            }, commId, rec);
        }

        internal static void ReceiveTcp(NetworkSystem net, Node node, TcpConnection c, Msg m, StepRecord rec)
        {
            var s = node.Spec;
            if (c.LocalPort == TcpDataPort)
            {
                net.Comm(c.CommId)?.CountReceived();
                if (m.Part == m.Parts)
                {
                    rec.Add("全 " + m.Parts + " 個を順番どおりに受け取った", Verdict.Deliver);
                    c.Send(new Msg { Kind = "DATA", Name = "受領", Text = m.Parts + "個すべて受領" }, 40, rec);
                }
                return;
            }
            if (m.Kind == "TLS")
            {
                if (m.Name != "ClientHello") { rec.Add("TLSの鍵が揃った。ここからは暗号化して通信する"); return; }
                rec.Add("TLS：ClientHelloを受信 → 証明書（" + s.certName + "）を提示", Verdict.Reply);
                c.Send(new Msg { Kind = "TLS", Name = "ServerHello", Value = s.certName, Text = "サーバー証明書：" + s.certName + "、鍵交換の材料" }, 900, rec);
                return;
            }
            var page = s.pages.Find(p => p.path == m.Value);
            var status = page != null ? "200 OK" : "404 Not Found";
            var body = page != null ? page.body : "ページが見つからない";
            var parts = page != null ? Math.Max(1, page.segments) : 1;
            rec.Add((m.Encrypted ? "暗号を解いてHTTP要求を読む：" : "HTTP要求：") + "GET " + m.Value + " → " + status, Verdict.Reply);
            for (var i = 1; i <= parts; i++)
                c.Send(new Msg { Kind = "HTTP", Name = status, Encrypted = m.Encrypted, Part = i, Parts = parts, Text = "HTTP/1.1 " + status + " (" + i + "/" + parts + ") " + body, Value = body }, TcpConnection.Mss, rec);
        }
    }
}
