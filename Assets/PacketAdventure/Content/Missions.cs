using System;
using System.Linq;
using PacketAdventure.Net;

namespace PacketAdventure.Content
{
    /// <summary>全ミッション。新しいミッションはこの一覧に足すだけでよい（Fault で障害を起こし、Steps の判定で確かめる）。</summary>
    public static class Missions
    {
        public static Mission Find(string id) => All.FirstOrDefault(m => m.Id == id);

        private static Objective O(string marker, string text, string hint, Func<MissionContext, bool> done) => new Objective(marker, text, hint, done);
        private static Objective Q(string text, string question, int answer, string explain, params string[] options) =>
            new Objective(text, "これまでに観察したことを思い出そう。間違えても何度でも答えられる。", c => new Question(question, answer, explain, options));
        private static string[] L(params string[] lines) => lines;
        private const string Easy = "初級", Mid = "中級", Hard = "上級";
        private const string Home = "http://www.city.net/", Portal = "http://192.168.7.80/", PublicPortal = "http://203.0.113.17/";

        private static bool FwAllows(MissionContext c, string src, string dst, int port)
        {
            var rules = c.Net.Node("fw").Spec.rules;
            var i = FirewallSystem.Match(rules, new Packet { Src = Ip.Parse(src), Dst = Ip.Parse(dst), Proto = Proto.Tcp, SPort = 50000, DPort = port, Flags = TcpFlags.Syn });
            return i >= 0 && rules[i].allow;
        }

        public static readonly Mission[] All =
        {
            // ───────── 中央広場 ─────────
            new Mission
            {
                Id = "m1", Title = "はじめての通信", Area = "plaza", Giver = "リン", Kind = "配送ミッション", Level = Easy, Main = true, Chips = 40,
                Intro = L("起動おめでとう、探索ロボット！ 私はリン、この広場の案内係だよ。", "この都市は、すべての機械がネットワークでつながって動いているの。", "まずは目を慣らそう。スキャン（Fキー）で周りの機器を見てから、PC-A を調べてみて。"),
                Steps = new[]
                {
                    O("pc-a", "F キーで周囲をスキャンする", "F キーを押すと、近くの機器の名前と、光る通信ケーブルが浮かび上がる。", c => c.Scans > 0),
                    O("pc-a", "PC-A に近づき、E キーで調べる", "広場の西側にある、画面の光る端末。黄色い目印を追いかけよう。", c => c.Seen.Contains("pc-a")),
                    O("pc-a", "PC-A から PC-B（192.168.1.11）へ ping を送る", "PC-A の「通信」タブで、種類を ping、宛先を 192.168.1.11 にして実行。", c => c.Did("ping", "pc-a", "192.168.1.11") != null),
                    O("sw1", "スイッチ SW-1 を調べ、「MACアドレス表」を開く", "PC-A と PC-B の間にある、平たい箱型の施設。いまの ping がここを通った。", c => c.Seen.Contains("sw1:mac")),
                },
                Outro = L("PC-A の光るカプセルが、スイッチを通って PC-B に届いて、返事が戻ってきたね。", "こういう1つの建物や部屋の中のネットワークを LAN っていうの。スイッチは LAN の交差点だよ。"),
                Pedia = L("lan", "ping", "packet", "pc", "switch"),
            },
            new Mission
            {
                Id = "m2", Title = "サーバーへデータを届けろ", Area = "plaza", Giver = "リン", Kind = "配送ミッション", Level = Easy, Main = true, Requires = L("m1"), Unlock = "connect",
                Intro = L("次は本番。PC-A のデータを「データ保管サーバー」（192.168.10.5）へ届けてほしいの。", "ただし、サーバーは別のネットワークにいる。スイッチだけではたどり着けない。", "2つのネットワークをつなぐ「ルーター」が、どうやって道を選ぶか見てきて。"),
                Steps = new[]
                {
                    O("r1", "ルーター R1 を調べ、「ルーティング表」を開く", "回る輪のついた塔がルーター。192.168.10.0/24 への道が載っている。", c => c.Seen.Contains("r1:routes")),
                    O("pc-a", "PC-A から 192.168.10.5 へデータ送信（TCP）を成功させる", "PC-A の「通信」タブで、種類を「データ送信(TCP)」、宛先を 192.168.10.5 にする。", c => c.Did("TCP", "pc-a", "192.168.10.5") != null),
                    O("pc-a", "もう一度送り、P キーで一時停止して N キーで5回以上「1ステップ」進める", "通信が始まったら P。N を押すたびに、どこか1台の機器が処理を1つ行う。画面下に処理の内容が出る。", c => c.ManualSteps >= 5),
                    Q("Q キーで確認問題に答える", "PC-A（192.168.1.10）から 192.168.10.5 へ送るとき、PC-A が最初にフレームを渡す相手（宛先MAC）は？", 1,
                        "宛先が別のネットワークなので、まずデフォルトゲートウェイ（ルーター R1）に渡す。IP の宛先はサーバーのまま、MAC の宛先だけが区間ごとに変わる。",
                        "データ保管サーバー", "ルーター R1（デフォルトゲートウェイ）", "スイッチ SW-1"),
                },
                Outro = L("届いた！ スイッチは「同じネットワークの中」、ルーターは「ネットワークとネットワークの間」を受け持つんだね。", "東の橋のゲートを開けたよ。接続地区のみんなが助けを待ってる。もちろん、ここにはいつでも戻ってきてね。"),
                Pedia = L("router", "server", "ipaddr", "gateway", "tcp"),
            },
            new Mission
            {
                Id = "s1", Title = "案内端末のひとりごと", Area = "plaza", Giver = "リン", Kind = "調査ミッション", Level = Mid, Requires = L("m2"), Chips = 40,
                Intro = L("広場の案内端末が変なの。となりの PC とは話せるのに、サーバーには届かないんだって。", "ケーブルもルーターも正常。となると、端末の設定かな？"),
                Fault = n => n.Device("pc-g").gateway = "192.168.1.254",
                Steps = new[]
                {
                    O("pc-g", "案内端末から PC-A（192.168.1.10）へ ping を送り、届くことを確かめる", "同じネットワークの中なら届くはず。", c => c.Did("ping", "pc-g", "192.168.1.10") != null),
                    O("pc-g", "案内端末から 192.168.10.5 へ ping を送り、失敗のしかたを見る", "どの機器の返事が無いのか、画面下の記録に出る。", c => c.Did("ping", "pc-g", "192.168.10.5", false) != null),
                    O("pc-g", "案内端末の設定を直し、192.168.10.5 へ届くようにする", "デフォルトゲートウェイは、このLANにいるルーターのアドレス（R1 の if0）でなければならない。", c => c.Ping("pc-g", "192.168.10.5")),
                },
                Outro = L("ゲートウェイの番地が、いない相手になっていたんだね。", "「近くには届くのに遠くに届かない」ときは、まずゲートウェイを疑う。覚えておこう。"),
                Pedia = L("gateway", "subnet"),
            },

            // ───────── 接続地区 ─────────
            new Mission
            {
                Id = "m3", Title = "ケーブルをつなげ", Area = "connect", Giver = "カイ", Kind = "構築ミッション", Level = Easy, Main = true, Requires = L("m2"),
                Intro = L("お、新顔のロボットか。俺はカイ、接続地区の配線工だ。", "PC-C と PC-D を入れ替えたばかりで、ケーブルがまだつながってねえ。", "スイッチ SW-C1 の「接続」タブから、2台をつないでくれ。空いているポートならどこでもいい。"),
                Fault = n => n.links.RemoveAll(l => l.a == "pc-c" || l.a == "pc-d"),
                Steps = new[]
                {
                    O("sw-c1", "SW-C1 に PC-C をつなぐ", "SW-C1 を調べて「接続」タブ → 空きポートの「接続する」→ PC-C を選ぶ。", c => c.Net.Spec.LinkBetween("pc-c", "sw-c1") != null),
                    O("sw-c1", "SW-C1 に PC-D をつなぐ", "同じように、別の空きポートへ。", c => c.Net.Spec.LinkBetween("pc-d", "sw-c1") != null),
                    O("pc-c", "PC-C から PC-D（192.168.2.12）へ ping を送る", "PC-C の「通信」タブから。", c => c.Did("ping", "pc-c", "192.168.2.12") != null),
                },
                Outro = L("よし、つながった。1本のケーブルから全部が始まるんだ。", "だがスイッチの賢さは配線だけじゃねえ。次はその頭の中を見せてやる。"),
                Pedia = L("cable", "switch"),
            },
            new Mission
            {
                Id = "m4", Title = "スイッチの記憶", Area = "connect", Giver = "カイ", Kind = "調査ミッション", Level = Easy, Main = true, Requires = L("m3"),
                Intro = L("スイッチは、どのポートの先に誰がいるかを自分で覚える。それが MAC アドレス表だ。", "いまは記憶を消してある。通信させると、どう埋まっていくか見てみな。"),
                Steps = new[]
                {
                    O("sw-c1", "SW-C1 の「MACアドレス表」を開き、空であることを見る", "SW-C1 を調べて「MACアドレス表」タブへ。", c => c.Seen.Contains("sw-c1:mac")),
                    O("pc-c", "PC-C から PC-D（192.168.2.12）へ ping を送る", "最初のフレーム（ARP要求）は全員に届き、返事は1台だけに届く。違いを見よう。", c => c.Did("ping", "pc-c", "192.168.2.12") != null),
                    O("sw-c1", "もう一度 SW-C1 の「MACアドレス表」を開く", "通信した機器のMACアドレスとポートが記録されている。", c => c.Seen.Contains("sw-c1:mac")),
                    new Objective("Q キーで確認問題に答える", "SW-C1 のMACアドレス表と、PC-D を調べたときに出るMACアドレスを見比べよう。", c =>
                    {
                        var sw = c.Net.Node("sw-c1");
                        var mac = c.Net.Node("pc-d").Spec.Mac(0);
                        var learned = sw.MacTable.Find(m => m.Mac == mac);
                        var l = c.Net.Spec.LinkBetween("pc-d", "sw-c1");
                        var port = learned != null ? learned.Port : l == null ? 1 : l.a == "sw-c1" ? l.ap : l.bp;
                        return new Question("PC-D のMACアドレスは " + mac + "。SW-C1 はこれをどのポートとして覚えた？", port,
                            "スイッチは、届いたフレームの「送信元MAC」と「入ってきたポート」を組にして覚える。だから次からは、そのポートにだけ送れる。", sw.Spec.ports.Select(p => p.name).ToArray());
                    }),
                },
                Outro = L("そう、送信元を見て覚え、宛先を見て送る。知らない宛先なら全員に送る。それだけだ。", "たったそれだけで、無駄な通信がぐっと減るんだぜ。"),
                Pedia = L("mac", "arp", "frame"),
            },
            new Mission
            {
                Id = "m5", Title = "地区の通信網を復旧せよ", Area = "connect", Giver = "カイ", Kind = "調査ミッション", Level = Mid, Main = true, Requires = L("m4"), Unlock = "routing", Chips = 80,
                Intro = L("まずい、地区の南側が丸ごと切れちまった！", "SW-C2 の先にいる PC-E（192.168.2.13）に誰も届かねえ。原因は1つとは限らないぞ。", "近い所から順番に確かめるのが、障害調査のコツだ。"),
                Fault = n => { n.Device("sw-c2").ports[0].enabled = false; n.Device("pc-e").ports[0].ip = "192.168.3.13"; },
                Steps = new[]
                {
                    O("pc-c", "PC-C から 192.168.2.13 へ ping を送り、どこで止まるか見る", "パケットが SW-C1 から先へ進まないことに注目。", c => c.Did("ping", "pc-c", "192.168.2.13", false) != null),
                    O("sw-c2", "SW-C1 と SW-C2 の間を復旧する", "F のスキャンで赤く見えるケーブルが切れている場所。SW-C2 の「接続」タブで、無効になっているポートを有効にする。", c => c.Net.Links.Any(l => l.Up && (l.A.Id == "sw-c1" && l.B.Id == "sw-c2" || l.A.Id == "sw-c2" && l.B.Id == "sw-c1"))),
                    O("pc-e", "まだ届かない。PC-E の設定を調べて直す", "PC-E のIPアドレスは 192.168.2.13 のはず。いまの値はこのLANのネットワーク（192.168.2.0/24）に合っているだろうか。", c => c.Ping("pc-c", "192.168.2.13")),
                    O("pc-e", "PC-E から http://192.168.10.5/ を開き、広場のサーバーまで届くことを確かめる", "PC-E の「通信」タブで種類を「Webを開く」にする。", c => c.Did("HTTP", "pc-e", "http://192.168.10.5/") != null),
                },
                Outro = L("ポートの無効化とアドレスの間違い、二重の障害だったか。1つ直して終わりにしなかったのは偉いぞ。", "北の通信地区へのゲートが開いた。ルーター塔のソラによろしくな。"),
                Pedia = L("subnet", "ipaddr", "trouble"),
            },
            new Mission
            {
                Id = "s2", Title = "ハブとスイッチ、何が違う？", Area = "connect", Giver = "カイ", Kind = "調査ミッション", Level = Easy, Requires = L("m4"), Chips = 40,
                Intro = L("東の隅に、骨董品の「ハブ」が残ってる。スイッチの先祖みたいなもんだ。", "PC-H1 から PC-H2 へ送って、無関係の PC-H3 に何が起きるか見てこい。2回送るのがミソだ。"),
                Steps = new[]
                {
                    O("pc-h1", "PC-H1 から PC-H2（192.168.2.22）へ ping を2回送る", "2回目はARPが済んでいるので、ping だけの動きがよくわかる。", c => c.Comms.Count(x => x.Kind == "ping" && x.FromId == "pc-h1" && x.ResolvedIp == Ip.Parse("192.168.2.22") && x.Ok) >= 2),
                    O("pc-h3", "PC-H3 を調べ、「記録」タブを開く", "PC-H3 に届いたフレームと、その扱いが残っている。", c => c.Seen.Contains("pc-h3:log")),
                    Q("Q キーで確認問題に答える", "PC-H1 から PC-H2 への ping で、ハブにつながる PC-H3 には何が起きた？", 2,
                        "ハブはMACアドレスを見ないので、全員に同じ信号を流す。PC-H3 は宛先MACが自分ではないと気づいて捨てる。無駄な通信が増え、盗み見もされやすい。",
                        "何も届かなかった", "代わりに返事をした", "届いたが、自分宛てではないので捨てた"),
                },
                Outro = L("ハブは全員に叫ぶ拡声器、スイッチは相手にだけ話す内線電話ってとこだな。"),
                Pedia = L("hub"),
            },
            new Mission
            {
                Id = "s3", Title = "電波の届く距離", Area = "connect", Giver = "カイ", Kind = "調査ミッション", Level = Easy, Requires = L("m3"), Chips = 40,
                Intro = L("巡回タブレットが「圏外」だって騒いでる。ケーブルの無い端末は、アクセスポイントの電波が頼りだ。", "AP-1 の電波の強さを調べて、タブレットまで届くようにしてくれ。"),
                Fault = n => n.Device("ap").radio = 1,
                Steps = new[]
                {
                    O("tablet", "巡回タブレットを調べる", "南西のすみに浮かんでいる小さな端末。", c => c.Seen.Contains("tablet")),
                    O("ap", "AP-1 の電波の強さを変え、タブレットまで届かせる", "AP-1 の「設定」タブ。床の光る輪が電波の届く範囲。", c => c.Net.Links.Any(l => l.Spec.wireless && l.Up)),
                    O("tablet", "タブレットから http://192.168.10.5/ を開く", "無線で AP へ、そこから先は有線のネットワークを通っていく。", c => c.Did("HTTP", "tablet", "http://192.168.10.5/") != null),
                },
                Outro = L("アクセスポイントは「無線と有線の通訳」だ。電波は強ければいいってもんでもない。隣の電波とぶつかるからな。"),
                Pedia = L("ap", "wifi"),
            },

            // ───────── 通信地区 ─────────
            new Mission
            {
                Id = "m6", Title = "道しるべの塔", Area = "routing", Giver = "ソラ", Kind = "構築ミッション", Level = Mid, Main = true, Requires = L("m5"),
                Intro = L("ようこそ、ルーター塔の丘へ。私はソラ、この都市の道案内を管理しています。", "R2 の道しるべ（ルーティング表）の一部が消えてしまい、サーバー地区（192.168.4.0/24）へ誰も行けません。", "R3 は R2 から見て 10.0.3.2 にいます。R3 経由の道を R2 に書き加えてください。"),
                Fault = n => n.Device("r2").routes.RemoveAll(r => r.dest == "192.168.4.0/22" || r.dest == "0.0.0.0/0"),
                Steps = new[]
                {
                    O("pc-r", "観測端末 PC-R から 192.168.4.80 へ ping を送り、R2 の返事を見る", "R2 から「到達不能(経路なし)」という ICMP の通知が返ってくる。", c => c.Did("ping", "pc-r", "192.168.4.80", false) != null),
                    O("r2", "R2 の「ルーティング表」を開く", "192.168.4.x に一致する行が無い。", c => c.Seen.Contains("r2:routes")),
                    O("r2", "R2 に、192.168.4.0/24 への経路（次のルーター 10.0.3.2）を追加する", "宛先 192.168.4.0/24、次のルーター 10.0.3.2、メトリック 1。", c => c.Ping("pc-r", "192.168.4.80")),
                    O("pc-r", "PC-R からもう一度 192.168.4.80 へ ping を送る", "今度は R3 → R5 を通ってサーバー地区まで届く。", c => c.Did("ping", "pc-r", "192.168.4.80") != null),
                },
                Outro = L("道が戻りました。ルーターは全体の地図を持ちません。「次にどこへ渡すか」だけを知っているのです。", "それが何台もつながって、遠くまで届く。美しいでしょう？"),
                Pedia = L("routing", "router", "icmp"),
            },
            new Mission
            {
                Id = "m7", Title = "行きの道、帰りの道", Area = "routing", Giver = "ソラ", Kind = "調査ミッション", Level = Hard, Main = true, Requires = L("m6"), Unlock = "server", Chips = 90,
                Intro = L("大変です。R2 と R3 の間の光回線が事故で切れました。すぐには直せません。", "南回りの R4 は無事です。R4 は R2 から見て 10.0.4.2、R5 から見て 10.0.6.1 にいます。", "忘れないで。通信には行きだけでなく、帰りの道も必要です。"),
                Fault = n => { var l = n.LinkBetween("r2", "r3"); l.cut = true; l.locked = true; },
                Steps = new[]
                {
                    O("pc-r", "PC-R から 192.168.4.80 へ経路調査（traceroute）を実行する", "「通信」タブで種類を「経路調査」にする。どこで途切れるかがわかる。", c => c.Did("traceroute", "pc-r", "192.168.4.80", null) != null),
                    O("r2", "R2 の経路を変え、192.168.4.80 宛てが R4 へ向かうようにする", "192.168.4.0/22 の次のルーターを 10.0.4.2 に変える（いまの行を消して追加してもよい）。", c => c.RouteVia("r2", "192.168.4.80") == "r4"),
                    O("r5", "R5 の経路も変え、西へ帰るパケットが R4 を通るようにする", "R5 の 192.168.0.0/16 の次のルーターを 10.0.6.1 に変える。", c => c.RouteVia("r5", "192.168.3.10") == "r4"),
                    O("pc-r", "PC-R から 192.168.4.80 へ ping を成功させる", "行き R2→R4→R5、帰り R5→R4→R2。スキャンしながら眺めてみよう。", c => c.Did("ping", "pc-r", "192.168.4.80") != null),
                },
                Outro = L("お見事。片道だけ直しても、返事が帰ってこられなければ「届かない」のと同じなのです。", "本物のネットワークでは、OSPF や BGP という仕組みで、ルーター同士が自動で道を教え合います。", "サーバー地区への橋が通れるようになりました。"),
                Pedia = L("traceroute", "dynamic", "routing"),
            },
            new Mission
            {
                Id = "s4", Title = "終わらない旅", Area = "routing", Giver = "ソラ", Kind = "調査ミッション", Level = Hard, Requires = L("m6"), Chips = 50,
                Intro = L("奇妙な報告です。サーバー地区宛てのパケットが、R2 と R4 の間を行ったり来たりしているそうです。", "経路調査で確かめて、輪を断ち切ってください。"),
                Fault = n =>
                {
                    foreach (var r in n.Device("r2").routes) if (r.dest == "192.168.4.0/22") r.via = "10.0.4.2";
                    foreach (var r in n.Device("r4").routes) if (r.via == "10.0.6.2") r.via = "10.0.4.1";
                },
                Steps = new[]
                {
                    O("pc-r", "PC-R から 192.168.4.80 へ経路調査を実行し、最後まで見る", "同じ2台が交互に並ぶはず。O キーで早送りできる。", c => c.Did("traceroute", "pc-r", "192.168.4.80", null) != null),
                    Q("Q キーで確認問題に答える", "輪に入ったパケットが永遠に回り続けないのは、なぜ？", 0,
                        "ルーターを1台通るたびに TTL が1減り、0になると捨てられる。経路調査は、この「時間超過」の通知をわざと起こして道順を調べている。",
                        "TTL が1ずつ減り、なくなると捨てられるから", "ルーターが疲れて止まるから", "スイッチが輪を見つけて切るから"),
                    O("r4", "R4（または R2）の経路を直し、192.168.4.80 へ届くようにする", "R4 から見て、サーバー地区は R5（10.0.6.2）の方向。", c => c.Ping("pc-r", "192.168.4.80")),
                },
                Outro = L("ルーティングループ。設定を1行間違えるだけで生まれる、恐ろしい輪です。TTL は最後の安全装置なのですね。"),
                Pedia = L("ttl", "traceroute"),
            },
            new Mission
            {
                Id = "s5", Title = "いちばん詳しい道しるべ", Area = "routing", Giver = "ソラ", Kind = "構築ミッション", Level = Hard, Requires = L("m7"), Chips = 50,
                Intro = L("DNSサーバー（192.168.4.53）宛ての通信だけを、空いている R4 側へ流したいのです。", "他のサーバー宛ては、今までどおり R3 を通してください。", "ヒントは「最長一致」。複数の道に一致したら、より細かく書かれた方が選ばれます。"),
                Steps = new[]
                {
                    O("r2", "R2 に経路を足し、192.168.4.53 だけが R4、192.168.4.80 は R3 へ向かうようにする", "宛先を 192.168.4.53/32（1台だけを表す）、次のルーターを 10.0.4.2 にする。", c => c.RouteVia("r2", "192.168.4.53") == "r4" && c.RouteVia("r2", "192.168.4.80") == "r3"),
                    O("pc-r", "PC-R から www.city.net の名前を調べる（DNS）", "「通信」タブで種類を「名前を調べる(DNS)」にする。R4 を通ることを目で確かめよう。", c => c.Did("DNS", "pc-r", "www.city.net") != null),
                    Q("Q キーで確認問題に答える", "表に 0.0.0.0/0、192.168.0.0/16、192.168.4.0/24 がある。192.168.4.80 宛てに使われるのは？", 2,
                        "3つとも一致するが、プレフィックスが最も長い（一致するビット数が最も多い）/24 が選ばれる。0.0.0.0/0 は「どれにも合わないとき」のデフォルトルート。",
                        "0.0.0.0/0", "192.168.0.0/16", "192.168.4.0/24"),
                },
                Outro = L("完璧です。この規則があるから、大まかな道と例外の道を一緒に書けるのです。"),
                Pedia = L("longest", "subnet"),
            },

            // ───────── サーバー地区 ─────────
            new Mission
            {
                Id = "m8", Title = "名前を失った都市", Area = "server", Giver = "ノア", Kind = "調査ミッション", Level = Mid, Main = true, Requires = L("m7"),
                Intro = L("ぼくはノア、サーバーの管理人。困ったな、市の公式ページが開けないって苦情が殺到してるんだ。", "でも Webサーバーは元気に動いてる。運用端末 PC-S で確かめてみて。"),
                Fault = n => n.Device("dns").zone.RemoveAll(z => z.name == "www.city.net"),
                Steps = new[]
                {
                    O("pc-s", "PC-S で http://www.city.net/ を開いてみる", "失敗する。どの段階で止まったかを読もう。", c => c.Did("HTTP", "pc-s", "http://www.city.net/", false) != null),
                    O("pc-s", "名前の代わりにIPアドレスで http://192.168.4.80/ を開く", "これで開けるなら、道もサーバーも正常。残る犯人は…？", c => c.Did("HTTP", "pc-s", "http://192.168.4.80/") != null),
                    O("dns", "DNSサーバーに www.city.net → 192.168.4.80 を登録する", "DNSサーバーの「設定」タブで、名前とIPアドレスを追加する。", c => c.Http("pc-s", Home)),
                    O("pc-s", "PC-S で http://www.city.net/ を開く", "DNSに聞く → IPアドレスがわかる → TCPで接続 → HTTPで要求、の順に進む。", c => c.Did("HTTP", "pc-s", "http://www.city.net/") != null),
                },
                Outro = L("戻った！ 人は名前で呼び、機械は番号で探す。その間をつなぐ電話帳が DNS なんだ。", "「名前では駄目、番号なら開ける」なら DNS の問題。切り分けの定番だよ。"),
                Pedia = L("dns", "http", "url", "server"),
            },
            new Mission
            {
                Id = "m9", Title = "のぞき見されない手紙", Area = "server", Giver = "ノア", Kind = "構築ミッション", Level = Mid, Main = true, Requires = L("m8"), Unlock = "research", Chips = 80,
                Intro = L("HTTP の中身は、途中の機器から丸見えなんだ。市民の個人情報を扱うなら、それじゃまずい。", "Webサーバーの HTTPS を有効にして、暗号化された通信にしよう。"),
                Fault = n => n.Device("web").https = false,
                Steps = new[]
                {
                    O("pc-s", "PC-S で http://www.city.net/ を開き、「データの中身」が読めることを見る", "一時停止（P）してステップ（N）で進めると、画面下に「データの中身」が出る。", c => c.Did("HTTP", "pc-s", "http://www.city.net/") != null),
                    O("web", "Webサーバーの HTTPS（443番）を有効にする", "Webサーバーの「設定」タブ。証明書の名前は www.city.net のままにする。", c => c.Http("pc-s", "https://www.city.net/")),
                    O("pc-s", "PC-S で https://www.city.net/ を開く", "ClientHello → 証明書 → 鍵の確認 のあと、中身が「読めない」に変わる。", c => c.Did("HTTPS", "pc-s", "https://www.city.net/") != null),
                    Q("Q キーで確認問題に答える", "HTTPS の通信を途中で見ている人に、わかってしまうものは？", 1,
                        "暗号化されるのはアプリケーション層のデータ。届けるために必要なIPアドレスやポート番号は隠れない。",
                        "開いたページの文章", "宛先のIPアドレス", "送ったパスワード"),
                },
                Outro = L("証明書は「本物の www.city.net です」という身分証。暗号化と本人確認、両方そろって安全になるんだ。", "研究地区への橋を開けておいたよ。あそこの博士はちょっと変わってるけど、いい人だから。"),
                Pedia = L("https", "tls", "http"),
            },
            new Mission
            {
                Id = "s6", Title = "住所をください", Area = "server", Giver = "ノア", Kind = "調査ミッション", Level = Mid, Requires = L("m8"), Chips = 50,
                Intro = L("新入り端末 PC-N には、まだIPアドレスが無い。DHCPサーバーに「ください」と頼めば自動でもらえるんだ。", "…のはずなんだけど、もらった設定だと外へ出られないらしい。何か配り間違えてるのかも。"),
                Fault = n => n.Device("dhcp").dhcp.gateway = "192.168.4.254",
                Steps = new[]
                {
                    O("pc-n", "PC-N で「アドレスをもらう(DHCP)」を実行する", "DISCOVER → OFFER → REQUEST → ACK の4段階を見よう。", c => c.Did("DHCP", "pc-n", null) != null),
                    O("dhcp", "DHCPサーバーが配るゲートウェイを正しくする", "この地区のルーターは R5 の if2（192.168.4.1）。", c => c.Probe("pc-n", (n, d) => { CommSystem.Dhcp(n, d); n.RunToEnd(); return CommSystem.Ping(n, d, "192.168.10.5"); }).Ok),
                    O("pc-n", "PC-N でもう一度DHCPを実行し、http://www.city.net/map を開く", "設定は、もらい直すまで古いまま。", c => c.Did("HTTP", "pc-n", "http://www.city.net/map") != null && c.Net.Node("pc-n").Spec.gateway == "192.168.4.1"),
                },
                Outro = L("ありがとう！ DHCPを1か所直せば、何百台もの端末が正しくなる。逆に間違えると、何百台も巻きこむってことだね。"),
                Pedia = L("dhcp"),
            },

            // ───────── 通信研究地区 ─────────
            new Mission
            {
                Id = "m10", Title = "3回のあいさつ", Area = "research", Giver = "ドクター・ミナ", Kind = "調査ミッション", Level = Mid, Main = true, Requires = L("m9"),
                Intro = L("フフフ、よく来たね。私はミナ、通信研究所の所長だ。", "TCP は、データを送る前に必ず「あいさつ」を3回交わす。君はその瞬間を見たことがあるかね？", "LAB-A から LAB-B へ送って、止めながらじっくり観察したまえ。今日は回線の雑音を消しておいた。"),
                Fault = n => n.LinkBetween("r6", "lab-b").loss = 0,
                Steps = new[]
                {
                    O("lab-a", "LAB-A から 192.168.6.10 へデータ送信(TCP)を始め、P で止めて N で8回以上進める", "SYN・SYN+ACK・ACK の文字に注目。", c => c.ManualSteps >= 8 && c.Net.Comms.Any(x => x.Kind == "TCP" && x.FromId == "lab-a")),
                    Q("Q キーで確認問題に答える", "TCP の接続が始まるときの順番は？", 2,
                        "①SYN：つないでいい？ ②SYN+ACK：いいよ、こっちもつなぐよ ③ACK：了解。双方が相手に届くことを確かめてから、データを送る。",
                        "ACK → SYN → FIN", "SYN → ACK → SYN", "SYN → SYN+ACK → ACK"),
                    O("lab-a", "LAB-A から 192.168.6.10 へのデータ送信(TCP)を最後まで成功させる", "O キーで再生速度を上げられる。", c => c.Did("TCP", "lab-a", "192.168.6.10") != null),
                },
                Outro = L("これが3ウェイハンドシェイク。終わるときは FIN で別れを告げる。礼儀正しいプロトコルだろう？"),
                Pedia = L("handshake", "tcp", "port"),
            },
            new Mission
            {
                Id = "m11", Title = "確実さか、速さか", Area = "research", Giver = "ドクター・ミナ", Kind = "調査ミッション", Level = Mid, Main = true, Requires = L("m10"), Unlock = "defense", Chips = 80,
                Intro = L("次は雑音を戻した回線だ。5個に1個は途中で消える、ひどい回線さ。", "ここで UDP と TCP に同じ10個のデータを運ばせる。さあ、どちらが勝つかな？"),
                Steps = new[]
                {
                    O("lab-a", "LAB-A から 192.168.6.10 へ「データ送信(UDP)」で10個送る", "送りっぱなし。消えた分はどうなる？", c => c.Comms.Any(x => x.Kind == "UDP" && x.FromId == "lab-a" && x.Sent >= 10)),
                    O("lab-a", "LAB-A から 192.168.6.10 へ「データ送信(TCP)」で10個送る", "確認応答が来ない分は再送される。O キーで早送りできる。", c => c.Comms.Any(x => x.Kind == "TCP" && x.Ok && x.Sent >= 10)),
                    Q("Q キーで確認問題に答える", "ビデオ通話で UDP がよく使われるのは、なぜ？", 0,
                        "少し欠けても、再送を待って遅れるより今の映像を出す方が大事だから。ファイルやWebページのように1つも欠けてはいけないものには TCP が向く。",
                        "多少欠けても、遅れない方が大事だから", "UDP は必ず届くから", "UDP は暗号化されているから"),
                },
                Outro = L("どちらが偉いという話ではない。目的に合わせて選ぶ、それが工学だ。", "ところで、防衛地区が騒がしい。君の観察眼が必要だろう。行きたまえ。"),
                Pedia = L("udp", "tcp", "retrans"),
            },
            new Mission
            {
                Id = "s7", Title = "まとめて送る勇気", Area = "research", Giver = "ドクター・ミナ", Kind = "実験ミッション", Level = Hard, Requires = L("m10"), Chips = 50,
                Intro = L("遠い星と通信すると思いたまえ。1個送るたびに返事を待っていたら、日が暮れてしまう。", "返事を待たずに何個まで送っていいか、それが「ウィンドウサイズ」だ。比べてごらん。"),
                Fault = n => { var l = n.LinkBetween("r6", "lab-b"); l.loss = 0; l.delay = 100; n.Device("lab-a").tcpWindow = 1; },
                Steps = new[]
                {
                    O("lab-a", "ウィンドウサイズ1のまま、LAB-A から 192.168.6.10 へTCPで10個送る", "終わったら「経過時間」を覚えておこう。", c => c.Comms.Any(x => x.Kind == "TCP" && x.Ok && x.Sent >= 10)),
                    O("lab-a", "ウィンドウサイズを変え、10個を 1000 ms 以内に送る", "LAB-A の「設定」タブで、ウィンドウサイズを大きくする。", c => c.Comms.Any(x => x.Kind == "TCP" && x.Ok && x.Sent >= 10 && x.Elapsed <= 1000)),
                },
                Outro = L("同じ回線なのに何倍も速い！ 実際のTCPは、混雑の様子を見ながらウィンドウを自動で伸び縮みさせている。これを輻輳制御という。"),
                Pedia = L("window"),
            },
            new Mission
            {
                Id = "s8", Title = "7枚の包み紙", Area = "research", Giver = "ドクター・ミナ", Kind = "学習ミッション", Level = Mid, Requires = L("m10"), Chips = 40,
                Intro = L("通信は役割ごとに層に分かれている。それを整理したのが OSI 参照モデル、7つの層だ。", "データは上の層から順に包まれ、相手側で順にほどかれる。3問、答えてもらおうか。"),
                Steps = new[]
                {
                    Q("問1：Q キーで答える", "スイッチは宛先MACアドレスを見て転送する。これは第何層の仕事？", 1, "MACアドレスとフレームはデータリンク層（第2層）。だからスイッチは「L2スイッチ」とも呼ばれる。", "第1層 物理層", "第2層 データリンク層", "第3層 ネットワーク層"),
                    Q("問2：Q キーで答える", "ルーターが見るIPアドレスと、TCPのポート番号。それぞれの層は？", 0, "IPはネットワーク層（第3層）、TCP/UDPはトランスポート層（第4層）。", "IP＝第3層、ポート番号＝第4層", "IP＝第4層、ポート番号＝第3層", "どちらも第7層"),
                    Q("問3：Q キーで答える", "Webページを送るとき、外側から順に並べると？", 2, "HTTPのデータをTCPで包み、それをIPで包み、最後にイーサネットで包む。この包む作業をカプセル化という。", "HTTP → TCP → IP → イーサネット", "IP → イーサネット → HTTP → TCP", "イーサネット → IP → TCP → HTTP"),
                },
                Outro = L("よろしい。実際のインターネットは、これを4層にまとめた TCP/IP モデルで動いている。考え方は同じだ。"),
                Pedia = L("osi", "tcpip", "capsule"),
            },

            // ───────── 防衛地区 ─────────
            new Mission
            {
                Id = "m12", Title = "門番のルール", Area = "defense", Giver = "ガード隊長", Kind = "防衛ミッション", Level = Mid, Main = true, Requires = L("m11"),
                Intro = L("ここから先は都市の最前線だ。私が隊長である。", "昨夜、誰かが門（ファイアウォール）のルールをいじり、公開サーバー PORTAL に誰も入れなくなった。", "ルールは上から順に調べ、最初に一致したものだけが効く。だが、何でも通せばよいというものではないぞ。"),
                Fault = n => n.Device("fw").rules.Insert(0, new RuleSpec { allow = false, dst = "192.168.7.80" }),
                Steps = new[]
                {
                    O("sec", "監視端末 SEC から http://192.168.7.80/ を開いてみる", "門のところでパケットが赤く消える。", c => c.Did("HTTP", "sec", Portal, false) != null),
                    O("fw", "FW の「通信ログ」を開き、どのルールで遮断されたか見る", "FW を調べて「通信ログ」タブへ。", c => c.Seen.Contains("fw:fwlog")),
                    O("fw", "ルールを直す：都市の中からも外からも PORTAL の 80番が開け、外からの 22番は通さない", "一番上の「拒否」ルールを消すか、許可より下へ動かす。「すべて許可」を足すと、22番も開いてしまう。", c => c.Http("sec", Portal) && c.Http("guest", PublicPortal) && !FwAllows(c, "198.51.100.20", "192.168.7.80", 22)),
                    O("sec", "SEC から http://192.168.7.80/ を開く", "今度は通るはず。", c => c.Did("HTTP", "sec", Portal) != null),
                },
                Outro = L("うむ、見事だ。必要なものだけを許し、残りはすべて拒む。これが守りの基本である。"),
                Pedia = L("firewall", "rule"),
            },
            new Mission
            {
                Id = "m13", Title = "不正通信を見抜け", Area = "defense", Giver = "ガード隊長", Kind = "防衛ミッション", Level = Hard, Main = true, Requires = L("m12"), Unlock = "external", Chips = 100,
                Intro = L("警報だ！ 外部から怪しい通信が来ている！", "だが、ふつうの旅行者も同じ門を通っている。ログを読んで、悪者だけを止めるのだ。"),
                OnStart = n => { CommSystem.Http(n, n.Node("guest"), PublicPortal); CommSystem.PortScan(n, n.Node("attacker"), "203.0.113.17", new[] { 21, 22, 23, 25, 80, 445, 3306, 3389 }); },
                Steps = new[]
                {
                    O("fw", "FW の「通信ログ」を開き、外部からの通信を調べる", "送信元アドレスと、宛先ポートの並び方に注目。", c => c.Seen.Contains("fw:fwlog")),
                    Q("Q キーで攻撃者を特定する", "ログの中で、攻撃の下調べ（ポートスキャン）をしている送信元は？", 1,
                        "198.51.100.66 は、短い間に 21・22・23・25…と多くのポートを順に試している。開いている入口を探す典型的な動き。198.51.100.20 は 80番だけを使うふつうの閲覧者。",
                        "198.51.100.20", "198.51.100.66", "192.168.8.10"),
                    O("fw", "攻撃者だけを遮断し、旅行者と都市の中からの閲覧は通す", "「拒否 198.51.100.66 → any」を、80番の許可ルールより上に置く。", c => !c.Http("attacker", PublicPortal) && c.Http("guest", PublicPortal) && c.Http("sec", Portal)),
                    O("fw", "FW の「通信ログ」をもう一度開いて見届ける", "設定した守りを確認しよう。", c => c.Seen.Contains("fw:fwlog")),
                },
                Outro = L("よくやった！ 実際の現場では、こうした検知を IDS や IPS という装置が自動で手伝ってくれる。", "攻撃者は送信元を変えてくることもある。だから開ける入口を最小限にし、更新を欠かさず、何重にも守るのだ。", "外部地区への門を開ける。気をつけて行け。"),
                Pedia = L("scan", "ids", "firewall"),
            },
            new Mission
            {
                Id = "s9", Title = "開けっぱなしの裏口", Area = "defense", Giver = "ガード隊長", Kind = "防衛ミッション", Level = Hard, Requires = L("m12"), Chips = 50,
                Intro = L("工事業者が「作業が楽だから」と、外から公開サーバーへ何でも通すルールを残していった。けしからん！", "外から PORTAL へは、80番と443番だけを通すようにせよ。"),
                Fault = n => n.Device("fw").rules.Insert(0, new RuleSpec { allow = true, dst = "192.168.7.0/24" }),
                Steps = new[]
                {
                    O("fw", "FW の「フィルタルール」を開く", "上から順に、本当に必要なルールか考えよう。", c => c.Seen.Contains("fw:rules")),
                    O("fw", "外部から PORTAL へは 80番と443番だけを許す（都市の中からは今までどおり）", "広すぎる許可ルールを消すだけでよい。残りのルールが必要な分を許している。", c =>
                        FwAllows(c, "198.51.100.20", "192.168.7.80", 80) && FwAllows(c, "198.51.100.20", "192.168.7.80", 443) && !FwAllows(c, "198.51.100.20", "192.168.7.80", 22) && !FwAllows(c, "198.51.100.20", "192.168.7.80", 3389) && FwAllows(c, "192.168.8.10", "192.168.7.80", 22)),
                    Q("Q キーで確認問題に答える", "どのルールにも一致しなかった通信を、最後に拒否するのはなぜ？", 0,
                        "許すものだけを書き出し、残りは拒む（デフォルト拒否）。書き忘れても、危険な側ではなく安全な側に倒れる。",
                        "書き忘れがあっても安全な側に倒れるから", "通信が速くなるから", "ログが見やすくなるから"),
                },
                Outro = L("これでよい。「最小権限の原則」、しかと胸に刻め。"),
                Pedia = L("least", "rule"),
            },

            // ───────── 外部ネットワーク地区 ─────────
            new Mission
            {
                Id = "m14", Title = "外の世界の住所", Area = "external", Giver = "船長マオ", Kind = "調査ミッション", Level = Hard, Main = true, Requires = L("m13"),
                Intro = L("よう、ここはインターネットの港だ。あたしは船長のマオ。", "都市から外のサイトが開けないって？ 192.168 で始まる住所は都市の中だけの「内線番号」なんだ。", "外へ出るときは、ゲートウェイ GW が外用の住所に書き換えなきゃならない。それが NAT さ。"),
                Fault = n => n.Device("gw").nat = false,
                Steps = new[]
                {
                    O("sec", "監視端末 SEC（防衛地区）から http://198.51.100.80/ を開いてみる", "行きは届くのに、帰りの SYN+ACK がインターネット側で迷子になる。", c => c.Did("HTTP", null, "http://198.51.100.80/", false) != null),
                    O("gw", "GW の NAT を有効にする（外側は if1）", "GW の「NAT」タブで切り替える。", c => c.Http("sec", "http://198.51.100.80/")),
                    O("sec", "もう一度 http://198.51.100.80/ を開く", "都市の中のどの端末からでもよい。", c => c.Did("HTTP", null, "http://198.51.100.80/") != null),
                    O("gw", "GW の「NAT」タブで変換の記録を見る", "内側の住所:ポート と 外側の住所:ポート の組が並んでいる。", c => c.Seen.Contains("gw:nat")),
                    Q("Q キーで確認問題に答える", "NAT が無いとき、サーバーからの返事はなぜ戻れなかった？", 2,
                        "プライベートアドレス（192.168.0.0/16 など）は世界中の LAN で使い回されているので、インターネットのルーターは経路を持たない。",
                        "ケーブルが切れていたから", "サーバーが断ったから", "192.168.x.x への経路が、インターネットには無いから"),
                },
                Outro = L("1つの外用アドレスを、ポート番号で見分けて大勢で使う。家のルーターも同じことをしてるんだぜ。"),
                Pedia = L("nat", "global", "wan"),
            },
            new Mission
            {
                Id = "m15", Title = "世界への航路", Area = "external", Giver = "船長マオ", Kind = "構築ミッション", Level = Mid, Main = true, Requires = L("m14"), Unlock = "manage", Chips = 90,
                Intro = L("今度は GW が、外への航路を忘れちまった。", "世界中のネットワークを1つずつ登録するなんて無理だろ？ だから「それ以外は全部こっち」っていう道を1本だけ書くんだ。", "接続局 ISP は GW から見て 203.0.113.1 にいる。"),
                Fault = n => n.Device("gw").routes.RemoveAll(r => r.dest == "0.0.0.0/0"),
                Steps = new[]
                {
                    O("sec", "都市の中の端末から 198.51.100.80 へ経路調査を実行する", "どの機器が「経路なし」と言ってくるかを見る。", c => c.Did("traceroute", null, "198.51.100.80", null) != null),
                    O("gw", "GW にデフォルトルートを追加する", "宛先 0.0.0.0/0、次のルーター 203.0.113.1。", c => c.Ping("sec", "198.51.100.80")),
                    O("sec", "都市の中の端末から http://www.world.example/ を開く", "DNSに聞き、門を通り、NATで書き換わり、世界へ出ていく。長い旅を見届けよう。", c => c.Did("HTTP", null, "http://www.world.example/") != null),
                },
                Outro = L("いい旅だったな！ インターネットってのは、こういうネットワークが世界中でつながり合った姿なのさ。", "管理センターが君に会いたいそうだ。東の橋を渡りな。"),
                Pedia = L("internet", "defroute", "wan"),
            },
            new Mission
            {
                Id = "s10", Title = "外からの訪問者", Area = "external", Giver = "船長マオ", Kind = "構築ミッション", Level = Hard, Requires = L("m14"), Chips = 50,
                Intro = L("旅行者が、都市の公開サーバー（203.0.113.17）に入れないって困ってる。", "中から外へは NAT が勝手に覚えてくれるが、外から中へは先に決めておかなきゃ届かないんだ。"),
                Fault = n => n.Device("gw").staticNat.Clear(),
                Steps = new[]
                {
                    O("guest", "旅行者の端末から http://203.0.113.17/ を開いてみる", "GW で行き先がわからなくなる。", c => c.Did("HTTP", "guest", PublicPortal, false) != null),
                    O("gw", "GW に静的NAT（203.0.113.17 ↔ 192.168.7.80）を登録する", "GW の「NAT」タブの下の方。", c => c.Http("guest", PublicPortal)),
                    O("guest", "旅行者の端末から http://203.0.113.17/ を開く", "", c => c.Did("HTTP", "guest", PublicPortal) != null),
                },
                Outro = L("ようこそ未来都市へ、ってな！ 公開する1台だけに固定の外用アドレスを割り当てる。これが静的NATだ。"),
                Pedia = L("staticnat", "nat"),
            },

            // ───────── 管理地区 ─────────
            new Mission
            {
                Id = "m16", Title = "見えない壁", Area = "manage", Giver = "管理AI アトラス", Kind = "調査ミッション", Level = Hard, Main = true, Requires = L("m15"),
                Intro = L("ようこそ、管理センターへ。私は管理AI、アトラス。", "この地区では、同じスイッチを使いながら、管理部（VLAN 10）と開発部（VLAN 20）を分けています。", "しかし設定ミスにより、部署内の通信まで切れています。修復してください。"),
                Fault = n => { n.Device("sw-m2").ports[1].vlan = 10; n.Device("sw-m2").ports[3].trunk = false; },
                Steps = new[]
                {
                    O("dev1", "DEV-1 から DEV-2（192.168.21.11）へ ping を送る", "SW-M2 での扱いに注目。", c => c.Did("ping", "dev1", "192.168.21.11", false) != null),
                    O("sw-m2", "SW-M2 を直し、DEV-1 ↔ DEV-2 と ADM-1 ↔ ADM-2 の両方が届くようにする", "ポート4は SW-M1 とつながる幹線なので「トランク」。ポート2は開発部なので VLAN 20。", c => c.Ping("dev1", "192.168.21.11") && c.Ping("adm1", "192.168.20.11")),
                    O("dev1", "DEV-1 から DEV-2（192.168.21.11）へ ping を成功させる", "トランクの中では、フレームに VLAN 20 の荷札（タグ）が付く。", c => c.Did("ping", "dev1", "192.168.21.11") != null),
                    O("dev1", "DEV-1 から ADM-1（192.168.20.10）へ ping を送り、通り道を見る", "同じスイッチにつながっているのに、わざわざルーター RM を通る。", c => c.Did("ping", "dev1", "192.168.20.10") != null),
                    Q("Q キーで確認問題に答える", "異なる VLAN の間で通信するには何が必要？", 1,
                        "VLAN はスイッチを仮想的に別々のスイッチに分ける。別のネットワークになるので、間をつなぐルーター（またはL3スイッチ）が要る。",
                        "もっと長いケーブル", "ルーター（またはL3スイッチ）", "同じMACアドレス"),
                },
                Outro = L("修復を確認。1台の機器の中に、見えない壁を築く技術。それが VLAN です。"),
                Pedia = L("vlan", "trunk"),
            },
            new Mission
            {
                Id = "m17", Title = "都市大停電", Area = "manage", Giver = "管理AI アトラス", Kind = "調査ミッション", Level = Hard, Main = true, Requires = L("m16"), Chips = 200,
                Intro = L("緊急事態。都市の各所で同時に通信障害が発生しました。", "原因は複数あり、離れた地区にまたがっています。最初の症状から順に追ってください。", "あなたが学んだすべてを使うときです、探索ロボット。"),
                Fault = n =>
                {
                    n.Device("r1").routes.RemoveAll(r => r.dest == "0.0.0.0/0");
                    n.Device("dns").zone.Find(z => z.name == "www.city.net").ip = "192.168.4.8";
                    n.Device("fw").rules.Insert(0, new RuleSpec { allow = false, src = "192.168.20.0/24", proto = "tcp" });
                    n.Device("gw").nat = false;
                },
                Steps = new[]
                {
                    O("adm1", "障害1：ADM-1 から Webサーバー 192.168.4.80 へ届くようにする", "ADM-1 から経路調査を。「経路なし」と答えた機器が犯人。R2 は R1 から見て 10.0.1.2。", c => c.Ping("adm1", "192.168.4.80")),
                    O("adm1", "障害2：ADM-1 で http://www.city.net/ が開けるようにする", "IPアドレスなら開ける？ DNSの答えは正しい？", c => c.Http("adm1", Home)),
                    O("adm1", "障害3：ADM-1 で http://192.168.7.80/（公開サーバー）が開けるようにする", "ping は通るのに Web は開けない。門のルールを確かめよう。", c => c.Http("adm1", Portal)),
                    O("adm1", "障害4：ADM-1 で http://www.world.example/ が開けるようにする", "外へ出るときに必要な書き換えは？", c => c.Http("adm1", "http://www.world.example/")),
                    O("adm1", "最終確認：ADM-1 から http://www.world.example/ を開く", "都市の端から世界の果てまで、すべての機器が力を合わせる。", c => c.Did("HTTP", "adm1", "http://www.world.example/") != null),
                },
                Outro = L("全システム、復旧を確認。……ありがとう。", "ケーブル、スイッチ、ルーター、DNS、ファイアウォール、NAT。あなたはその1つ1つを、暗記ではなく体験で理解しました。", "あなたを、この都市の「ネットワーク管理者」に任命します。", "実験モードと構築モードで、次はあなた自身の都市を作ってください。冒険は続きます。"),
                Pedia = L("trouble", "internet"),
            },
            new Mission
            {
                Id = "s11", Title = "番地の計算術", Area = "manage", Giver = "管理AI アトラス", Kind = "学習ミッション", Level = Hard, Requires = L("m15"), Chips = 50,
                Intro = L("新しい部署のために、192.168.20.0/24 を4つに分割する計画です。", "計算を手伝ってください。基本情報技術者試験でも問われる内容です。"),
                Steps = new[]
                {
                    Q("問1：Q キーで答える", "/24 を4等分すると、プレフィックス長はいくつになる？", 1, "4 = 2の2乗なので、ネットワーク部を2ビット伸ばす。24 + 2 = 26。サブネットマスクは 255.255.255.192。", "/25", "/26", "/28"),
                    Q("問2：Q キーで答える", "/26 のネットワークで、機器に割り当てられるアドレスは何個？", 1, "ホスト部は 32 − 26 = 6ビットで64個。そこからネットワークアドレスとブロードキャストアドレスの2個を引いて62個。", "64個", "62個", "30個"),
                    Q("問3：Q キーで答える", "192.168.20.130/26 が属するネットワークのアドレスは？", 2, "/26 は64個ごとに区切る。0、64、128、192 のうち、130 は 128〜191 の区画に入る。", "192.168.20.0", "192.168.20.64", "192.168.20.128"),
                },
                Outro = L("計算結果、すべて正常。サブネットの設計は、都市計画そのものです。"),
                Pedia = L("subnet"),
            },
        };
    }
}
