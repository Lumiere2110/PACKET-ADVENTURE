using System;
using System.Collections.Generic;
using System.Linq;
using PacketAdventure.Content;
using PacketAdventure.Net;
using UnityEngine;
using UnityEngine.UIElements;
using static PacketAdventure.Game.UiKit;

namespace PacketAdventure.Game
{
    /// <summary>Tab で開くネットワーク情報の画面と、実験・構築モードの操作盤。</summary>
    public sealed partial class Ui
    {
        private string menuTab = "ミッション", entry = "", category = "機器", pickedComm = "";
        private VisualElement menu, menuBody;

        public void OpenMenu(string tab)
        {
            menuTab = tab; menu = OpenModal(); Sfx.Play("open"); DrawMenu();
        }
        public void ShowEntry(string id) { entry = id; category = Pedia.Find(id).Category; DrawMenu(); }

        private void DrawMenu()
        {
            menu.Clear();
            var inCity = game.Mode == Mode.City;
            var h = Box(menu, "row between"); Text(h, "ネットワーク情報", "h1"); Btn(h, "閉じる (Esc)", CloseModal);
            var tabs = Box(menu, "tabs");
            foreach (var t in inCity ? new[] { "ミッション", "通信記録", "図鑑", "地図", "ロボット", "設定" } : game.Mode == Mode.Bench ? new[] { "通信記録", "図鑑", "設定" } : new[] { "図鑑", "設定" })
            { var b = Btn(tabs, t, () => { menuTab = t; DrawMenu(); }); b.RemoveFromClassList("btn"); b.Cls("tab" + (t == menuTab ? " on" : "")); }
            menuBody = Box(menu, "grow"); menuBody.style.flexDirection = FlexDirection.Row; menuBody.style.overflow = Overflow.Hidden;
            switch (menuTab) { case "ミッション": MissionTab(); break; case "通信記録": CommTab(); break; case "図鑑": PediaTab(); break; case "地図": MapTab(); break; case "ロボット": RobotTab(); break; default: SettingTab(); break; }
        }
        private (ScrollView, ScrollView) Split(float left)
        {
            var a = Scroll(menuBody); a.style.width = new Length(left, LengthUnit.Percent); a.style.flexGrow = 0; a.style.marginRight = 16; return (a, Scroll(menuBody));
        }

        private void MissionTab()
        {
            var (l, r) = Split(48); var ms = game.Missions; var p = game.Progress;
            foreach (var a in City.Areas)
            {
                if (!p.areas.Contains(a.Id)) continue;
                Text(l, a.Name, "h2").style.color = Color.Lerp(Art.Hex(a.Color), Color.white, 0.3f);
                foreach (var m in Content.Missions.All.Where(m => m.Area == a.Id))
                {
                    var done = p.Done(m.Id); var act = p.active == m.Id; var open = ms.Available(m);
                    var b = Box(l, "box row between" + (act ? " on" : "")); Text(b, (m.Main ? "【メイン】" : "【サブ】") + (done || open || act ? m.Title : "？？？"), done ? "dim" : ""); Text(b, done ? "達成" : act ? "受注中" : open ? m.Giver + " と話す" : "未開放", "small " + (done ? "good" : act ? "gold" : "dim"));
                }
            }
            var x = ms.Active;
            if (x == null)
            {
                Text(r, "受注中のミッションは無い", "big"); Text(r, "「依頼があります」と出ている住民に話しかけよう。受注できるミッションは1つずつ。", "gap");
                Text(r, "達成 " + p.completed.Count + " / " + Content.Missions.All.Length, "h2"); var bar = Box(r, "bar"); Box(bar).style.width = new Length(100f * p.completed.Count / Content.Missions.All.Length, LengthUnit.Percent);
                return;
            }
            Text(r, x.Kind + "・" + x.Level + "　依頼主 " + x.Giver, "dim small"); Text(r, x.Title, "h1");
            Text(r, "目的", "h2"); Text(r, x.Goal);
            Text(r, "依頼の内容", "h2"); foreach (var line in x.Intro) Text(r, line, "small gap");
            Text(r, "やること", "h2");
            for (var i = 0; i < x.Steps.Length; i++)
            {
                if (i > p.step) { Text(r, (i + 1) + ". ―", "dim"); continue; }
                var b = Box(r, "box" + (i == p.step ? " on" : "")); Text(b, (i + 1) + ". " + x.Steps[i].Text + (i < p.step ? "（達成）" : ""), i < p.step ? "dim" : "");
                if (i == p.step && x.Steps[i].Why != "") Text(b, "目的：" + x.Steps[i].Why, "small gap");
                if (i == p.step && x.Steps[i].Hint != "") Text(b, "手順：" + x.Steps[i].Hint, "small gold gap");
            }
            var f = Box(r, "row gap");
            if (ms.Current?.Quiz != null) Btn(f, "答える (Q)", () => OpenQuiz(ms.Current.Quiz(ms.Context)), "primary");
            Btn(f, "最初からやり直す", () => Confirm("ミッションを最初からやり直す？ 都市の設定も、開始時の状態に戻る。", () => game.Accept(x)));
            Btn(f, "あきらめる", () => Confirm("受注中のミッションをあきらめる？ 都市の設定も元に戻る。", () => { game.Abandon(); OpenMenu("ミッション"); }), "danger");
        }

        private void CommTab()
        {
            var (l, r) = Split(38); var list = Enumerable.Reverse(game.Net.Comms).Take(game.MemoryLimit).ToList();
            Text(l, "新しい順に " + game.MemoryLimit + "件まで（記憶容量の強化で増える）", "tiny dim");
            if (list.Count == 0) { Text(r, "まだ通信の記録が無い。PCなどの端末を調べ、「通信」タブから実行してみよう。"); return; }
            var sel = list.FirstOrDefault(c => c.Id.ToString() == pickedComm) ?? list[0];
            foreach (var c in list)
            {
                var b = Btn(l, CommName(c.Kind) + (c.Ok ? "　成功" : c.Status == CommStatus.Running ? "　通信中" : "　失敗") + "\n" + c.FromName + " → " + c.Target, () => { pickedComm = c.Id.ToString(); DrawMenu(); }, "left" + (c == sel ? " on" : "")); b.style.fontSize = 14;
            }
            Text(r, CommName(sel.Kind) + "：" + sel.FromName + " → " + Destination.Name(game.Net.Spec, sel.Target, game.Mode == Mode.City), "big"); Text(r, sel.Result, sel.Ok ? "good" : "bad");
            if (sel.Body != "") Text(r, "受け取ったページ：「" + sel.Body + "」", "gap");
            Text(r, "経過 " + sel.Elapsed.ToString("0") + " ms　送信 " + sel.Sent + "　到着 " + sel.Received + "　損失 " + sel.Lost + "　再送 " + sel.Retransmits, "small dim gap");
            foreach (var h in sel.Hops) Text(r, h, "small");
            Text(r, "通った機器", "h2"); Text(r, string.Join(" → ", sel.Visited.Select(id => game.Net.Node(id)?.Name ?? id)), "small");
            Text(r, "各機器で行われた処理（" + sel.Records.Count + "件）", "h2");
            foreach (var rec in sel.Records.Take(80)) RecordCard(r, rec);
            if (sel.Records.Count > 80) Text(r, "このあと " + (sel.Records.Count - 80) + " 件は省略", "dim small");
        }

        private void PediaTab()
        {
            var (l, r) = Split(40); var p = game.Progress;
            Text(l, "登録 " + p.pedia.Count + " / " + Pedia.All.Length, "small dim");
            var cats = Box(l, "wrap"); foreach (var c in Pedia.Categories) Btn(cats, c, () => { category = c; entry = ""; DrawMenu(); }, "mini" + (c == category ? " on" : ""));
            var items = Pedia.All.Where(e => e.Category == category).ToList();
            var sel = Pedia.Find(entry); if (sel == null || !p.pedia.Contains(sel.Id)) sel = items.FirstOrDefault(e => p.pedia.Contains(e.Id));
            foreach (var e in items) { var has = p.pedia.Contains(e.Id); var b = Btn(l, has ? e.Name : "？？？", () => { entry = e.Id; DrawMenu(); }, "left" + (e == sel ? " on" : "")); b.SetEnabled(has); }
            if (sel == null) { Text(r, "この分類には、まだ登録が無い。機器を調べたり、ミッションを達成したりすると増えていく。"); return; }
            Text(r, sel.Category, "dim small"); Text(r, sel.Name, "h1");
            void Part(string h, string t) { Text(r, h, "h2 accent"); Text(r, t); }
            Part("役割", sel.Role); Part("実際の仕組み", sel.Real); Part("ゲーム内での働き", sel.InGame); Part("関連する技術", sel.Related);
            var ms = Content.Missions.All.Where(m => m.Pedia.Contains(sel.Id)).ToList();
            if (ms.Count > 0) Part("関連ミッション", string.Join("、", ms.Select(m => p.Done(m.Id) || p.areas.Contains(m.Area) ? "「" + m.Title + "」（" + City.Area(m.Area).Name + "）" : "？？？（" + City.Area(m.Area).Name + "）")));
        }

        private string mapArea = "";
        private void MapTab()
        {
            var p = game.Progress; if (mapArea == "" || !p.areas.Contains(mapArea)) mapArea = game.Area == "" ? "plaza" : game.Area;
            var l = Box(menuBody); l.style.width = 540; l.style.marginRight = 18;
            for (var z = 1; z >= -1; z--)
            {
                var row = Box(l, "row");
                for (var x = -1; x <= 1; x++)
                {
                    var a = City.Areas.FirstOrDefault(q => q.X == x && q.Z == z); var c = Box(row); c.style.width = 174; c.style.height = 150; c.style.marginRight = 6; c.style.marginBottom = 8;
                    if (a == null) continue;
                    var open = p.areas.Contains(a.Id);
                    var b = Btn(c, open ? a.Name + "\n" + a.Theme + "\n達成 " + Content.Missions.All.Count(m => m.Area == a.Id && p.Done(m.Id)) + "/" + Content.Missions.All.Count(m => m.Area == a.Id) + "　データ " + Fragments.All.Count(f => f.Area == a.Id && p.fragments.Contains(f.Id)) + "/3" + (game.Area == a.Id ? "\n（現在地）" : "") : "閉鎖中", () => { mapArea = a.Id; DrawMenu(); });
                    b.style.height = 146; b.style.whiteSpace = WhiteSpace.Normal; b.style.fontSize = 13; b.style.paddingLeft = b.style.paddingRight = 8; b.SetEnabled(open);
                    if (open) { var col = Art.Hex(a.Color); b.style.backgroundColor = Color.Lerp(Art.Hex(0x141A38), col, mapArea == a.Id ? 0.55f : 0.25f); }
                }
            }
            var r = Scroll(menuBody); var area = City.Area(mapArea);
            Text(r, area.Name, "h1"); Text(r, area.About); Text(r, "学べること：" + area.Theme, "small dim gap");
            if (p.access >= 3) Btn(Box(r, "row gap"), "この地区へ瞬間移動", () => { CloseModal(); game.Warp(mapArea); }, "primary");
            Text(r, "見つけた機器", "h2");
            var can = p.access >= 2 || (p.access == 1 && mapArea == game.Area);
            foreach (var d in game.CityNet.Spec.devices.Where(d => d.area == mapArea))
            {
                var seen = p.seen.Contains(d.id); var b = Box(r, "box row between"); Text(b, seen ? d.name + (d.Ip != "" && d.IsHost ? "　" + d.Ip : "") : "？？？", seen ? "" : "dim");
                if (seen && can) Btn(b, "遠隔操作", () => game.OpenDevice(d.id), "mini");
            }
            if (!can) Text(r, "アクセス性能を強化すると、ここから遠隔で操作できる。", "small dim");
            var frags = Fragments.All.Where(f => f.Area == mapArea && p.fragments.Contains(f.Id)).ToList();
            if (frags.Count > 0) { Text(r, "見つけた隠しデータ", "h2"); foreach (var f in frags) { var b = Box(r, "box"); Text(b, f.Title, "gold"); Text(b, f.Text, "small"); } }
        }

        private void RobotTab()
        {
            var (l, r) = Split(54); var p = game.Progress;
            Text(l, "チップ " + p.chips, "big gold");
            foreach (var u in Upgrade.All)
            {
                var lv = Upgrade.Level(p, u.Id); var b = Box(l, "box"); var h = Box(b, "row between"); Text(h, u.Name + "　レベル " + lv + " / 3", "big");
                if (lv < 3) Btn(h, "強化する（" + Upgrade.Cost[lv] + "）", () => { if (Upgrade.Buy(p, u.Id)) { Sfx.Play("get"); game.Player.MoveLevel = p.move; game.Save(); DrawMenu(); } }, "primary mini").SetEnabled(p.chips >= Upgrade.Cost[lv]);
                for (var i = 0; i < 3; i++) Text(b, (i < lv ? "● " : "○ ") + u.Effects[i], "small " + (i < lv ? "good" : "dim"));
            }
            Text(r, "外見パーツ", "big");
            foreach (var kind in new[] { "color", "top" })
            {
                Text(r, kind == "color" ? "色" : "頭の飾り", "h2");
                foreach (var x in RobotPart.All.Where(q => q.Id.StartsWith(kind)))
                {
                    var has = p.parts.Contains(x.Id); var on = p.color == x.Id || p.top == x.Id; var b = Box(r, "box row between" + (on ? " on" : ""));
                    var n = Box(b, "row"); if (kind == "color") { var s = Box(n); s.style.width = s.style.height = 20; s.style.backgroundColor = Art.Hex(x.Color); s.style.borderTopLeftRadius = s.style.borderTopRightRadius = s.style.borderBottomLeftRadius = s.style.borderBottomRightRadius = 10; s.style.marginRight = 10; }
                    Text(n, x.Name, has ? "" : "dim");
                    if (on) Text(b, "装備中", "small good"); else if (has) Btn(b, "つける", () => { if (kind == "color") p.color = x.Id; else p.top = x.Id; game.Dress(); game.Save(); DrawMenu(); }, "mini"); else Text(b, x.How, "small dim");
                }
            }
        }

        private void SettingTab()
        {
            var s = Scroll(menuBody); var p = game.Progress;
            void Level(string name, float[] values, Func<float> get, Action<float> set, Func<float, string> show)
            { var r = Box(s, "field"); Text(r, name); foreach (var v in values) Btn(r, show(v), () => { set(v); game.Save(); DrawMenu(); }, "mini" + (Mathf.Abs(get() - v) < 0.01f ? " on" : "")); }
            Text(s, "音と操作", "h2");
            Level("音量", new[] { 0, 0.3f, 0.5f, 0.7f, 1f }, () => p.volume, v => { p.volume = v; Sfx.SetVolume(v); }, v => v == 0 ? "消す" : (v * 100).ToString("0"));
            Level("カメラの速さ", new[] { 0.4f, 0.7f, 1f, 1.5f, 2.2f }, () => p.sensitivity, v => { p.sensitivity = v; game.Cam.Sensitivity = v; }, v => "×" + v);
            if (Application.platform != RuntimePlatform.WebGLPlayer) { var r = Box(s, "field"); Text(r, "画面"); Btn(r, Screen.fullScreen ? "ウィンドウにする" : "全画面にする", () => { if (Screen.fullScreen) Screen.SetResolution(1600, 900, FullScreenMode.Windowed); else Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow); CloseModal(); }, "mini"); }
            if (game.Mode == Mode.Title) return;
            if (game.Mode == Mode.City)
            {
                Text(s, "都市のネットワーク", "h2"); Text(s, "設定を変えて通信できなくなったときは、ここで元に戻せる。受注中のミッションで起きている障害は、そのまま残る。", "small dim");
                Btn(Box(s, "row"), "都市のネットワークを元に戻す", () => Confirm("機器の設定とケーブルを、すべて元の状態に戻す？", () => { game.CityObs.Resume(); game.CityObs.ClearPulses(); HideObserve(); game.Missions.RestoreCity(); game.Missions.Active?.OnStart(game.CityNet); game.CityObs.Refresh(); game.Save(); Toast("都市のネットワークを元に戻した", "good"); }));
                Btn(Box(s, "row"), "動けなくなったので地区の入口へ戻る", () => { CloseModal(); game.Respawn(); });
            }
            Text(s, "モード", "h2"); var m = Box(s, "wrap");
            if (game.Mode == Mode.Bench) Btn(m, "都市へ戻る", game.StartCity, "primary");
            Btn(m, "実験モード", () => { game.Save(); game.StartBench(false); }); Btn(m, "構築モード", () => { game.Save(); game.StartBench(true); }); Btn(m, "タイトルへ戻る", game.GoTitle);
            Text(s, "進行状況は自動で保存される。", "small dim gap");
        }

        // ───────── 実験・構築モード ─────────
        private VisualElement dock; private DevicePanel benchPanel; private Label toolHint;

        public void ShowBench() { shownComm = null; Show(bench, true); RefreshBench(); }

        public void RefreshBench()
        {
            var w = game.Bench; bench.Clear(); benchPanel = null; dock = null;
            var left = Box(bench, "card"); left.style.position = Position.Absolute; left.style.left = 14; left.style.top = 14; left.style.width = 236;
            Text(left, w.Building ? "構築モード" : "実験モード", "big");
            Text(left, "道具", "h2"); var t = Box(left, "wrap");
            foreach (var (id, name) in new[] { ("select", "選ぶ・動かす"), ("connect", "つなぐ"), ("delete", "消す") }) Btn(t, name, () => { w.SetTool(id); RefreshBench(); }, "mini" + (w.Tool == id ? " on" : ""));
            Text(left, "機器を置く", "h2"); var p = Box(left, "wrap");
            foreach (var q in Workbench.Palette) Btn(p, q.label, () => { w.SetTool(q.kind.ToString()); RefreshBench(); }, "mini" + (w.Tool == q.kind.ToString() ? " on" : ""));
            toolHint = Text(left, w.Tool == "select" ? "機器かケーブルを押すと右に設定が出る。ドラッグで移動。" : w.Tool == "connect" ? (w.ConnectFrom == "" ? "つなぐ1台目を押す。" : (w.Net.Spec.Device(w.ConnectFrom)?.name ?? "1台目") + " とつなぐ2台目を押す。") : w.Tool == "delete" ? "消したい機器かケーブルを押す。" : "床を押すと、その場所に置く。", "small gold gap");
            Text(left, "まとめて操作", "h2");
            Btn(left, "IPと経路を自動設定", () => { AutoConfig.Apply(w.Net.Spec); game.NetworkChanged(); RefreshBench(); Toast("つなぎ方に合わせて、IPアドレス・ゲートウェイ・経路を設定した", "good"); }, "mini");
            Btn(left, "全端末の疎通テスト", CheckAll, "mini");
            if (w.Building) Btn(left, "全部消す", () => Confirm("置いた機器をすべて消す？", () => { game.Progress.build = new NetworkSpec(); w.Open(game.Progress.build, true, null); HideObserve(); game.Save(); RefreshBench(); }), "mini danger");
            else Btn(left, "この実験を最初の状態に戻す", () => { w.Open(w.Preset.Make(), false, w.Preset); HideObserve(); RefreshBench(); }, "mini");
            var sep = Box(left, "gap"); Btn(sep, "メニュー (Esc)", () => OpenMenu("設定"), "mini"); Btn(sep, "都市へ戻る", game.StartCity, "mini");
            Text(left, "右ドラッグ 回転　ホイール 拡大\nWASD 視点移動　Delete 削除", "tiny dim gap");

            if (w.Selected != "" && w.Net.Node(w.Selected) != null) { dock = Box(bench, "dock"); benchPanel = new DevicePanel(game, dock, w.Selected, true); }
            else if (w.SelectedLink != "" && w.Net.Spec.Link(w.SelectedLink) != null) LinkDock(w);

            if (!w.Building)
            {
                var top = Box(bench, "card"); top.style.position = Position.Absolute; top.style.left = 264; top.style.top = 14; top.style.right = dock != null ? 528 : 18; top.style.maxWidth = 800;
                var l = Box(top, "wrap"); foreach (var x in Presets.All) Btn(l, x.Name, () => { w.Open(x.Make(), false, x); HideObserve(); RefreshBench(); }, "mini" + (w.Preset == x ? " on" : ""));
                Text(top, "試してみよう：" + w.Preset.Try, "small gap");
            }
            else if (w.Net.Spec.devices.Count == 0)
            {
                var g = Box(bench, "card"); g.style.position = Position.Absolute; g.style.left = 264; g.style.top = 14; g.style.right = 18; g.style.maxWidth = 700;
                Text(g, "自分だけのネットワークを作ろう", "big"); Text(g, "① 左から機器を選び、床に置く　② 「つなぐ」で2台を順に押す　③ PCを押して ping を送る\n同じスイッチにつないだPC同士は、すぐに通信できる。ルーターを使うときは「IPと経路を自動設定」が便利。", "small gap");
            }
        }

        private void LinkDock(Workbench w)
        {
            var l = w.Net.Spec.Link(w.SelectedLink);
            var link = w.Net.Links.FirstOrDefault(x => x.Spec == l);
            if (l == null || link == null) return;
            dock = Box(bench, "dock"); dock.style.bottom = StyleKeyword.Auto;
            Text(dock, l.wireless ? "無線の接続" : "ケーブル", "h1"); Text(dock, w.Net.Spec.Device(l.a).name + " ― " + w.Net.Spec.Device(l.b).name);
            Text(dock, link.Up ? "接続中" : link.DownReason, link.Up ? "good gap" : "bad gap");
            Text(dock, "運んだフレーム " + link.Carried + "　失われた数 " + link.Dropped, "small dim gap");
            DevicePanel.LinkEditor(dock, l, t => { game.NetworkChanged(false); Toast(t, "good"); RefreshBench(); }, t => Toast(t, "bad"));
            var r = Box(dock, "row gap"); Btn(r, l.cut ? "つなぎ直す" : "切断する", () => { l.cut = !l.cut; game.NetworkChanged(false); RefreshBench(); }, "primary"); Btn(r, "ケーブルを外す", () => { w.DeleteLink(l.id); RefreshBench(); }, "danger");
        }

        private void CheckAll()
        {
            var bad = AutoConfig.CheckAll(game.Net.Spec, out var total);
            var c = OpenModal("card"); c.style.width = 820; c.style.maxHeight = 640; c.style.paddingTop = 24; c.style.paddingBottom = 20; c.style.paddingLeft = 28; c.style.paddingRight = 28;
            Text(c, total == 0 ? "端末が2台以上必要" : bad.Count == 0 ? "全 " + total + " 通りの ping が成功！" : total + " 通りのうち " + bad.Count + " 通りが失敗", "h1 " + (total > 0 && bad.Count == 0 ? "good" : "bad"));
            var s = Scroll(c); foreach (var b in bad.Take(40)) Text(s, b, "small gap");
            var r = Box(c, "row gap"); r.style.justifyContent = Justify.FlexEnd; Btn(r, "閉じる", CloseModal, "primary");
        }
    }
}
