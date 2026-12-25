using System;
using System.Collections.Generic;
using System.Linq;
using PacketAdventure.Content;
using PacketAdventure.Net;
using UnityEngine.UIElements;
using static PacketAdventure.Game.UiKit;

namespace PacketAdventure.Game
{
    /// <summary>機器の操作画面。種類に応じて、設定・テーブル・通信などのタブを出す。</summary>
    public sealed class DevicePanel
    {
        private readonly GameManager game; private readonly VisualElement root; private readonly string id; private readonly bool bench;
        private string tab; private VisualElement body; private ScrollView scroll;
        private string message = ""; private bool messageOk;
        private string pickFor = "";           // 「接続する」で相手を選んでいるポート
        private static readonly Dictionary<string, string> lastKind = new Dictionary<string, string>(), lastTarget = new Dictionary<string, string>();
        private static int lastCount = 10;
        public static void Remember(string id, string kind, string target) { lastKind[id] = kind; lastTarget[id] = target; }
        public static void ResetMemory() { lastKind.Clear(); lastTarget.Clear(); lastCount = 10; }

        private NetworkSystem Net => game.Net;
        private Node Node => Net.Node(id);
        private DeviceSpec D => Node.Spec;

        public DevicePanel(GameManager game, VisualElement root, string id, bool bench) { this.game = game; this.root = root; this.id = id; this.bench = bench; tab = Tabs().First().id; Draw(); }

        private List<(string id, string name)> Tabs()
        {
            var t = new List<(string, string)>();
            var host = D.IsHost && (bench || D.kind != DeviceKind.Attacker);
            if (host) t.Add(("comm", "通信"));
            t.Add(("info", "概要"));
            if (bench || (D.kind != DeviceKind.Attacker && D.kind != DeviceKind.Internet)) t.Add(("config", "設定"));
            if (D.kind == DeviceKind.Firewall) { t.Add(("rules", "フィルタルール")); t.Add(("fwlog", "通信ログ")); }
            if (D.IsRouter) t.Add(("routes", "ルーティング表"));
            if (D.nat || D.kind == DeviceKind.Gateway || (bench && D.kind == DeviceKind.Router)) t.Add(("nat", "NAT"));
            if (D.kind == DeviceKind.Switch || D.kind == DeviceKind.AccessPoint) t.Add(("mac", "MACアドレス表"));
            t.Add(("links", "接続"));
            if (D.IsHost || D.IsRouter) t.Add(("arp", "ARP表"));
            t.Add(("log", "記録"));
            return t;
        }

        public void Draw()
        {
            root.Clear();
            var head = Box(root, "row between");
            var left = Box(head, "grow");
            Text(left, D.name, "h1");
            Text(left, KindName(D.kind) + (D.power ? "" : "　電源オフ"), "dim small");
            if (!bench) Btn(head, "閉じる (Esc)", game.Ui.CloseModal);
            var tabs = Box(root, "tabs");
            foreach (var (tid, name) in Tabs())
            {
                var b = Btn(tabs, name, () => { tab = tid; message = ""; pickFor = ""; Draw(); }); b.RemoveFromClassList("btn"); b.Cls("tab" + (tid == tab ? " on" : ""));
            }
            if (message != "") { Text(root, message, messageOk ? "good" : "bad"); }
            scroll = Scroll(root); body = scroll.contentContainer;
            switch (tab)
            {
                case "comm": Comm(); break;
                case "info": Info(); break;
                case "config": Config(); break;
                case "rules": Rules(); break;
                case "fwlog": FwLog(); break;
                case "routes": Routes(); break;
                case "nat": Nat(); break;
                case "mac": Mac(); break;
                case "links": Links(); break;
                case "arp": ArpTab(); break;
                case "log": Log(); break;
            }
            game.See(id, tab);
        }

        private void Say(string text, bool ok) { message = text; messageOk = ok; Draw(); }
        private void Apply(string done = "設定を反映した") { message = done; messageOk = true; game.NetworkChanged(false); if (!game.Ui.IsShowing(this)) return; Draw(); }
        private static bool IpOk(string s, bool empty = true) => (empty && s.Trim() == "") || Ip.TryParse(s, out _);

        // ───────── 通信 ─────────
        private void Comm()
        {
            var key = bench ? "b" + id : id;
            if (!lastKind.TryGetValue(key, out var kind)) kind = "ping";
            if (!lastTarget.TryGetValue(key, out var target)) target = "";
            Text(body, "通信の種類", "dim small");
            var kinds = Box(body, "wrap");
            foreach (var k in new[] { "ping", "TCP", "UDP", "HTTP", "DNS", "traceroute", "DHCP" })
                Btn(kinds, k == "HTTP" ? "Webを開く" : CommName(k), () => { lastKind[key] = k; Draw(); }, k == kind ? "on" : "");
            Text(body, Explain(kind), "small gap");
            TextField input = null;
            if (kind != "DHCP")
            {
                input = Field(body, kind == "HTTP" ? "URL" : kind == "DNS" ? "調べる名前" : "宛先（IPアドレスか名前）", target, "wide");
                var where = Text(body, Where(target), "small accent");
                input.RegisterValueChangedCallback(e => { lastTarget[key] = e.newValue; where.text = Where(e.newValue); });
                input.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == UnityEngine.KeyCode.Return || e.keyCode == UnityEngine.KeyCode.KeypadEnter) { e.StopPropagation(); Go(); } }, TrickleDown.TrickleDown);
            }
            if (kind == "TCP" || kind == "UDP")
            {
                if (!bench && game.Progress.comm < 3 && lastCount > 20) lastCount = 20;
                var r = Box(body, "field"); Text(r, "送る個数");
                foreach (var n in new[] { 5, 10, 20, 50 }) { var b = Btn(r, n + "個", () => { lastCount = n; Draw(); }, "mini" + (lastCount == n ? " on" : "")); if (n == 50 && !bench && game.Progress.comm < 3) b.SetEnabled(false); }
                if (!bench && game.Progress.comm < 3) Text(body, "50個は、ロボットの「通信性能」をレベル3にすると送れる", "tiny dim");
            }
            void Go()
            {
                var t = input?.value.Trim() ?? "";
                if (input != null && t == "") { Say("宛先を入力する", false); return; }
                if (kind == "HTTP" && !t.Contains("://")) t = "http://" + t;
                lastTarget[key] = t;
                var count = (!bench && game.Progress.comm < 3 && lastCount > 20) ? 20 : lastCount;
                if (!bench) game.Ui.CloseModal();
                game.Run(kind, id, t, count);
                if (bench) Draw();
            }
            var go = Box(body, "row gap"); Btn(go, "実行", Go, "primary"); Text(go, bench ? "結果は画面下に出る" : "押すと画面が閉じ、パケットが宛先へ動き出す", "dim small");

            if (kind == "DHCP") return;
            Text(body, "アドレス帳（押すと宛先に入る）", "h2");
            var book = Box(body, "wrap");
            foreach (var (label, value) in Addresses(kind)) Btn(book, label, () => { lastTarget[key] = value; Draw(); }, "mini");
        }

        /// <summary>入力した宛先が、どの機器で、どこにあるか。</summary>
        private string Where(string target)
        {
            if (string.IsNullOrWhiteSpace(target)) return "宛先の機器：未入力";
            var d = Destination.Find(Net.Spec, target, !bench); if (d == null) return "宛先の機器：該当する機器が見つからない";
            var place = bench ? "" : Destination.Place(d);
            return "宛先の機器：" + d.name + (place == "" ? "" : "（" + place + "）");
        }

        private IEnumerable<(string, string)> Addresses(string kind)
        {
            var known = Net.Spec.devices.Where(d => d != D && d.Ip != "" && d.IsHost && (bench || game.Progress.seen.Contains(d.id) || d.area == D.area));
            if (kind == "HTTP")
            {
                foreach (var d in known.Where(d => d.http)) yield return (d.name + "  http://" + d.Ip + "/", "http://" + d.Ip + "/");
                foreach (var z in Names()) { yield return ("http://" + z + "/", "http://" + z + "/"); yield return ("https://" + z + "/", "https://" + z + "/"); }
                if (!bench && game.Progress.areas.Contains("defense")) yield return ("外から見た公開サーバー  http://203.0.113.17/", "http://203.0.113.17/");
                yield break;
            }
            if (kind != "DNS") foreach (var d in known) yield return (d.name + "  " + d.Ip, d.Ip);
            foreach (var z in Names()) yield return (z, z);
        }
        private IEnumerable<string> Names()
        {
            if (!bench && !game.Progress.areas.Contains("server")) return Enumerable.Empty<string>();
            var names = Net.Spec.devices.Where(d => d.dnsServer).SelectMany(d => d.zone).Select(z => z.name);
            return (bench ? names : names.Concat(new[] { "www.city.net" })).Distinct();
        }

        private static string Explain(string k)
        {
            switch (k)
            {
                case "ping": return "相手に届くか、往復にどれだけかかるかを確かめる。";
                case "TCP": return "接続を確立し、確認応答を受けながらデータを送る。失われた分は再送する。";
                case "UDP": return "届いたかを確かめずにデータを送る。失われた分は送り直さない。";
                case "HTTP": return "Webページを要求する。http:// は暗号化なし、https:// は暗号化あり。";
                case "DNS": return "名前をIPアドレスに変換してもらう。";
                case "traceroute": return "TTLを1ずつ増やしながら送り、通過するルーターを順に調べる。";
                default: return "DHCPサーバーに頼んで、IPアドレスなどの設定を自動でもらう。いまの設定は消える。";
            }
        }

        // ───────── 概要 ─────────
        private void Info()
        {
            var e = Pedia.Find(Pedia.ForKind(D.kind));
            Text(body, e.Role, "big"); Text(body, e.Real, "gap");
            Text(body, "状態", "h2");
            var t = Table(body, ("ポート", 22), ("IPアドレス", 30), ("MACアドレス", 34), ("接続", 14));
            for (var i = 0; i < D.ports.Count; i++)
            {
                var p = D.ports[i];
                Row(t, p.name, D.IsBridge ? "―" : p.ip == "" ? "未設定" : p.ip + "/" + p.prefix, D.IsBridge ? "―" : D.Mac(i), Net.LinkAt(Node, i) == null ? "空き" : Net.PortUp(Node, i) ? "接続中" : "切断");
            }
            if (D.IsHost) Text(body, "ゲートウェイ " + (D.gateway == "" ? "なし" : D.gateway) + "　／　DNS " + (D.dns == "" ? "なし" : D.dns), "gap small");
            Text(body, "受信 " + Node.FramesIn + "　送信 " + Node.FramesOut + "　破棄 " + Node.FramesDropped + "（フレーム）", "dim small gap");
            if (D.kind == DeviceKind.Attacker && !bench) { Text(body, "この端末は操作できない。状態を見ることだけができる。", "bad gap"); return; }
            var r = Box(body, "row gap");
            if (bench || D.kind != DeviceKind.Internet) Toggle(r, "電源：入", "電源：切", D.power, v => { D.power = v; Apply(v ? "電源を入れた" : "電源を切った"); });
        }

        // ───────── 設定 ─────────
        private void Config()
        {
            if (D.IsHost) HostConfig();
            else if (D.IsRouter) RouterConfig();
            else if (D.kind == DeviceKind.AccessPoint)
            {
                Text(body, "電波の強さ", "h2");
                var r = Box(body, "row"); for (var i = 1; i <= 3; i++) { var v = i; Btn(r, new[] { "弱（14m）", "中（21m）", "強（28m）" }[i - 1], () => { D.radio = v; Apply("電波の強さを変えた"); }, D.radio == v ? "on" : ""); }
                Text(body, "床の光る輪の内側にいる端末だけがつながる。", "dim small gap");
            }
            else if (D.kind == DeviceKind.Hub) Text(body, "ハブには設定が無い。届いた信号を、全ポートへそのまま流すだけ。");
            else
            {
                Text(body, "ポートごとのVLAN", "h2");
                Text(body, "アクセス：1つのVLANに属する端末用。　トランク：タグを付けて全VLANを運ぶ、スイッチ同士の幹線用。", "dim small");
                var t = Table(body, ("ポート", 18), ("相手", 26), ("種類", 26), ("VLAN番号", 30));
                for (var i = 0; i < D.ports.Count; i++)
                {
                    var p = D.ports[i]; var l = Net.LinkAt(Node, i);
                    var r = Row(t, p.name, l == null ? "空き" : l.Other(Node).Name, "", "");
                    r.ElementAt(2).Clear(); ((Label)r.ElementAt(2)).text = ""; Toggle(r.ElementAt(2), "トランク", "アクセス", p.trunk, v => { p.trunk = v; Apply(); }, "mini");
                    ((Label)r.ElementAt(3)).text = "";
                    if (p.trunk) { ((Label)r.ElementAt(3)).text = "すべて"; continue; }
                    var c = Box(r.ElementAt(3), "row"); var f = Input(c, p.vlan.ToString(), "short"); f.style.width = bench ? 58 : 74;
                    Btn(c, "変更", () => { if (!int.TryParse(f.value.Trim(), out var v) || v < 1 || v > 4094) { Say("VLAN番号は 1〜4094", false); return; } p.vlan = v; Apply(p.name + " を VLAN " + v + " にした"); }, "mini");
                }
            }
        }

        private void HostConfig()
        {
            var p = D.ports[0];
            Text(body, "ネットワーク設定", "h2");
            var ip = Field(body, "IPアドレス", p.ip); var pre = Field(body, "プレフィックス長（/24 など）", p.prefix.ToString(), "short");
            var gw = Field(body, "デフォルトゲートウェイ", D.gateway); var dns = Field(body, "DNSサーバー", D.dns);
            var win = D.kind == DeviceKind.Tablet ? null : Field(body, "TCPウィンドウ（1〜16個）", D.tcpWindow.ToString(), "short");
            var r = Box(body, "row gap");
            Btn(r, "適用", () =>
            {
                if (!IpOk(ip.value) || !IpOk(gw.value) || !IpOk(dns.value)) { Say("IPアドレスは 0〜255 の数字4つを . で区切る（例：192.168.1.10）", false); return; }
                if (!int.TryParse(pre.value.Trim('/', ' '), out var n) || n < 1 || n > 30) { Say("プレフィックス長は 1〜30", false); return; }
                var w = D.tcpWindow;
                if (win != null && (!int.TryParse(win.value, out w) || w < 1 || w > 16)) { Say("TCPウィンドウは 1〜16", false); return; }
                p.ip = ip.value.Trim(); p.prefix = n; D.gateway = gw.value.Trim(); D.dns = dns.value.Trim(); D.tcpWindow = w;
                Apply();
            }, "primary");
            Text(r, "サブネットマスク " + Ip.Text(Ip.Mask(p.prefix)), "dim small");

            if (D.kind != DeviceKind.Server) return;
            Text(body, "サービス（待ち受けるポート）", "h2");
            var s = Box(body, "wrap");
            void Svc(string name, bool on, Action<bool> set) => Toggle(s, name + "：動作中", name + "：停止", on, v => { set(v); Apply(name + (v ? " を起動した" : " を停止した")); });
            Svc("HTTP 80番", D.http, v => D.http = v); Svc("HTTPS 443番", D.https, v => D.https = v); Svc("DNS 53番", D.dnsServer, v => D.dnsServer = v); Svc("DHCP 67番", D.dhcpServer, v => D.dhcpServer = v); Svc("データ受信 9000・9001番", D.receiver, v => D.receiver = v);
            if (D.https)
            {
                var row = Box(body, "field"); Text(row, "証明書の名前"); var f = Input(row, D.certName);
                Btn(row, "変更", () => { D.certName = f.value.Trim(); Apply("証明書の名前を変えた"); }, "mini");
            }
            if (D.http || D.https)
            {
                Text(body, "公開しているページ", "h2");
                var t = Table(body, ("パス", 26), ("内容", 74));
                foreach (var g in D.pages) Row(t, g.path, g.body);
            }
            if (D.dnsServer)
            {
                Text(body, "DNSの登録（Aレコード）", "h2");
                var t = Table(body, ("名前", 46), ("IPアドレス", 36), ("", 18));
                foreach (var z in D.zone.ToList()) { var row = Row(t, z.name, z.ip, ""); Btn(row.ElementAt(2), "削除", () => { D.zone.Remove(z); Apply(z.name + " を削除した"); }, "mini danger"); }
                var add = Box(body, "row gap"); var n = Input(add, ""); n.textEdition.placeholder = "www.city.net"; var a = Input(add, ""); a.textEdition.placeholder = "192.168.4.80";
                Btn(add, "登録", () =>
                {
                    var name = n.value.Trim().ToLowerInvariant();
                    if (name == "" || name.Contains("/") || name.Contains(" ") || !Ip.TryParse(a.value, out _)) { Say("名前（http:// は付けない）とIPアドレスを入力する", false); return; }
                    D.zone.RemoveAll(z => z.name.ToLowerInvariant() == name); D.zone.Add(new DnsRecord { name = name, ip = a.value.Trim() }); Apply(name + " を登録した");
                }, "primary");
            }
            if (D.dhcpServer)
            {
                Text(body, "DHCPで配る内容", "h2");
                var a = Field(body, "貸し出し範囲（最初）", D.dhcp.start); var b = Field(body, "貸し出し範囲（最後）", D.dhcp.end); var g = Field(body, "ゲートウェイ", D.dhcp.gateway); var d = Field(body, "DNSサーバー", D.dhcp.dns);
                Btn(Box(body, "row"), "適用", () =>
                {
                    if (!IpOk(a.value, false) || !IpOk(b.value, false) || !IpOk(g.value) || !IpOk(d.value)) { Say("IPアドレスの形が正しくない", false); return; }
                    if (Ip.Parse(a.value) > Ip.Parse(b.value)) { Say("貸し出し範囲は、最初を最後以下にする", false); return; }
                    D.dhcp.start = a.value.Trim(); D.dhcp.end = b.value.Trim(); D.dhcp.gateway = g.value.Trim(); D.dhcp.dns = d.value.Trim(); Apply("DHCPの設定を反映した");
                }, "primary");
                if (Node.Leases.Count > 0) { Text(body, "貸し出し中", "h2"); var t = Table(body, ("IPアドレス", 50), ("MACアドレス", 50)); foreach (var l in Node.Leases) Row(t, Ip.Text(l.Ip), l.Mac); }
            }
        }

        private void RouterConfig()
        {
            Text(body, "インターフェースのIPアドレス", "h2");
            Text(body, "1つのインターフェースが、1つのネットワークにつながる。「長さ」はプレフィックス長（/24 なら 24）。", "dim small");
            var t = bench
                ? Table(body, ("名前", 10), ("相手", 21), ("IPアドレス", 37), ("長さ", 14), ("", 18))
                : Table(body, ("名前", 12), ("つながる相手", 28), ("IPアドレス", 28), ("長さ", 14), ("", 18));
            for (var i = 0; i < D.ports.Count; i++)
            {
                var p = D.ports[i]; var l = Net.LinkAt(Node, i);
                var r = Row(t, p.name, l == null ? "空き" : l.Other(Node).Name, "", "", "");
                var ip = Input(r.ElementAt(2), p.ip); ip.style.width = new Length(95, LengthUnit.Percent); var n = Input(r.ElementAt(3), p.prefix.ToString(), "short"); n.style.width = bench ? 48 : 56;
                Btn(r.ElementAt(4), "適用", () =>
                {
                    if (!IpOk(ip.value) || !int.TryParse(n.value.Trim('/', ' '), out var x) || x < 1 || x > 30) { Say("IPアドレスか長さの形が正しくない", false); return; }
                    p.ip = ip.value.Trim(); p.prefix = x; Apply(p.name + " を変更した");
                }, "mini");
            }
        }

        // ───────── ルーティング・フィルタ・NAT ─────────
        private void Routes()
        {
            Text(body, "宛先に一致する行のうち、/の後ろの数字が最も大きい（最も細かい）ものを使う。", "dim small");
            var t = Table(body, ("宛先ネットワーク", 27), ("次のルーター", 24), ("出口", 23), ("距離", 10), ("", 16));
            foreach (var r in RouterSystem.Table(Net, Node).OrderByDescending(r => r.Prefix))
            {
                var peer = r.Port < 0 ? "到達不可" : D.ports[r.Port].name + " → " + (Net.LinkAt(Node, r.Port)?.Other(Node).Name.Replace("ルーター ", "") ?? "なし");
                var row = Row(t, r.Dest, r.Connected ? "直結" : Ip.Text(r.Via), peer, r.Metric.ToString(), "");
                if (!r.Usable) foreach (var c in row.Children()) c.Cls("bad");
                if (!r.Connected && (bench || D.kind != DeviceKind.Internet)) Btn(row.ElementAt(4), "削除", () =>
                {
                    var match = D.routes.FirstOrDefault(x => Ip.TryCidr(x.dest, out var n, out var p) && n == r.Net && p == r.Prefix && (Ip.TryParse(x.via, out var v) ? v : 0u) == r.Via && x.metric == r.Metric);
                    if (match != null) { D.routes.Remove(match); Apply(r.Dest + " の経路を削除した"); }
                }, "mini danger");
            }
            Text(body, "赤い行は、出口が切れているなどで今は使えない経路。", "dim small gap");
            if (D.kind == DeviceKind.Internet && !bench) { Text(body, "ここは通信事業者の設備なので、変更はできない。", "dim small"); return; }
            Text(body, "経路を追加", "h2");
            var a = Field(body, "宛先（例：192.168.4.0/24）", ""); var b = Field(body, "次のルーター", ""); var m = Field(body, "距離（メトリック）", "1", "short");
            Btn(Box(body, "row"), "追加", () =>
            {
                if (!a.value.Contains("/") || !Ip.TryCidr(a.value, out var n, out var p)) { Say("宛先は 192.168.4.0/24 の形で入力する", false); return; }
                if (!Ip.TryParse(b.value, out var via)) { Say("次のルーターのIPアドレスを入力する", false); return; }
                if (!D.ports.Any(x => Ip.TryParse(x.ip, out var y) && Ip.Same(y, via, x.prefix))) { Say("次のルーターは、このルーターと直接つながったネットワークにいなければならない", false); return; }
                if (!int.TryParse(m.value, out var metric) || metric < 1) { Say("距離は1以上の数字", false); return; }
                var dest = Ip.Text(n) + "/" + p;
                D.routes.RemoveAll(x => x.dest == dest && x.metric == metric);     // 同じ宛先・距離なら置き換える
                D.routes.Add(new RouteSpec { dest = dest, via = b.value.Trim(), metric = metric }); Apply(dest + " への経路を追加した（同じ宛先と距離の行は置き換え）");
            }, "primary");
        }

        private void Rules()
        {
            Text(body, "上から順に調べ、最初に一致したルールで決まる。どれにも一致しない通信は拒否する。", "dim small");
            var t = bench
                ? Table(body, ("番号", 7), ("動作", 10), ("送信元", 21), ("宛先", 21), ("種類", 12), ("", 29))
                : Table(body, ("番号", 8), ("動作", 11), ("送信元", 23), ("宛先", 23), ("種類", 13), ("", 22));
            for (var i = 0; i < D.rules.Count; i++)
            {
                var k = i; var r = D.rules[i];
                var row = Row(t, (i + 1).ToString(), r.allow ? "許可" : "拒否", r.src, r.dst, r.proto + (r.port > 0 ? " " + r.port : ""), "");
                row.ElementAt(1).Cls(r.allow ? "good" : "bad");
                var b = Box(row.ElementAt(5), "row");
                var up = Btn(b, "↑", () => { D.rules.RemoveAt(k); D.rules.Insert(k - 1, r); Apply("順番を入れ替えた"); }, "mini"); up.SetEnabled(i > 0);
                var dn = Btn(b, "↓", () => { D.rules.RemoveAt(k); D.rules.Insert(k + 1, r); Apply("順番を入れ替えた"); }, "mini"); dn.SetEnabled(i < D.rules.Count - 1);
                if (bench) { up.style.paddingLeft = up.style.paddingRight = dn.style.paddingLeft = dn.style.paddingRight = 5; }
                Btn(b, "削除", () => { D.rules.RemoveAt(k); Apply("ルール" + (k + 1) + " を削除した"); }, "mini danger");
            }
            Row(t, "―", "拒否", "any", "any", "any", "").Cls("dim");
            Text(body, "ルールを追加（一番上に入る）", "h2");
            var draft = ruleDraft; TextField src = null, dst = null, port = null;
            var a = Box(body, "field"); Text(a, "動作"); Toggle(a, "許可", "拒否", draft.allow, v => { Keep(); draft.allow = v; Draw(); });
            src = Field(body, "送信元（例：192.168.0.0/16）", draft.src); dst = Field(body, "宛先", draft.dst);
            var pr = Box(body, "field"); Text(pr, "種類"); foreach (var x in new[] { "any", "tcp", "udp", "icmp" }) Btn(pr, x, () => { Keep(); draft.proto = x; Draw(); }, "mini" + (draft.proto == x ? " on" : ""));
            port = Field(body, "宛先ポート（0 = すべて）", draft.port.ToString(), "short");
            void Keep() { draft.src = src.value; draft.dst = dst.value; if (int.TryParse(port.value.Trim(), out var v)) draft.port = v; }
            Btn(Box(body, "row"), "追加", () =>
            {
                var pText = port.value.Trim();
                var pt = 0;
                if (pText != "" && (!int.TryParse(pText, out pt) || pt < 0 || pt > 65535)) { Say("ポート番号は 0〜65535", false); return; }
                draft.src = src.value; draft.dst = dst.value; draft.port = pt;
                if (!Ip.TryCidr(draft.src, out _, out _) || !Ip.TryCidr(draft.dst, out _, out _)) { Say("送信元・宛先は any、198.51.100.66、192.168.0.0/16 のような形で入力する", false); return; }
                var r = draft.Copy(); r.src = r.src.Trim(); r.dst = r.dst.Trim(); D.rules.Insert(0, r); Apply("ルールを追加した：" + r);
            }, "primary");
        }
        private readonly RuleSpec ruleDraft = new RuleSpec { allow = false };

        private void FwLog()
        {
            if (Node.FwLogs.Count == 0) { Text(body, "まだ記録が無い。このファイアウォールを通る通信が、ここに記録される。", "dim"); return; }
            Text(body, "新しい順。許可した通信の返事は記録しない。", "dim small");
            var t = Table(body, ("時刻", 13), ("送信元", 25), ("宛先", 25), ("種類", 19), ("判定", 18));
            foreach (var l in Enumerable.Reverse(Node.FwLogs).Take(40))
            {
                var p = l.Packet;
                var r = Row(t, (l.Time / 1000).ToString("0.000") + " 秒", Ip.Text(p.Src), Ip.Text(p.Dst), p.Proto == Proto.Icmp ? "icmp" : p.Proto.ToString().ToLowerInvariant() + " " + p.DPort, (l.Allowed ? "許可" : "拒否") + (l.Rule >= 0 ? "（" + (l.Rule + 1) + "）" : "（既定）"));
                r.ElementAt(4).Cls(l.Allowed ? "good" : "bad");
            }
        }

        private void Nat()
        {
            Toggle(Box(body, "row"), "NAT：有効", "NAT：無効", D.nat, v => { D.nat = v; Apply(v ? "NATを有効にした" : "NATを無効にした"); });
            var o = Box(body, "field"); Text(o, "外側のインターフェース");
            for (var i = 0; i < D.ports.Count; i++) { var k = i; Btn(o, D.ports[i].name, () => { D.natPort = k; Apply(); }, "mini" + (D.natPort == i ? " on" : "")); }
            Text(body, "いまの変換の記録", "h2");
            if (Node.NatTable.Count == 0) Text(body, "まだ記録が無い。", "dim small");
            else { var t = Table(body, ("種類", 12), ("内側", 34), ("外側", 34), ("相手", 20)); foreach (var e in Enumerable.Reverse(Node.NatTable).Take(20)) Row(t, e.Proto.ToString().ToUpperInvariant(), Ip.Text(e.PrivateIp) + ":" + e.PrivatePort, Ip.Text(e.PublicIp) + ":" + e.PublicPort, Ip.Text(e.RemoteIp)); }
            Text(body, "静的NAT（外から中の1台へ）", "h2");
            var s = Table(body, ("外側のアドレス", 40), ("内側のアドレス", 40), ("", 20));
            foreach (var x in D.staticNat.ToList()) { var r = Row(s, x.publicIp, x.privateIp, ""); Btn(r.ElementAt(2), "削除", () => { D.staticNat.Remove(x); Apply("静的NATを削除した"); }, "mini danger"); }
            var add = Box(body, "row gap"); var a = Input(add, ""); a.textEdition.placeholder = "203.0.113.17"; var b = Input(add, ""); b.textEdition.placeholder = "192.168.7.80";
            Btn(add, "登録", () =>
            {
                if (!IpOk(a.value, false) || !IpOk(b.value, false)) { Say("外側と内側のIPアドレスを入力する", false); return; }
                D.staticNat.RemoveAll(x => x.publicIp == a.value.Trim()); D.staticNat.Add(new StaticNatSpec { publicIp = a.value.Trim(), privateIp = b.value.Trim() }); Apply("静的NATを登録した");
            }, "primary");
        }

        // ───────── 表と記録 ─────────
        private void Mac()
        {
            Text(body, "届いたフレームの送信元MACアドレスから、どのポートの先に誰がいるかを学習する。", "dim small");
            if (Node.MacTable.Count == 0) Text(body, "まだ何も学習していない。", "big gap");
            else
            {
                var t = Table(body, ("MACアドレス", 38), ("ポート", 20), ("VLAN", 14), ("つながる相手", 28));
                foreach (var m in Node.MacTable.OrderBy(m => m.Port)) Row(t, m.Mac, D.ports[m.Port].name, m.Vlan.ToString(), Net.LinkAt(Node, m.Port)?.Other(Node).Name ?? "");
            }
            Btn(Box(body, "row gap"), "表を消す", () => { Node.MacTable.Clear(); Draw(); }, "mini");
        }

        private void ArpTab()
        {
            Text(body, "同じネットワークの相手の、IPアドレスとMACアドレスの対応。ARPで調べた結果を覚えている。", "dim small");
            if (Node.ArpTable.Count == 0) { Text(body, "まだ記録が無い。", "big gap"); return; }
            var t = Table(body, ("IPアドレス", 36), ("MACアドレス", 42), ("ポート", 22));
            foreach (var a in Node.ArpTable) Row(t, Ip.Text(a.Ip), a.Mac, D.ports[a.Port].name);
            Btn(Box(body, "row gap"), "表を消す", () => { Node.ArpTable.Clear(); Draw(); }, "mini");
        }

        private void Log()
        {
            if (Node.Log.Count == 0) { Text(body, "まだ何も処理していない。", "dim"); return; }
            foreach (var r in Enumerable.Reverse(Node.Log).Take(25)) game.Ui.RecordCard(body, r);
        }

        // ───────── 接続 ─────────
        private void Links()
        {
            for (var i = 0; i < D.ports.Count; i++)
            {
                var k = i; var p = D.ports[i]; var l = Net.LinkAt(Node, i);
                var c = Box(body, "box"); var r = Box(c, "row between");
                var name = Box(r, "grow"); Text(name, p.name + "　" + (l == null ? "空き" : (l.Spec.wireless ? "無線 " : "") + "→ " + l.Other(Node).Name));
                if (l != null) Text(name, l.Up ? "接続中" : l.DownReason, "small " + (l.Up ? "good" : "bad"));
                var b = Box(r, "row");
                var fixedPort = !bench && (D.kind == DeviceKind.Internet || D.kind == DeviceKind.Attacker);
                if (fixedPort) continue;
                Toggle(b, "ポート有効", "ポート無効", p.enabled, v => { p.enabled = v; Apply(p.name + (v ? " を有効にした" : " を無効にした")); }, "mini");
                if (l == null) { Btn(b, pickFor == p.name ? "やめる" : "接続する", () => { pickFor = pickFor == p.name ? "" : p.name; Draw(); }, "mini primary"); }
                else if (l.Spec.locked) Text(b, "修理中", "bad small");
                else
                {
                    Toggle(b, "切断する", "つなぎ直す", !l.Spec.cut, v => { l.Spec.cut = !v; Apply(l.Spec.cut ? "ケーブルを切断した" : "ケーブルをつなぎ直した"); }, "mini");
                    Btn(b, "外す", () => { Net.Spec.links.Remove(l.Spec); message = "ケーブルを外した"; messageOk = true; game.NetworkChanged(); if (game.Ui.IsShowing(this)) Draw(); }, "mini danger");
                }
                if (l != null && !l.Spec.locked) LinkEditor(c, l.Spec, text => Apply(text), text => Say(text, false));
                if (pickFor != p.name || l != null) continue;
                var list = Box(c, "wrap gap");
                var any = false;
                foreach (var d in Net.Spec.devices.Where(d => d != D && (bench || d.area == D.area) && Net.Spec.FreePort(d.id) >= 0 && Net.Spec.LinkBetween(id, d.id) == null))
                {
                    any = true;
                    Btn(list, d.name, () => { Net.Spec.Connect(id, d.id, k); pickFor = ""; message = d.name + " とつないだ"; messageOk = true; game.NetworkChanged(); if (game.Ui.IsShowing(this)) Draw(); }, "mini");
                }
                if (!any) Text(list, bench ? "つなげる機器が無い" : "この地区に、空きポートのある機器が無い", "dim small");
            }
        }

        /// <summary>回線の条件（遅延・損失・帯域）。</summary>
        public static void LinkEditor(VisualElement parent, LinkSpec l, Action<string> ok, Action<string> bad)
        {
            var r = Box(parent, "wrap gap");
            Text(r, "遅延ms ", "dim small"); var d = Input(r, l.delay.ToString("0.#"), "short"); Text(r, "  損失% ", "dim small"); var s = Input(r, l.loss.ToString("0.#"), "short"); Text(r, "  帯域Mbps ", "dim small"); var w = Input(r, l.bandwidth.ToString("0.##"), "short");
            Btn(r, "変更", () =>
            {
                const System.Globalization.NumberStyles style = System.Globalization.NumberStyles.Float;
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                if (!float.TryParse(d.value.Trim(), style, inv, out var x) || !(x >= 1 && x <= 2000)) { bad("遅延は 1〜2000 ミリ秒"); return; }
                if (!float.TryParse(s.value.Trim(), style, inv, out var y) || !(y >= 0 && y <= 100)) { bad("損失は 0〜100 %"); return; }
                if (!float.TryParse(w.value.Trim(), style, inv, out var z) || !(z >= 0.05f && z <= 10000)) { bad("帯域は 0.05〜10000 Mbps"); return; }
                l.delay = x; l.loss = y; l.bandwidth = z; ok("回線の条件を変えた");
            }, "mini");
        }
    }
}
