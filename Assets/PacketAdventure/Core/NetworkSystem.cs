using System;
using System.Collections.Generic;
using System.Linq;

namespace PacketAdventure.Net
{
    public enum Verdict { Info, Send, Forward, Flood, Reply, Deliver, Discard, Drop }

    /// <summary>1台の機器が1回行った処理の記録。通信観察モードの「1ステップ」。</summary>
    public sealed class StepRecord
    {
        public double Time;
        public string NodeId, NodeName, Port;
        public Frame Frame;
        public int CommId;
        public Verdict Verdict = Verdict.Info;
        public readonly List<string> Actions = new List<string>();
        public void Add(string text) => Actions.Add(text);
        public void Add(string text, Verdict v) { Actions.Add(text); Verdict = v; }
        public string Title => NodeName + "：" + (Actions.Count > 0 ? Actions[Actions.Count - 1] : "");
    }

    public sealed class MacEntry { public int Vlan, Port; public string Mac; public double Time; }
    public sealed class ArpEntry { public uint Ip; public string Mac; public int Port; }
    public sealed class NatEntry { public Proto Proto; public uint PrivateIp, PublicIp, RemoteIp; public int PrivatePort, PublicPort, RemotePort; public bool Fixed; }
    public sealed class FlowEntry { public Proto Proto; public uint Src, Dst; public int SPort, DPort; }
    public sealed class FwLog { public double Time; public Packet Packet; public bool Allowed; public int Rule; public string Note; }
    public sealed class Lease { public string Mac; public uint Ip; }
    public sealed class RouteView { public string Dest; public uint Net; public int Prefix; public uint Via; public int Port, Metric; public bool Connected, Usable; }

    /// <summary>機器の実行時の状態（テーブル類）。設定は <see cref="Spec"/>。</summary>
    public sealed class Node
    {
        public DeviceSpec Spec;
        public string Id => Spec.id;
        public string Name => Spec.name;
        public DeviceKind Kind => Spec.kind;
        public readonly List<MacEntry> MacTable = new List<MacEntry>();
        public readonly List<ArpEntry> ArpTable = new List<ArpEntry>();
        public readonly List<NatEntry> NatTable = new List<NatEntry>();
        public readonly List<FlowEntry> Flows = new List<FlowEntry>();
        public readonly List<FwLog> FwLogs = new List<FwLog>();
        public readonly List<Lease> Leases = new List<Lease>();
        public readonly List<StepRecord> Log = new List<StepRecord>();
        public int FramesIn, FramesOut, FramesDropped;
        internal readonly Dictionary<uint, List<Action<string>>> ArpWait = new Dictionary<uint, List<Action<string>>>();
        internal readonly Dictionary<int, Action<Packet, StepRecord>> Udp = new Dictionary<int, Action<Packet, StepRecord>>();
        internal readonly Dictionary<int, Action<Packet, StepRecord>> IcmpWait = new Dictionary<int, Action<Packet, StepRecord>>();
        internal readonly List<TcpConnection> Tcp = new List<TcpConnection>();
        internal int NextPort = 49152, NextNat = 40000;
        internal int NewPort()
        {
            for (var tries = 0; tries < 15849; tries++)
            {
                var p = NextPort++;
                if (NextPort > 65000) NextPort = 49152;
                if (!Udp.ContainsKey(p) && !IcmpWait.ContainsKey(p) && !Tcp.Any(t => t.State != "CLOSED" && t.LocalPort == p)) return p;
            }
            var fallback = NextPort++;
            if (NextPort > 65000) NextPort = 49152;
            return fallback;
        }
        internal int NewNatPort(Proto proto)
        {
            for (var tries = 0; tries < 25001; tries++)
            {
                var p = NextNat++;
                if (NextNat > 65000) NextNat = 40000;
                if (!NatTable.Any(e => e.Proto == proto && e.PublicPort == p)) return p;
            }
            var fallback = NextNat++;
            if (NextNat > 65000) NextNat = 40000;
            return fallback;
        }
    }

    public sealed class Link
    {
        public LinkSpec Spec;
        public Node A, B;
        internal double BusyAB, BusyBA;
        public int Dropped, Carried;
        public Node Other(Node n) => n == A ? B : A;
        public int PortOf(Node n) => n == A ? Spec.ap : Spec.bp;
        public bool InRange
        {
            get
            {
                if (!Spec.wireless) return true;
                var ap = A.Kind == DeviceKind.AccessPoint ? A : B;
                float dx = A.Spec.x - B.Spec.x, dz = A.Spec.z - B.Spec.z;
                return dx * dx + dz * dz <= ap.Spec.RadioRange * ap.Spec.RadioRange;
            }
        }
        public string DownReason =>
            Spec.cut ? "ケーブルが切断されている" :
            !A.Spec.power ? A.Name + "の電源が切れている" :
            !B.Spec.power ? B.Name + "の電源が切れている" :
            !A.Spec.ports[Spec.ap].enabled ? A.Name + "の" + A.Spec.ports[Spec.ap].name + "が無効になっている" :
            !B.Spec.ports[Spec.bp].enabled ? B.Name + "の" + B.Spec.ports[Spec.bp].name + "が無効になっている" :
            !InRange ? "電波が届いていない" : null;
        public bool Up => DownReason == null;
    }

    /// <summary>リンクの上を移動中のフレーム。3D 演出はこれを読むだけで、処理には関わらない。</summary>
    public sealed class Transit
    {
        public Link Link;
        public Node From, To;
        public Frame Frame;
        public double Start, Arrive;
        public bool Lost;
        public double Progress(double now) => Arrive <= Start ? 1 : Math.Max(0, Math.Min(1, (now - Start) / (Arrive - Start)));
    }

    /// <summary>
    /// ネットワーク全体の管理。イベント駆動のシミュレーターで、時刻（ミリ秒）順に「フレームの到着」と「タイマー」を処理する。
    /// 3D には一切依存しない。結果（<see cref="InFlight"/> と <see cref="Stepped"/>）を見た目側が読む。
    /// </summary>
    public sealed class NetworkSystem
    {
        public const int StormLimit = 260;
        public NetworkSpec Spec { get; private set; }
        public double Now { get; private set; }
        public readonly Dictionary<string, Node> Nodes = new Dictionary<string, Node>();
        public readonly List<Link> Links = new List<Link>();
        public readonly List<Transit> InFlight = new List<Transit>();
        public readonly List<Comm> Comms = new List<Comm>();
        public readonly HashSet<string> SeenProtocols = new HashSet<string>();
        public bool Storm;
        public event Action<StepRecord> Stepped;
        public event Action<Comm> CommFinished;
        public event Action<Transit> Sent;

        private sealed class Ev { public double Time; public long Order; public Transit Transit; public Action Timer; }
        private sealed class EvOrder : IComparer<Ev>
        {
            public int Compare(Ev a, Ev b) { var c = a.Time.CompareTo(b.Time); return c != 0 ? c : a.Order.CompareTo(b.Order); }
        }
        private readonly SortedSet<Ev> queue = new SortedSet<Ev>(new EvOrder());
        private long order;
        private int nextComm = 1;
        private Random random;

        public NetworkSystem(NetworkSpec spec, int seed = 7) { random = new Random(seed); Load(spec); }

        public void Load(NetworkSpec spec)
        {
            Spec = spec;
            Nodes.Clear(); Links.Clear(); Comms.Clear();
            ClearTraffic();
            Rebuild();
        }

        /// <summary>機器やケーブルの増減を反映する。残っている機器の状態は保つ。</summary>
        public void Rebuild()
        {
            if (queue.Count > 0) ClearTraffic();
            var old = new Dictionary<string, Node>(Nodes);
            Nodes.Clear(); Links.Clear();
            foreach (var d in Spec.devices)
                Nodes[d.id] = old.TryGetValue(d.id, out var n) && n.Spec == d ? n : new Node { Spec = d };
            foreach (var l in Spec.links)
                if (Nodes.TryGetValue(l.a, out var a) && Nodes.TryGetValue(l.b, out var b)) Links.Add(new Link { Spec = l, A = a, B = b });
            ConfigChanged();
        }

        /// <summary>
        /// 設定が変わったときに呼ぶ。古い ARP の記録を消し、つながっていないポートの MAC アドレスを忘れる。
        /// （実際の機器では Gratuitous ARP・時間切れ・リンクダウンで起きることを、まとめて行う）
        /// </summary>
        public void ConfigChanged()
        {
            foreach (var n in Nodes.Values)
            {
                n.ArpTable.Clear();
                n.Flows.Clear();
                n.MacTable.RemoveAll(m =>
                {
                    if (m.Port < 0 || m.Port >= n.Spec.ports.Count) return true;
                    var l = LinkAt(n, m.Port);
                    if (l == null || !l.Up) return true;
                    var p = n.Spec.ports[m.Port];
                    return !p.trunk && p.vlan != m.Vlan;
                });
                if (!n.Spec.nat || n.Spec.natPort < 0 || n.Spec.natPort >= n.Spec.ports.Count) n.NatTable.Clear();
                else
                {
                    var outside = IpLayer.PortIp(n, n.Spec.natPort);
                    n.NatTable.RemoveAll(e => e.PublicIp != outside || outside == 0);
                }
            }
        }

        public void ClearTraffic()
        {
            queue.Clear(); InFlight.Clear();
            foreach (var l in Links) l.BusyAB = l.BusyBA = 0;
            foreach (var n in Nodes.Values) { n.Tcp.Clear(); n.Udp.Clear(); n.IcmpWait.Clear(); n.ArpWait.Clear(); }
            foreach (var c in Comms.Where(c => c.Status == CommStatus.Running).ToList()) c.Fail("通信を中止した");
            Storm = false;
        }

        public NetworkSystem Clone() => new NetworkSystem(Spec.Copy());
        public Node Node(string id) => Nodes.TryGetValue(id, out var n) ? n : null;
        public Link LinkAt(Node n, int port)
        {
            foreach (var l in Links) if ((l.A == n && l.Spec.ap == port) || (l.B == n && l.Spec.bp == port)) return l;
            return null;
        }
        public bool PortUp(Node n, int port) { var l = LinkAt(n, port); return l != null && l.Up; }
        public Node ByIp(uint ip) => Nodes.Values.FirstOrDefault(n => n.Spec.ports.Any(p => Ip.TryParse(p.ip, out var x) && x == ip));

        // ───────── 時間を進める ─────────

        public bool Idle => queue.Count == 0;
        internal void After(double ms, Action action) => queue.Add(new Ev { Time = Now + ms, Order = order++, Timer = action });

        /// <summary>dt ミリ秒進める。流れているフレームが無い間（待ち時間だけの間）は次のイベントまで飛ばす。</summary>
        /// <param name="untilRecord">true なら、どこかの機器が処理を1つ行った時点で止まる。戻り値はその処理。</param>
        public StepRecord Advance(double dt, bool untilRecord = false)
        {
            StepRecord got = null;
            void Catch(StepRecord r) { got = r; }
            if (untilRecord) Stepped += Catch;
            AdvanceCore(dt, () => got != null);
            if (untilRecord) Stepped -= Catch;
            return got;
        }

        private void AdvanceCore(double dt, Func<bool> stop)
        {
            var target = Now + dt;
            var guard = 0;
            while (queue.Count > 0 && guard++ < 4000)
            {
                var next = queue.Min;
                if (next.Time > target)
                {
                    if (InFlight.Count > 0) break;
                    target = next.Time;
                }
                Process(next);
                if (stop()) return;
            }
            if (InFlight.Count > 0 && target > Now) Now = queue.Count > 0 ? Math.Min(target, queue.Min.Time) : target;
        }

        /// <summary>一段階だけ進める：次にどこかの機器が処理を行うところまで。</summary>
        public StepRecord StepOnce()
        {
            StepRecord got = null;
            void Catch(StepRecord r) { got = r; }
            Stepped += Catch;
            var guard = 0;
            while (got == null && queue.Count > 0 && guard++ < 1000) Process(queue.Min);
            Stepped -= Catch;
            return got;
        }

        /// <summary>すべて終わるまで進める（テストとミッション判定用）。</summary>
        public void RunToEnd(int maxEvents = 20000)
        {
            while (queue.Count > 0 && maxEvents-- > 0) Process(queue.Min);
            foreach (var c in Comms.Where(c => c.Status == CommStatus.Running).ToList()) c.Fail("応答が返ってこなかった");
        }

        private void Process(Ev e)
        {
            queue.Remove(e);
            Now = Math.Max(Now, e.Time);
            if (e.Timer != null) e.Timer();
            else
            {
                InFlight.Remove(e.Transit);
                Arrive(e.Transit);
            }
            if (queue.Count == 0)
                foreach (var c in Comms.Where(c => c.Status == CommStatus.Running).ToList()) c.Fail("応答が返ってこなかった（どこかで破棄された）");
        }

        private void Arrive(Transit t)
        {
            var port = t.Link.PortOf(t.To);
            var rec = Begin(t.To, t.Frame, t.Frame.CommId, t.To.Spec.ports[port].name);
            if (t.Lost)
            {
                rec.NodeName = t.From.Name + "〜" + t.To.Name;
                rec.Add("回線の途中でパケットが失われた（パケット損失）", Verdict.Drop);
                Comm(t.Frame.CommId)?.CountLost();
                t.Link.Dropped++;
                End(t.To, rec, false);
                return;
            }
            if (!t.Link.Up)
            {
                rec.NodeName = t.From.Name + "〜" + t.To.Name;
                rec.Add("届く前に接続が切れた：" + t.Link.DownReason, Verdict.Drop);
                End(t.To, rec, false);
                return;
            }
            t.To.FramesIn++;
            t.Frame.Path.Add(t.To.Id);
            if (t.To.Spec.IsBridge) SwitchSystem.Receive(this, t.To, port, t.Frame, rec);
            else IpLayer.Receive(this, t.To, port, t.Frame, rec);
            if (t.Frame.Arp == null && rec.Verdict != Verdict.Discard) Comm(t.Frame.CommId)?.Visit(t.To.Id);   // ARPの一斉送信や、関係なく届いただけの機器は「通った」に数えない
            if (rec.Verdict == Verdict.Drop) t.To.FramesDropped++;
            End(t.To, rec, true);
        }

        public Comm Comm(int id) { for (var i = Comms.Count - 1; i >= 0; i--) if (Comms[i].Id == id) return Comms[i]; return null; }

        internal StepRecord Begin(Node node, Frame frame, int commId, string port = "") =>
            new StepRecord { Time = Now, NodeId = node.Id, NodeName = node.Name, Port = port, Frame = frame?.Copy(), CommId = commId };

        internal void End(Node node, StepRecord rec, bool log = true)
        {
            if (rec.Actions.Count == 0) return;
            if (log) { node.Log.Add(rec); if (node.Log.Count > 60) node.Log.RemoveAt(0); }
            Comm(rec.CommId)?.Records.Add(rec);
            Stepped?.Invoke(rec);
        }

        /// <summary>機器のポートからフレームを送り出す（PacketSystem）。送れなければ理由を返す。</summary>
        internal string Transmit(Node from, int port, Frame frame)
        {
            if (Storm) return "ブロードキャストストームで回線が埋まっている";
            var link = LinkAt(from, port);
            if (link == null) return from.Spec.ports[port].name + "に何もつながっていない";
            if (!link.Up) return link.DownReason;
            var to = link.Other(from);
            var ab = link.A == from;
            var busy = ab ? link.BusyAB : link.BusyBA;
            var tx = frame.Size * 8 / (Math.Max(0.01, link.Spec.bandwidth) * 1000.0);
            if (busy - Now > tx * 12 + 0.001 && busy - Now > 20)
            {
                link.Dropped++;
                Comm(frame.CommId)?.CountLost();
                return "回線が混雑し、送信待ちの列があふれた（輻輳）";
            }
            var start = Math.Max(Now, busy);
            if (ab) link.BusyAB = start + tx; else link.BusyBA = start + tx;
            var lost = link.Spec.loss > 0 && random.NextDouble() * 100 < link.Spec.loss;
            var f = frame.Copy();
            if (f.Path.Count == 0) f.Path.Add(from.Id);
            var travel = tx + Math.Max(0.5, link.Spec.delay);
            var t = new Transit { Link = link, From = from, To = to, Frame = f, Start = start, Arrive = start + (lost ? travel * 0.5 : travel), Lost = lost };
            InFlight.Add(t);
            link.Carried++;
            from.FramesOut++;
            SeenProtocols.Add(f.Protocol);
            queue.Add(new Ev { Time = t.Arrive, Order = order++, Transit = t });
            Sent?.Invoke(t);
            if (InFlight.Count > StormLimit) TriggerStorm();
            return null;
        }

        /// <summary>スイッチの接続が輪になり、ブロードキャストが回り続ける状態。実際の網と同じく止まらないので、検出して打ち切る。</summary>
        internal void TriggerStorm()
        {
            if (Storm) return;
            Storm = true;
            queue.Clear(); InFlight.Clear();
            foreach (var n in Nodes.Values) { n.Tcp.Clear(); n.Udp.Clear(); n.IcmpWait.Clear(); n.ArpWait.Clear(); }
            foreach (var c in Comms.Where(c => c.Status == CommStatus.Running).ToList()) c.Fail("ブロードキャストストームが発生した（スイッチの接続が輪になっている）");
        }

        internal Comm NewComm(string kind, Node from, string target)
        {
            Storm = false;
            var c = new Comm(this, nextComm++, kind, from, target);
            Comms.Add(c);
            if (Comms.Count > 60) Comms.RemoveAt(0);
            c.Visit(from.Id);
            return c;
        }
        internal void Finished(Comm c) => CommFinished?.Invoke(c);
    }

    /// <summary>L2 の転送。スイッチは MAC アドレスを学習して必要なポートにだけ、ハブは全ポートに送る。</summary>
    public static class SwitchSystem
    {
        public static void Receive(NetworkSystem net, Node node, int port, Frame frame, StepRecord rec)
        {
            var spec = node.Spec;
            var visits = 0;
            foreach (var id in frame.Path) if (id == node.Id) visits++;
            if (visits > 5)
            {
                rec.Add("同じフレームが何度も戻ってきた。接続が輪（ループ）になっている → ブロードキャストストーム！", Verdict.Drop);
                net.TriggerStorm();
                return;
            }
            if (node.Kind == DeviceKind.Hub)
            {
                rec.Add("ハブは宛先を見ず、届いた信号を残りの全ポートへそのまま流す", Verdict.Flood);
                Flood(net, node, port, frame, 0, rec);
                return;
            }
            var pin = spec.ports[port];
            int vlan;
            if (pin.trunk) vlan = frame.Vlan == 0 ? 1 : frame.Vlan;
            else
            {
                if (frame.Vlan != 0 && frame.Vlan != pin.vlan) { rec.Add("アクセスポートに別のVLANタグ付きフレームが届いたので破棄", Verdict.Drop); return; }
                vlan = pin.vlan;
            }
            if (!string.IsNullOrEmpty(frame.Src) && frame.Src != Frame.BroadcastMac)
            {
                var known = node.MacTable.Find(m => m.Mac == frame.Src && m.Vlan == vlan);
                if (known == null || known.Port != port)
                {
                    if (known != null) node.MacTable.Remove(known);
                    node.MacTable.Add(new MacEntry { Mac = frame.Src, Port = port, Vlan = vlan, Time = net.Now });
                    rec.Add("送信元MAC " + frame.Src + " を「" + pin.name + "」として学習（VLAN " + vlan + "）");
                }
                else known.Time = net.Now;
            }

            if (frame.Dst == Frame.BroadcastMac)
            {
                rec.Add("宛先はブロードキャスト → VLAN " + vlan + " の全ポートへ転送", Verdict.Flood);
                Flood(net, node, port, frame, vlan, rec);
                return;
            }
            var entry = node.MacTable.Find(m => m.Mac == frame.Dst && m.Vlan == vlan);
            if (entry != null && (entry.Port < 0 || entry.Port >= spec.ports.Count || (!spec.ports[entry.Port].trunk && spec.ports[entry.Port].vlan != vlan)))
            {
                node.MacTable.Remove(entry);
                entry = null;
            }
            if (entry == null)
            {
                rec.Add("宛先MAC " + frame.Dst + " は表に無い → 受信ポート以外の全ポートへ転送（フラッディング）", Verdict.Flood);
                Flood(net, node, port, frame, vlan, rec);
                return;
            }
            if (entry.Port == port) { rec.Add("宛先は届いたポートの側にいるので転送しない", Verdict.Discard); return; }
            var error = Out(net, node, entry.Port, frame, vlan);
            if (error == null) rec.Add("宛先MAC " + frame.Dst + " は表にある → 「" + spec.ports[entry.Port].name + "」へだけ転送", Verdict.Forward);
            else { node.MacTable.Remove(entry); rec.Add("転送できない：" + error, Verdict.Drop); }
        }

        private static void Flood(NetworkSystem net, Node node, int port, Frame frame, int vlan, StepRecord rec)
        {
            var count = 0;
            for (var i = 0; i < node.Spec.ports.Count; i++)
            {
                if (i == port || !net.PortUp(node, i)) continue;
                var p = node.Spec.ports[i];
                if (vlan != 0 && !p.trunk && p.vlan != vlan) continue;
                if (Out(net, node, i, frame, vlan) == null) count++;
            }
            if (count == 0) rec.Add("転送先のポートが1つも無い（ここで行き止まり）", Verdict.Drop);
        }

        private static string Out(NetworkSystem net, Node node, int port, Frame frame, int vlan)
        {
            var f = frame.Copy();
            if (vlan != 0) f.Vlan = node.Spec.ports[port].trunk && vlan != 1 ? vlan : 0;
            return net.Transmit(node, port, f);
        }
    }
}
