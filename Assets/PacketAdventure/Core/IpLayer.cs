using System;
using System.Collections.Generic;
using System.Linq;

namespace PacketAdventure.Net
{
    /// <summary>L3 の共通処理（ARP・送信・端末としての受信）。ルーターの転送は <see cref="RouterSystem"/>。</summary>
    public static class IpLayer
    {
        public static void Receive(NetworkSystem net, Node node, int port, Frame frame, StepRecord rec)
        {
            var spec = node.Spec;
            var mac = spec.Mac(port);
            if (frame.Vlan != 0) { rec.Add("VLANタグ付きフレームは理解できないので破棄", Verdict.Drop); return; }
            if (frame.Dst != mac && frame.Dst != Frame.BroadcastMac)
            {
                rec.Add("宛先MACが自分（" + mac + "）ではないので破棄", Verdict.Discard);
                return;
            }
            if (frame.Arp != null) { ReceiveArp(net, node, port, frame, rec); return; }

            var p = frame.Ip;
            if (spec.IsRouter) { RouterSystem.Receive(net, node, port, frame, rec); return; }
            if (p.Dst != Ip.Broadcast && !IsSubnetBroadcast(node, port, p.Dst) && !Owns(node, p.Dst))
            {
                rec.Add("宛先IP " + Ip.Text(p.Dst) + " は自分ではないので破棄（端末は中継しない）", Verdict.Drop);
                return;
            }
            Deliver(net, node, p, frame.CommId, rec);
        }

        public static bool Owns(Node node, uint ip) => node.Spec.ports.Any(p => p.enabled && Ip.TryParse(p.ip, out var x) && x == ip);
        public static uint PortIp(Node node, int port) => port >= 0 && port < node.Spec.ports.Count && Ip.TryParse(node.Spec.ports[port].ip, out var x) ? x : 0;
        internal static bool IsSubnetBroadcast(Node node, int port, uint ip)
        {
            if (port < 0 || port >= node.Spec.ports.Count) return false;
            var ps = node.Spec.ports[port];
            if (ps.prefix < 1 || ps.prefix > 30 || !Ip.TryParse(ps.ip, out var own)) return false;
            var mask = Ip.Mask(ps.prefix);
            return ip == ((own & mask) | ~mask);
        }

        private static void ReceiveArp(NetworkSystem net, Node node, int port, Frame frame, StepRecord rec)
        {
            var a = frame.Arp;
            var mine = PortIp(node, port);
            if (a.Reply)
            {
                if (a.SenderIp != 0 && !string.IsNullOrEmpty(a.SenderMac)) Learn(node, a.SenderIp, a.SenderMac, port);
                rec.Add("ARP応答を受信：" + Ip.Text(a.SenderIp) + " のMACは " + a.SenderMac + " と記録", Verdict.Info);
                if (node.ArpWait.TryGetValue(a.SenderIp, out var waiting))
                {
                    node.ArpWait.Remove(a.SenderIp);
                    rec.Add("待たせていたパケットを送り出す", Verdict.Send);
                    foreach (var w in waiting) w(a.SenderMac);
                }
                return;
            }
            if (mine == 0 || a.TargetIp != mine)
            {
                rec.Add("ARP要求の " + Ip.Text(a.TargetIp) + " は自分ではないので無視", Verdict.Discard);
                return;
            }
            if (a.SenderIp != 0 && !string.IsNullOrEmpty(a.SenderMac)) Learn(node, a.SenderIp, a.SenderMac, port);
            var reply = new Frame
            {
                Src = node.Spec.Mac(port), Dst = a.SenderMac, CommId = frame.CommId,
                Arp = new Arp { Reply = true, SenderIp = mine, SenderMac = node.Spec.Mac(port), TargetIp = a.SenderIp, TargetMac = a.SenderMac }
            };
            rec.Add("「" + Ip.Text(mine) + " は私」と自分のMACアドレスをARPで応答", Verdict.Reply);
            var err = net.Transmit(node, port, reply);
            if (err != null) rec.Add("送信失敗：" + err, Verdict.Drop);
        }

        private static void Learn(Node node, uint ip, string mac, int port)
        {
            node.ArpTable.RemoveAll(e => e.Ip == ip);
            node.ArpTable.Add(new ArpEntry { Ip = ip, Mac = mac, Port = port });
        }

        /// <summary>端末から IP パケットを送る。宛先が同じ LAN なら直接、違えばデフォルトゲートウェイへ。</summary>
        internal static bool HostSend(NetworkSystem net, Node node, Packet p, int commId, StepRecord rec, Action<string> onError = null)
        {
            var spec = node.Spec;
            void Error(string why) { rec.Add("送信できない：" + why, Verdict.Drop); onError?.Invoke(why); }
            if (!spec.power) { Error(node.Name + "の電源が切れている"); return false; }
            var own = PortIp(node, 0);
            if (Ip.InCidr(p.Dst, "127.0.0.0/8") || (own != 0 && p.Dst == own))
            {
                p.Src = Ip.InCidr(p.Dst, "127.0.0.0/8") ? p.Dst : own;
                var copy = p.Copy();
                rec.Add(p.Summary + " を自分自身（ループバック）へ送信", Verdict.Send);
                net.After(0.5, () =>
                {
                    if (!spec.power) return;
                    var f = new Frame { Src = spec.Mac(0), Dst = spec.Mac(0), Ip = copy, CommId = commId };
                    var r = net.Begin(node, f, commId, "lo");
                    Deliver(net, node, copy, commId, r);
                    net.End(node, r);
                });
                return true;
            }
            if (p.Dst == Ip.Broadcast)
            {
                if (p.Src == 0) p.Src = own;
                var f = new Frame { Src = spec.Mac(0), Dst = Frame.BroadcastMac, Ip = p, CommId = commId };
                var e = net.Transmit(node, 0, f);
                if (e != null) { Error(e); return false; }
                rec.Add(p.Summary + " をLAN全体へブロードキャスト", Verdict.Send);
                return true;
            }
            if (own == 0) { Error("自分のIPアドレスが設定されていない"); return false; }
            p.Src = own;
            if (IsSubnetBroadcast(node, 0, p.Dst))
            {
                var f = new Frame { Src = spec.Mac(0), Dst = Frame.BroadcastMac, Ip = p, CommId = commId };
                var e = net.Transmit(node, 0, f);
                if (e != null) { Error(e); return false; }
                rec.Add(p.Summary + " をLAN全体へブロードキャスト（" + Ip.Text(p.Dst) + "）", Verdict.Send);
                return true;
            }
            var prefix = spec.ports[0].prefix;
            uint next;
            if (Ip.Same(own, p.Dst, prefix))
            {
                next = p.Dst;
                rec.Add("宛先 " + Ip.Text(p.Dst) + " は同じネットワーク（/" + prefix + "）→ 直接届ける");
            }
            else
            {
                if (!Ip.TryParse(spec.gateway, out next)) { Error("宛先は別のネットワークだが、デフォルトゲートウェイが設定されていない"); return false; }
                if (!Ip.Same(own, next, prefix)) { Error("デフォルトゲートウェイ " + spec.gateway + " が自分と同じネットワークにいない"); return false; }
                rec.Add("宛先 " + Ip.Text(p.Dst) + " は別のネットワーク → デフォルトゲートウェイ " + spec.gateway + " に任せる");
            }
            return Resolve(net, node, 0, next, p, commId, rec, onError);
        }

        /// <summary>次に渡す相手の MAC アドレスを ARP で調べて送る。</summary>
        internal static bool Resolve(NetworkSystem net, Node node, int port, uint next, Packet p, int commId, StepRecord rec, Action<string> onError)
        {
            void Send(string mac)
            {
                if (mac == null) { onError?.Invoke(Ip.Text(next) + " からARP応答が無い"); return; }
                var err = net.Transmit(node, port, new Frame { Src = node.Spec.Mac(port), Dst = mac, Ip = p, CommId = commId });
                if (err != null)
                {
                    var r = net.Begin(node, null, commId);
                    r.Add("送信できない：" + err, Verdict.Drop);
                    net.End(node, r);
                    onError?.Invoke(err);
                }
            }
            var known = node.ArpTable.Find(e => e.Ip == next && e.Port == port);
            if (known != null)
            {
                var err = net.Transmit(node, port, new Frame { Src = node.Spec.Mac(port), Dst = known.Mac, Ip = p, CommId = commId });
                if (err != null) { rec.Add("送信できない：" + err, Verdict.Drop); onError?.Invoke(err); return false; }
                rec.Add(p.Summary + " を " + known.Mac + " 宛てのフレームに入れて送信", node.Spec.IsRouter ? Verdict.Forward : Verdict.Send);
                return true;
            }
            if (node.ArpWait.TryGetValue(next, out var list)) { list.Add(Send); rec.Add(Ip.Text(next) + " のMACアドレスを調べている間、待たせる"); return true; }
            var req = new Frame
            {
                Src = node.Spec.Mac(port), Dst = Frame.BroadcastMac, CommId = commId,
                Arp = new Arp { SenderIp = PortIp(node, port), SenderMac = node.Spec.Mac(port), TargetIp = next }
            };
            var e2 = net.Transmit(node, port, req);
            if (e2 != null) { rec.Add("送信できない：" + e2, Verdict.Drop); onError?.Invoke(e2); return false; }
            rec.Add(Ip.Text(next) + " のMACアドレスを知らない → ARPで「誰？」と全員に聞く", Verdict.Send);
            var waiting = new List<Action<string>> { Send };
            node.ArpWait[next] = waiting;
            var tries = 1;
            void Retry()
            {
                if (!node.ArpWait.TryGetValue(next, out var w) || w != waiting) return;
                var r = net.Begin(node, null, commId);
                if (tries++ < 5)
                {
                    r.Add("ARPの返事が無いので、もう一度聞く（" + tries + "回目）", Verdict.Send);
                    var err = net.Transmit(node, port, req);
                    if (err != null)
                    {
                        node.ArpWait.Remove(next);
                        r.Add("送信できない：" + err, Verdict.Drop);
                        net.End(node, r);
                        foreach (var cb in waiting) cb(null);
                        return;
                    }
                    net.End(node, r);
                    net.After(400, Retry);
                    return;
                }
                node.ArpWait.Remove(next);
                r.Add(Ip.Text(next) + " からARP応答が無い（その機器がいない・つながっていない）", Verdict.Drop);
                net.End(node, r);
                foreach (var cb in waiting) cb(null);
            }
            net.After(400, Retry);
            return true;
        }

        /// <summary>自分宛てのパケットを上の層へ渡す。</summary>
        internal static void Deliver(NetworkSystem net, Node node, Packet p, int commId, StepRecord rec)
        {
            void Reply(Packet r)
            {
                r.Dst = p.Src;
                if (node.Spec.IsRouter) RouterSystem.Originate(net, node, r, commId, rec, p.Dst);
                else HostSend(net, node, r, commId, rec);
            }
            var isBroadcast = p.Dst == Ip.Broadcast || IsSubnetBroadcast(node, 0, p.Dst);
            switch (p.Proto)
            {
                case Proto.Icmp:
                    if (p.Icmp == IcmpType.EchoRequest)
                    {
                        if (p.Src == 0) { rec.Add("送信元IPが無いエコー要求なので無視", Verdict.Discard); return; }
                        rec.Add("ping（エコー要求）を受信 → エコー応答を返す", Verdict.Reply);
                        Reply(new Packet { Proto = Proto.Icmp, Icmp = IcmpType.EchoReply, IcmpId = p.IcmpId, IcmpSeq = p.IcmpSeq, DataLen = p.DataLen });
                        if (rec.Verdict != Verdict.Drop) rec.Verdict = Verdict.Reply;
                        return;
                    }
                    var id = p.IsIcmpError && p.Original != null ? (p.Original.Proto == Proto.Icmp ? p.Original.IcmpId : p.Original.SPort) : p.IcmpId;
                    rec.Add(p.Summary + " を " + Ip.Text(p.Src) + " から受信", Verdict.Deliver);
                    if (p.IsIcmpError && p.Original != null && p.Original.Proto == Proto.Tcp)
                    {
                        foreach (var t in node.Tcp.ToList())
                            if (t.LocalPort == id && t.RemoteIp == p.Original.Dst && t.RemotePort == p.Original.DPort) t.Abort(rec, p.Summary);
                    }
                    else if (p.IsIcmpError && p.Original != null && p.Original.Proto == Proto.Udp)
                    {
                        if (node.Udp.TryGetValue(id, out var u)) u(p, rec);
                    }
                    else if (node.IcmpWait.TryGetValue(id, out var w)) w(p, rec);
                    return;
                case Proto.Udp:
                    if (node.Udp.TryGetValue(p.DPort, out var handler)) { handler(p, rec); return; }
                    if (ServerSystem.ReceiveUdp(net, node, p, commId, rec, Reply)) return;
                    if (isBroadcast) { rec.Add("自分には関係のないブロードキャストなので無視", Verdict.Discard); return; }
                    rec.Add("UDPポート " + p.DPort + " で待っているサービスが無い → 到達不能を通知", Verdict.Drop);
                    Reply(new Packet { Proto = Proto.Icmp, Icmp = IcmpType.PortUnreachable, Original = p.Copy() });
                    return;
                case Proto.Tcp:
                    if (isBroadcast) { rec.Add("ブロードキャスト宛てのTCPは受け付けない", Verdict.Discard); return; }
                    if (node.Spec.IsRouter) { rec.Add("この機器はTCPサービスを提供していない", Verdict.Drop); return; }
                    TcpSystem.Receive(net, node, p, commId, rec);
                    return;
            }
        }
    }

    /// <summary>ルーティング・NAT・パケットフィルタ。</summary>
    public static class RouterSystem
    {
        /// <summary>直結＋静的経路の一覧。使えない経路（リンクダウンなど）は Usable=false。</summary>
        public static List<RouteView> Table(NetworkSystem net, Node node)
        {
            var list = new List<RouteView>();
            for (var i = 0; i < node.Spec.ports.Count; i++)
            {
                var p = node.Spec.ports[i];
                if (!Ip.TryParse(p.ip, out var ip)) continue;
                var n = ip & Ip.Mask(p.prefix);
                list.Add(new RouteView { Dest = Ip.Text(n) + "/" + p.prefix, Net = n, Prefix = p.prefix, Port = i, Metric = 0, Connected = true, Usable = net.PortUp(node, i) });
            }
            var connected = list.ToList();
            foreach (var r in node.Spec.routes)
            {
                if (!Ip.TryCidr(r.dest, out var n, out var prefix)) continue;
                var v = new RouteView { Dest = Ip.Text(n) + "/" + prefix, Net = n, Prefix = prefix, Metric = r.metric, Port = -1 };
                if (Ip.TryParse(r.via, out v.Via))
                {
                    var c = connected
                        .Where(x => Ip.Same(x.Net, v.Via, x.Prefix))
                        .OrderByDescending(x => x.Prefix)
                        .ThenByDescending(x => x.Usable)
                        .FirstOrDefault();
                    if (c != null)
                    {
                        v.Port = c.Port;
                        v.Usable = c.Usable && v.Via != IpLayer.PortIp(node, c.Port);
                    }
                }
                list.Add(v);
            }
            return list;
        }

        /// <summary>最長一致（ロンゲストマッチ）で経路を選ぶ。同じ長さなら直結を優先し、次にメトリックが小さい方。</summary>
        public static RouteView Lookup(NetworkSystem net, Node node, uint dst)
        {
            RouteView best = null;
            foreach (var r in Table(net, node))
            {
                if (!r.Usable || !Ip.Same(r.Net, dst, r.Prefix)) continue;
                if (best == null || r.Prefix > best.Prefix ||
                    (r.Prefix == best.Prefix && (r.Connected != best.Connected ? r.Connected : r.Metric < best.Metric))) best = r;
            }
            return best;
        }

        internal static void Receive(NetworkSystem net, Node node, int port, Frame frame, StepRecord rec)
        {
            var p = frame.Ip;
            if (p.Dst == Ip.Broadcast || IpLayer.IsSubnetBroadcast(node, port, p.Dst)) { rec.Add("ルーターはブロードキャストを他のネットワークへ中継しない", Verdict.Discard); return; }
            if (Ip.InCidr(p.Dst, "127.0.0.0/8")) { rec.Add("ループバック宛てのパケットは中継できないので破棄", Verdict.Drop); return; }
            var spec = node.Spec;
            if (spec.nat && port == spec.natPort) NatSystem.Inbound(node, p, rec);
            if (IpLayer.Owns(node, p.Dst)) { IpLayer.Deliver(net, node, p, frame.CommId, rec); return; }
            if (node.Kind == DeviceKind.Firewall && !FirewallSystem.Check(net, node, p, rec)) return;

            if (p.Ttl <= 1)
            {
                rec.Add("TTLが " + p.Ttl + " → これ以上中継できない。破棄して送信元へ「時間超過」を通知", Verdict.Drop);
                Error(net, node, p, IcmpType.TimeExceeded, frame.CommId, rec);
                return;
            }
            p.Ttl--;
            var route = Lookup(net, node, p.Dst);
            if (route == null)
            {
                rec.Add("ルーティングテーブルに " + Ip.Text(p.Dst) + " への経路が無い → 破棄", Verdict.Drop);
                Error(net, node, p, IcmpType.NetUnreachable, frame.CommId, rec);
                return;
            }
            if (route.Connected && route.Prefix >= 1 && route.Prefix <= 30 && p.Dst == (route.Net | ~Ip.Mask(route.Prefix)))
            {
                rec.Add("ルーターはブロードキャストを他のネットワークへ中継しない", Verdict.Discard);
                return;
            }
            Describe(rec, p, route);
            rec.Add("TTLを " + (p.Ttl + 1) + " から " + p.Ttl + " に減らす");
            if (spec.nat && route.Port == spec.natPort && port != spec.natPort) NatSystem.Outbound(node, p, rec);
            Forward(net, node, p, route, frame.CommId, rec);
        }

        private static void Describe(StepRecord rec, Packet p, RouteView r) =>
            rec.Add("宛先 " + Ip.Text(p.Dst) + " に最も長く一致する経路は " + r.Dest + (r.Connected ? "（直結）" : " → 次は " + Ip.Text(r.Via)));

        private static void Forward(NetworkSystem net, Node node, Packet p, RouteView route, int commId, StepRecord rec)
        {
            var original = p.Copy();
            IpLayer.Resolve(net, node, route.Port, route.Connected ? p.Dst : route.Via, p, commId, rec, why =>
            {
                var r = net.Begin(node, null, commId);
                r.Add("届けられないので送信元へ「ホスト到達不能」を通知", Verdict.Drop);
                Error(net, node, original, IcmpType.HostUnreachable, commId, r);
                net.End(node, r);
            });
        }

        /// <summary>ルーター自身が送るパケット（ICMP など）。</summary>
        internal static void Originate(NetworkSystem net, Node node, Packet p, int commId, StepRecord rec, uint src = 0)
        {
            var route = Lookup(net, node, p.Dst);
            if (route == null) { rec.Add(Ip.Text(p.Dst) + " への経路が無いので返事を送れない", Verdict.Drop); return; }
            p.Src = src != 0 && IpLayer.Owns(node, src) ? src : IpLayer.PortIp(node, route.Port);
            IpLayer.Resolve(net, node, route.Port, route.Connected ? p.Dst : route.Via, p, commId, rec, null);
        }

        private static void Error(NetworkSystem net, Node node, Packet p, IcmpType type, int commId, StepRecord rec)
        {
            if (p.IsIcmpError || p.Src == 0 || p.Dst == Ip.Broadcast) return;   // エラー通知やブロードキャストに対するエラー通知は送らない
            Originate(net, node, new Packet { Dst = p.Src, Proto = Proto.Icmp, Icmp = type, Original = p.Copy() }, commId, rec);
            rec.Verdict = Verdict.Drop;
        }
    }

    /// <summary>アドレス変換。1対1の静的NATと、ポート番号も使う動的NAT（NAPT）。</summary>
    public static class NatSystem
    {
        private static int KeyPort(Packet p) => p.Proto == Proto.Icmp ? p.IcmpId : p.SPort;
        private static int DstPort(Packet p) => p.Proto == Proto.Icmp ? p.IcmpId : p.DPort;

        internal static void Outbound(Node node, Packet p, StepRecord rec)
        {
            foreach (var s in node.Spec.staticNat)
                if (Ip.TryParse(s.privateIp, out var pri) && Ip.TryParse(s.publicIp, out var pub) && pri == p.Src)
                {
                    rec.Add("静的NAT：送信元 " + Ip.Text(pri) + " を " + Ip.Text(pub) + " に書き換え");
                    p.Src = pub;
                    if (p.Original != null && p.Original.Dst == pri) p.Original.Dst = pub;
                    return;
                }
            if (!Ip.IsPrivate(p.Src)) return;
            var outside = IpLayer.PortIp(node, node.Spec.natPort);
            if (outside == 0) return;
            if (p.IsIcmpError)
            {
                p.Src = outside;
                if (p.Original != null)
                    foreach (var s in node.Spec.staticNat)
                        if (Ip.TryParse(s.privateIp, out var pri) && Ip.TryParse(s.publicIp, out var pub) && pri == p.Original.Dst) { p.Original.Dst = pub; break; }
                return;
            }
            var key = KeyPort(p);
            var dstPort = DstPort(p);
            var e = node.NatTable.Find(n => n.Proto == p.Proto && n.PrivateIp == p.Src && n.PrivatePort == key && n.PublicIp == outside && n.RemoteIp == p.Dst && (p.Proto == Proto.Icmp || n.RemotePort == dstPort));
            if (e == null)
            {
                e = new NatEntry { Proto = p.Proto, PrivateIp = p.Src, PrivatePort = key, PublicIp = outside, PublicPort = node.NewNatPort(p.Proto), RemoteIp = p.Dst, RemotePort = dstPort };
                node.NatTable.Add(e);
                if (node.NatTable.Count > 40) node.NatTable.RemoveAt(0);
            }
            else
            {
                node.NatTable.Remove(e);
                node.NatTable.Add(e);
            }
            rec.Add("NAT：送信元 " + Ip.Text(p.Src) + ":" + key + " を " + Ip.Text(outside) + ":" + e.PublicPort + " に書き換えて記録");
            p.Src = outside;
            if (p.Proto == Proto.Icmp) p.IcmpId = e.PublicPort; else p.SPort = e.PublicPort;
        }

        internal static void Inbound(Node node, Packet p, StepRecord rec)
        {
            foreach (var s in node.Spec.staticNat)
                if (Ip.TryParse(s.privateIp, out var pri) && Ip.TryParse(s.publicIp, out var pub) && pub == p.Dst)
                {
                    rec.Add("静的NAT：宛先 " + Ip.Text(pub) + " を " + Ip.Text(pri) + " に書き換え");
                    p.Dst = pri;
                    if (p.Original != null && p.Original.Src == pub) p.Original.Src = pri;
                    return;
                }
            var outside = IpLayer.PortIp(node, node.Spec.natPort);
            if (outside == 0 || p.Dst != outside) return;
            var o = p.IsIcmpError ? p.Original : null;
            var proto = o?.Proto ?? p.Proto;
            var port = o != null ? KeyPort(o) : DstPort(p);
            var e = node.NatTable.Find(n => n.Proto == proto && n.PublicIp == outside && n.PublicPort == port && (o != null
                ? n.RemoteIp == o.Dst && (o.Proto == Proto.Icmp || n.RemotePort == DstPort(o))
                : n.RemoteIp == p.Src && (p.Proto == Proto.Icmp || n.RemotePort == p.SPort)));
            if (e == null) return;
            node.NatTable.Remove(e);
            node.NatTable.Add(e);
            rec.Add("NAT：変換表を見て、宛先 " + Ip.Text(p.Dst) + ":" + port + " を " + Ip.Text(e.PrivateIp) + ":" + e.PrivatePort + " に戻す");
            p.Dst = e.PrivateIp;
            if (o != null)
            {
                o.Src = e.PrivateIp;
                if (o.Proto == Proto.Icmp) o.IcmpId = e.PrivatePort; else o.SPort = e.PrivatePort;
            }
            else if (p.Proto == Proto.Icmp) p.IcmpId = e.PrivatePort;
            else p.DPort = e.PrivatePort;
        }
    }

    /// <summary>ファイアウォール。上から順に調べ、最初に一致したルールで決める。許可した通信の返事は自動で通す（ステートフル）。</summary>
    public static class FirewallSystem
    {
        /// <summary>一致したルールの番号（0始まり）。どれにも一致しなければ -1（暗黙の拒否）。</summary>
        public static int Match(IList<RuleSpec> rules, Packet p)
        {
            var protoName = p.Proto.ToString().ToLowerInvariant();
            for (var i = 0; i < rules.Count; i++)
            {
                var r = rules[i];
                if (!Ip.InCidr(p.Src, r.src) || !Ip.InCidr(p.Dst, r.dst)) continue;
                var rp = (r.proto ?? "any").Trim().ToLowerInvariant();
                if (rp != "any" && rp != protoName) continue;
                if (r.port > 0 && (p.Proto == Proto.Icmp || p.DPort != r.port)) continue;
                return i;
            }
            return -1;
        }

        internal static bool Check(NetworkSystem net, Node node, Packet p, StepRecord rec)
        {
            var q = p.IsIcmpError && p.Original != null ? p.Original : null;
            var isNewTcpSyn = p.Proto == Proto.Tcp && (p.Flags & (TcpFlags.Syn | TcpFlags.Ack)) == TcpFlags.Syn;
            var replyFlow = node.Flows.Find(f => q != null
                ? f.Proto == q.Proto && f.Src == q.Src && f.Dst == q.Dst && f.SPort == PortA(q) && f.DPort == PortB(q)
                : f.Proto == p.Proto && f.Src == p.Dst && f.Dst == p.Src && f.SPort == PortB(p) && f.DPort == PortA(p));
            // SYN だけのパケットや逆向きの ICMP エコー要求は新しい通信なので、必ずルールで調べる
            var allowAsReply = replyFlow != null && !isNewTcpSyn && (q != null || p.Proto != Proto.Icmp || p.Icmp == IcmpType.EchoReply);
            if (allowAsReply)
            {
                node.Flows.Remove(replyFlow);
                node.Flows.Add(replyFlow);
                rec.Add("許可済みの通信への返事なので通す（ステートフル検査）");
                return true;
            }
            if (!isNewTcpSyn && q == null && p.Proto != Proto.Icmp)
            {
                var fwdFlow = node.Flows.Find(f => f.Proto == p.Proto && f.Src == p.Src && f.Dst == p.Dst && f.SPort == PortA(p) && f.DPort == PortB(p));
                if (fwdFlow != null)
                {
                    node.Flows.Remove(fwdFlow);
                    node.Flows.Add(fwdFlow);
                    rec.Add("許可済みの通信なので通す（ステートフル検査）");
                    return true;
                }
            }
            var i = Match(node.Spec.rules, p);
            var ok = i >= 0 && node.Spec.rules[i].allow;
            node.FwLogs.Add(new FwLog { Time = net.Now, Packet = p.Copy(), Allowed = ok, Rule = i, Note = "" });
            if (node.FwLogs.Count > 80) node.FwLogs.RemoveAt(0);
            var why = i >= 0 ? "ルール" + (i + 1) + "「" + node.Spec.rules[i] + "」" : "どのルールにも一致しない（暗黙の拒否）";
            if (!ok) { rec.Add("ファイアウォール：" + why + " → 遮断", Verdict.Drop); return false; }
            rec.Add("ファイアウォール：" + why + " → 通過");
            if (!p.IsIcmpError && (p.Proto != Proto.Icmp || p.Icmp == IcmpType.EchoRequest) &&
                !node.Flows.Any(f => f.Proto == p.Proto && f.Src == p.Src && f.Dst == p.Dst && f.SPort == PortA(p) && f.DPort == PortB(p)))
            {
                node.Flows.Add(new FlowEntry { Proto = p.Proto, Src = p.Src, Dst = p.Dst, SPort = PortA(p), DPort = PortB(p) });
                if (node.Flows.Count > 60) node.Flows.RemoveAt(0);
            }
            return true;
        }
        private static int PortA(Packet p) => p.Proto == Proto.Icmp ? p.IcmpId : p.SPort;
        private static int PortB(Packet p) => p.Proto == Proto.Icmp ? p.IcmpId : p.DPort;
    }
}
