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
    /// <summary>画面表示の全体：HUD・目印・お知らせ・会話・観察パネル。機器とメニューの画面は別ファイル。</summary>
    public sealed partial class Ui : MonoBehaviour
    {
        private GameManager game;
        private UIDocument doc;
        private VisualElement root, tags, hud, bench, modal, toasts, title, observe, observeInfo, missionCard, prompt, banner, controls;
        private Label promptText, chips, bannerName, bannerAbout, keys;
        private readonly List<Label> tagPool = new List<Label>();
        private Label marker;
        private DevicePanel device;
        private StepRecord shown; private Comm shownComm; private float observeUntil; private string observeKey = "";
        private Action onModalClose;
        public bool ModalOpen => modal != null && modal.childCount > 0;

        public void Init(GameManager g)
        {
            game = g;
            doc = gameObject.AddComponent<UIDocument>();
            doc.panelSettings = Resources.Load<PanelSettings>("PA_Panel");
            root = doc.rootVisualElement;
            root.styleSheets.Add(Resources.Load<StyleSheet>("PA_Style"));
            root.Cls("root"); root.pickingMode = PickingMode.Ignore;
            root.style.unityFontDefinition = new StyleFontDefinition(FontDefinition.FromFont(Art.Font));
            VisualElement Layer() { var l = Box(root, "layer"); l.pickingMode = PickingMode.Ignore; return l; }
            tags = Layer(); hud = Layer(); bench = Layer(); observeLayer = Layer(); title = Layer(); modal = Layer(); var top = Layer();
            BuildHud();
            toasts = Box(top); toasts.pickingMode = PickingMode.Ignore; toasts.style.position = Position.Absolute; toasts.style.right = 18; toasts.style.top = 66; toasts.style.alignItems = Align.FlexEnd;
            Text(top, "PACKET-ADVENTURE", "badge").pickingMode = PickingMode.Ignore;
            marker = Text(tags, "", "marker"); marker.pickingMode = PickingMode.Ignore; marker.style.display = DisplayStyle.None;
        }
        private VisualElement observeLayer;

        private static void Show(VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

        private void BuildHud()
        {
            missionCard = Box(hud, "card"); missionCard.style.position = Position.Absolute; missionCard.style.left = 18; missionCard.style.top = 16; missionCard.style.width = 400;
            chips = Text(hud, "", "card small"); chips.style.position = Position.Absolute; chips.style.right = 18; chips.style.top = 16;
            prompt = Box(hud, "prompt"); prompt.style.position = Position.Absolute; prompt.style.bottom = 270; prompt.style.alignSelf = Align.Center;
            Text(prompt, "E", "key"); promptText = Text(prompt, "");
            banner = Box(hud); banner.style.position = Position.Absolute; banner.style.top = 110; banner.style.left = 0; banner.style.right = 0; banner.style.alignItems = Align.Center; banner.style.opacity = 0;
            bannerName = Text(banner, "", "gametitle"); bannerName.style.fontSize = 52; bannerAbout = Text(banner, "", "big");
            keys = Text(hud, "WASD 移動　Shift ダッシュ　Space ジャンプ　E 調べる　F スキャン　Tab ネットワーク情報　V パケット追跡　Esc メニュー", "tiny dim");
            keys.style.position = Position.Absolute; keys.style.right = 18; keys.style.bottom = 6;
            foreach (var e in hud.Children()) e.pickingMode = PickingMode.Ignore;

            observe = Box(observeLayer, "card"); observe.style.position = Position.Absolute; observe.style.left = 18; observe.style.right = 18; observe.style.bottom = 28; observe.style.height = 216;
            observeInfo = Box(observe, "row grow"); observeInfo.style.alignItems = Align.Stretch; observeInfo.style.overflow = Overflow.Hidden;
            controls = Box(observe, "row between"); controls.style.flexShrink = 0; controls.style.marginTop = 6;
        }

        // ───────── 毎フレーム ─────────
        private void Update()
        {
            if (game == null || game.Mode == Mode.Title) return;
            var city = game.Mode == Mode.City;
            // 操作画面を開いている間、お知らせは最新の1件だけを画面の上に出す（操作画面や会話のボタンに重ねない）
            for (var i = 0; i < toasts.childCount; i++) Show(toasts[i], !ModalOpen || i == toasts.childCount - 1);
            toasts.style.top = ModalOpen ? 12 : 66; toasts.style.bottom = StyleKeyword.Auto; toasts.style.right = !city && DockOpen && !ModalOpen ? 528 : 18;
            Show(hud, city && !ModalOpen); Show(tags, city ? !ModalOpen : true);
            if (city)
            {
                chips.text = "向き：" + Destination.Compass(game.Cam.Yaw) + "　チップ " + game.Progress.chips + "　隠しデータ " + game.Progress.fragments.Count + "/" + Fragments.All.Length;
                Show(prompt, game.Near != null && !ModalOpen);
                if (game.Near != null) promptText.text = game.Near.Label + (game.Near.Kind == Target.Npc ? " と話す" : " を調べる");
                if (bannerTime > 0 && !ModalOpen) { bannerTime -= Time.deltaTime; banner.style.opacity = Mathf.Clamp01(Mathf.Min(bannerTime, 3.4f - bannerTime) * 2); }
                DrawMission();
                prompt.style.bottom = observe.resolvedStyle.display == DisplayStyle.None ? 90 : 266;
            }
            DrawObserve();
            DrawTags();
        }

        private string missionKey = "";
        private void DrawMission()
        {
            var ms = game.Missions; var m = ms.Active; var o = ms.Current;
            var key = m == null ? "none" + game.Progress.completed.Count : m.Id + game.Progress.step;
            if (key == missionKey) return;
            missionKey = key;
            missionCard.Clear();
            if (m == null)
            {
                var next = Content.Missions.All.FirstOrDefault(x => x.Main && ms.Available(x));
                Text(missionCard, next != null ? "次の行き先" : "自由探索", "dim small");
                Text(missionCard, next != null ? City.Area(next.Area).Name + "の「" + next.Giver + "」と話す" : "すべてのメインミッションを達成！", "big");
                Text(missionCard, next != null ? "黄色い目印の住民に近づき、E キーで話す。" : "サブミッション、隠しデータ、実験・構築モードを楽しもう。", "small dim");
                return;
            }
            Text(missionCard, m.Kind + "・" + m.Level, "dim small"); Text(missionCard, m.Title, "big");
            var bar = Box(missionCard, "bar gap"); Box(bar).style.width = new Length(100f * game.Progress.step / m.Steps.Length, LengthUnit.Percent);
            if (o != null)
            {
                Text(missionCard, "目的", "tiny accent gap"); Text(missionCard, o.Why != "" ? o.Why : m.Goal, "small");
                Text(missionCard, "やること", "tiny accent gap"); Text(missionCard, o.Text);
                Text(missionCard, "手順", "tiny accent gap"); Text(missionCard, o.Hint, "small gold");
            }
        }

        // ───────── 目印と名札 ─────────
        private int tagCount;
        private readonly List<Rect> used = new List<Rect>();   // 画面の座標で、もう何かが出ている場所

        private static bool Shown(VisualElement e) { for (var x = e; x != null; x = x.parent) if (x.resolvedStyle.display == DisplayStyle.None) return false; return e.worldBound.width > 1; }
        /// <summary>空間の文字を出してはいけない場所（0〜1、左下が原点）。</summary>
        public void Reserve(List<Rect> list)
        {
            float w = root.resolvedStyle.width, h = root.resolvedStyle.height; if (!(w > 1)) return;
            if (game.Mode == Mode.Title) { list.Add(new Rect(0, 0, 0.47f, 1)); return; }
            void Add(VisualElement e) { if (!Shown(e)) return; var b = e.worldBound; list.Add(new Rect(b.x / w, 1 - b.yMax / h, b.width / w, b.height / h)); }
            Add(missionCard); Add(chips); Add(prompt); Add(observe); Add(marker); if (bannerTime > 0) { Add(bannerName); Add(bannerAbout); }
            foreach (var t in toasts.Children()) Add(t);
            for (var i = 0; i < tagCount; i++) Add(tagPool[i]);
        }

        /// <summary>置いたものが他の表示に重なるなら上へずらす。だめなら false。</summary>
        private bool Settle(VisualElement e, int tries)
        {
            float w = e.resolvedStyle.width, h = e.resolvedStyle.height; if (!(w > 1)) return true;
            var r = new Rect(e.style.left.value.value - w / 2, e.style.top.value.value - h, w, h);
            for (var i = 0; i <= tries; i++)
            {
                var hit = used.FindIndex(u => u.Overlaps(r)); if (hit < 0) { used.Add(r); e.style.top = r.yMax; return true; }
                r.y = used[hit].y - h - 3; if (r.y < 4) return false;
            }
            return false;
        }
        private bool Place(VisualElement e, Vector3 world, bool clamp)
        {
            var cam = game.Camera;
            var v = cam.WorldToViewportPoint(world);
            if (v.z < 0) { if (!clamp) return false; v.x = v.x > 0.5f ? 0 : 1; v.y = 0.35f; }
            if (!clamp && (v.x < -0.05f || v.x > 1.05f || v.y < 0 || v.y > 1)) return false;
            if (clamp) { v.x = Mathf.Clamp(v.x, 0.05f, 0.95f); v.y = Mathf.Clamp(v.y, 0.32f, 0.88f); }
            e.style.left = v.x * root.resolvedStyle.width; e.style.top = (1 - v.y) * root.resolvedStyle.height;
            e.style.translate = new Translate(new Length(-50, LengthUnit.Percent), new Length(-100, LengthUnit.Percent));
            return true;
        }
        private void Tag(Vector3 at, string text, Color c, bool keep = false)
        {
            if (tagCount >= tagPool.Count) { var n = Text(tags, "", "tag"); n.pickingMode = PickingMode.Ignore; tagPool.Add(n); }
            var l = tagPool[tagCount];
            if (!Place(l, at, keep)) return;
            Show(l, true); l.text = text; l.style.color = c;
            // 画面の外にあるものは、端に寄せて全体が見えるようにする
            if (keep && l.resolvedStyle.width > 1) l.style.left = Mathf.Clamp(l.style.left.value.value, l.resolvedStyle.width / 2 + 18, root.resolvedStyle.width - l.resolvedStyle.width / 2 - 18); if (Settle(l, 4)) tagCount++;
        }

        private void DrawTags()
        {
            tagCount = 0; used.Clear();
            if (game.Mode == Mode.City)
            {
                if (Shown(missionCard)) used.Add(missionCard.worldBound);
                if (Shown(chips)) used.Add(chips.worldBound);
                if (Shown(observe)) used.Add(observe.worldBound);
                if (Shown(prompt)) used.Add(prompt.worldBound);
                foreach (var t in toasts.Children()) if (Shown(t)) used.Add(t.worldBound);
            }
            DrawMarker();
            var obs = game.Obs; var p = game.Progress;
            if (game.Mode == Mode.City && !ModalOpen)
            {
                // 通信中は、宛先の機器に印を付ける
                if (obs.Active && shownComm != null && shownComm.Status == CommStatus.Running)
                {
                    var to = Destination.Find(game.Net.Spec, shownComm.Target, true);
                    if (to != null && game.City.Devices.TryGetValue(to.id, out var dst)) Tag(dst.transform.position + Vector3.up * (dst.Height + 0.4f), "宛先：" + to.name, Art.Hex(0xFFE27A), true);
                }
                foreach (var i in game.Scanned.Where(x => x != null).OrderBy(x => (x.transform.position - game.Player.transform.position).sqrMagnitude))
                {
                    if (i == null || !i.gameObject.activeSelf) continue;
                    var text = i.Label;
                    if (i.Kind == Target.Device)
                    {
                        var n = game.CityNet.Node(i.Id); if (n == null) continue;
                        if (p.scan >= 1 && !n.Spec.IsBridge) text += "\n" + string.Join("\n", n.Spec.ports.Where(x => x.ip != "").Take(4).Select(x => x.ip + "/" + x.prefix));
                        if (p.scan >= 2) { if (n.Spec.IsHost) text += "\n" + n.Spec.Mac(0); var down = n.Spec.ports.Select((x, k) => game.CityNet.LinkAt(n, k)).Count(l => l != null && !l.Up); if (down > 0) text += "\n切断 " + down + "か所"; }
                    }
                    Tag(i.transform.position + Vector3.up * (i.Height + 1.6f), text, i.Kind == Target.Device ? Art.Hex(0x9FEBFF) : Art.Hex(0xFFE27A));
                }
                // 依頼のある住民
                if (game.Missions.Active == null)
                {
                    var next = Content.Missions.All.FirstOrDefault(x => x.Main && game.Missions.Available(x))?.Giver;   // 次の行き先には大きな目印が付く
                    foreach (var n in Npcs.All)
                        if (n.Name != next && Content.Missions.All.Any(m => m.Giver == n.Name && game.Missions.Available(m))) Tag(game.City.People[n.Id].transform.position + Vector3.up * 2.9f, "依頼があります", Art.Hex(0xFFE27A));
                }
            }
            if (obs.Paused || obs.SpeedIndex == 0 || game.PacketCam || game.Mode == Mode.Bench)
                foreach (var t in obs.Net.InFlight)
                {
                    if (t.Start > obs.Net.Now) continue;
                    if (tagCount >= 24) break;
                    var at = obs.PositionOf(t); if (at.HasValue) Tag(at.Value + Vector3.up * 1.5f * obs.Scale, t.Frame.Summary, Art.Protocol(t.Frame.Protocol));
                }
            for (var i = tagCount; i < tagPool.Count; i++) Show(tagPool[i], false);
        }

        private void DrawMarker()
        {
            // 行き先の目印
            Vector3? goal = null; var label = "";
            if (game.Mode == Mode.City && !ModalOpen && !(game.PacketCam && game.Obs.Active))
            {
                if (game.Missions.Current != null)
                {
                    var id = game.Missions.Current.Marker;
                    if (id != null && game.City.Devices.TryGetValue(id, out var d)) { goal = d.transform.position + Vector3.up * (d.Height + 0.4f); label = d.Label; }
                }
                else if (game.Missions.Active == null)
                {
                    var m = Content.Missions.All.FirstOrDefault(x => x.Main && game.Missions.Available(x));
                    if (m != null) { var n = game.City.People[Npcs.All.First(x => x.Name == m.Giver).Id]; goal = n.transform.position + Vector3.up * 3.6f; label = m.Giver; }
                }
            }
            Show(marker, goal.HasValue);
            if (goal.HasValue) { marker.text = label + "　" + Vector3.Distance(goal.Value, game.Player.transform.position).ToString("0") + "m"; Place(marker, goal.Value, true);
                // 目印は消さない。左上のミッション表示などに重なるときは、その下か横へずらす
                float w = marker.resolvedStyle.width, h = marker.resolvedStyle.height, x = marker.style.left.value.value, y = marker.style.top.value.value;
                if (w > 1) foreach (var u in used) if (u.Overlaps(new Rect(x - w / 2, y - h, w, h))) { if (u.y > root.resolvedStyle.height / 2) y = u.y - 6; else y = u.yMax + h + 6; }
                marker.style.top = y; if (w > 1) used.Add(new Rect(x - w / 2, y - h, w, h));
            }
        }

        // ───────── 通信の観察パネル ─────────
        public void OnCommStarted(Comm c) { shownComm = c; shown = c.Records.LastOrDefault(); observeUntil = float.MaxValue; observeKey = ""; }
        public void OnRecord(StepRecord r) { shown = r; if (r.CommId != 0) shownComm = game.Net.Comm(r.CommId) ?? shownComm; observeUntil = float.MaxValue; }
        public void OnCommFinished(Comm c)
        {
            shownComm = c; observeKey = "";
            Toast(CommName(c.Kind) + (c.Ok ? " 成功：" : " 失敗：") + c.Result, c.Ok ? "good" : "bad");
            if (c.Kind == "ポートスキャン" && game.Mode == Mode.City) return;
            if (!game.Progress.pedia.Contains("ping") && c.Kind == "ping") game.Learn("ping");
        }
        public bool DockOpen => dock != null && dock.resolvedStyle.display != DisplayStyle.None;
        public void HideObserve() { observeUntil = 0; shownComm = null; shown = null; observeKey = ""; }
        public void ClearToasts() { toasts?.Clear(); }
        public void BlurInput() { root?.focusController?.focusedElement?.Blur(); }
        public void ResetState()
        {
            missionKey = ""; bannerTime = 0;
            if (banner != null) banner.style.opacity = 0;
            pickedComm = ""; entry = ""; category = "機器"; mapArea = "";
            HideObserve(); ClearToasts();
        }

        private void DrawObserve()
        {
            var obs = game.Obs;
            if (!obs.Active && observeUntil > Time.time + 100) observeUntil = Time.time + 25;
            var on = shownComm != null && Time.time < observeUntil && !(game.Mode == Mode.City && ModalOpen);
            Show(observe, on);
            if (!on) return;
            observe.style.right = game.Mode == Mode.Bench && DockOpen ? 526 : 18;
            var key = shownComm.Id + "/" + shownComm.Status + "/" + (shown?.Time ?? 0) + (shown?.NodeId ?? "") + shownComm.Records.Count + obs.Paused + obs.SpeedIndex + obs.Active + shownComm.Hops.Count + game.PacketCam + DockOpen;
            if (key == observeKey) return;
            observeKey = key;
            observeInfo.Clear();
            var a = Box(observeInfo); a.style.width = new Length(25, LengthUnit.Percent); a.style.paddingRight = 14;
            Text(a, shownComm.FromName + " → " + Destination.Name(game.Net.Spec, shownComm.Target, game.Mode == Mode.City), "small dim"); Text(a, CommName(shownComm.Kind), "big");
            Text(a, shownComm.Status == CommStatus.Running ? "通信中…" : shownComm.Result, shownComm.Status == CommStatus.Running ? "accent small" : shownComm.Ok ? "good small" : "bad small");
            if (shownComm.Kind == "TCP" || shownComm.Kind == "UDP") Text(a, "送信 " + shownComm.Sent + "　到着 " + shownComm.Received + "　損失 " + shownComm.Lost + "　再送 " + shownComm.Retransmits + "　経過 " + shownComm.Elapsed.ToString("0") + "ms", "tiny gap");
            if (shownComm.Hops.Count > 0) foreach (var h in shownComm.Hops.Skip(Math.Max(0, shownComm.Hops.Count - 5))) Text(a, h, "tiny");
            else if (shownComm.Body != "") Text(a, "「" + shownComm.Body + "」", "small gap");

            var b = Box(observeInfo); b.style.width = new Length(42, LengthUnit.Percent); b.style.paddingRight = 14;
            if (shown != null)
            {
                var h = Box(b, "row"); Text(h, shown.NodeName, "big"); Text(h, VerdictName(shown.Verdict), "chip " + VerdictClass(shown.Verdict)).style.marginLeft = 10;
                foreach (var x in shown.Actions.Take(5)) Text(b, "・" + x, "small");
            }
            var c = Box(observeInfo, "grow");
            foreach (var (k, v) in Describe(shown?.Frame ?? shownComm.Records.LastOrDefault(r => r.Frame != null)?.Frame)) { var r = Box(c, "row"); var l = Text(r, k, "tiny dim"); l.style.width = 92; l.style.flexShrink = 0; Text(r, v, "small grow"); }

            controls.Clear();
            var left = Box(controls, "row"); left.style.flexShrink = 0;
            Btn(left, obs.Paused ? "再生 (P)" : "一時停止 (P)", obs.TogglePause, "mini" + (obs.Paused ? " on" : "")).SetEnabled(obs.Active);
            Btn(left, "1ステップ (N)", obs.Step, "mini").SetEnabled(obs.Active);
            Btn(left, "速さ ×" + ObservationSystem.Speeds[obs.SpeedIndex] + " (O)", () => obs.CycleSpeed(game.MaxSpeed), "mini");
            Btn(left, "最後まで (L)", obs.SkipToEnd, "mini").SetEnabled(obs.Active);
            if (game.Mode == Mode.City) Btn(left, "追跡 (V)", game.TogglePacketCam, "mini" + (game.PacketCam ? " on" : ""));
            var path = shownComm.Visited.Select(id => game.Net.Node(id)?.Name.Split(' ').Last()).Where(x => x != null).ToList();
            var limit = game.Mode == Mode.Bench && DockOpen ? 7 : 12;
            var pathLabel = Text(controls, "通った機器：" + (path.Count > limit ? string.Join(" → ", path.Take(3)) + " → … → " + string.Join(" → ", path.Skip(path.Count - 3)) : string.Join(" → ", path)), "tiny dim");
            pathLabel.style.flexShrink = 1; pathLabel.style.marginLeft = 12; pathLabel.style.unityTextAlign = TextAnchor.MiddleRight;
        }

        /// <summary>処理の記録1件を、層ごとの中身つきで表示する。</summary>
        public void RecordCard(VisualElement parent, StepRecord r)
        {
            var c = Box(parent, "box");
            var h = Box(c, "row"); Text(h, (r.Time / 1000).ToString("0.000") + "秒", "tiny dim").style.width = 70; Text(h, r.NodeName + (r.Port != "" ? "（" + r.Port + "）" : "")); Text(h, VerdictName(r.Verdict), "chip " + VerdictClass(r.Verdict)).style.marginLeft = 8;
            foreach (var x in r.Actions) Text(c, "・" + x, "small");
            if (r.Frame == null) return;
            var d = Box(c, "wrap"); foreach (var (k, v) in Describe(r.Frame)) { Text(d, k + "： " + v, "tiny dim").style.marginRight = 16; }
        }

        // ───────── お知らせ ─────────
        public void Toast(string text, string cls)
        {
            var t = Text(toasts, text, "toast " + cls); t.pickingMode = PickingMode.Ignore;
            while (toasts.childCount > 5) toasts.RemoveAt(0);
            t.schedule.Execute(() => t.style.opacity = 0).StartingIn(5200);
            t.schedule.Execute(t.RemoveFromHierarchy).StartingIn(5700);
        }
        private float bannerTime;
        public void EnterArea(Area a) { bannerName.text = a.Name; bannerName.style.color = Color.Lerp(Art.Hex(a.Color), Color.white, 0.3f); bannerAbout.text = a.About; bannerTime = 3.4f; }

        // ───────── 重ねる画面 ─────────
        public void CloseModal()
        {
            if (!ModalOpen) return;
            var done = onModalClose; onModalClose = null;
            modal.Clear(); device = null; Sfx.Play("close"); game.ModalChanged(false);
            done?.Invoke();
        }
        private VisualElement OpenModal(string cls = "modal")
        {
            onModalClose = null; modal.Clear(); device = null;
            var shade = Box(modal, "layer shade");
            var m = Box(shade, cls);
            game.ModalChanged(true);
            return m;
        }
        public bool IsShowing(DevicePanel p) => p == device || p == benchPanel;
        public void OpenDevice(string id) { var m = OpenModal(); device = new DevicePanel(game, m, id, false); }

        public bool Typing { get { var f = root.focusController?.focusedElement as VisualElement; return f != null && f.panel != null && (f is TextField || f.GetFirstAncestorOfType<TextField>() != null); } }
        public bool PointerOverUi(Vector2 screen)
        {
            var p = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(screen.x, Screen.height - screen.y));
            return root.panel.Pick(p) != null;
        }
        public bool PointerOverButton(Vector2 screen)
        {
            var p = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(screen.x, Screen.height - screen.y));
            var e = root.panel.Pick(p);
            return e != null && (e is Button || e.GetFirstAncestorOfType<Button>() != null);
        }

        /// <summary>会話などの、下に出る枠。</summary>
        private VisualElement Talkbox(string who, string text)
        {
            var m = OpenModal("card");
            m.parent.style.justifyContent = Justify.FlexEnd; m.parent.style.backgroundColor = Color.clear;
            m.style.width = 900; m.style.marginBottom = 60; m.style.paddingTop = 18; m.style.paddingBottom = 16; m.style.paddingLeft = 26; m.style.paddingRight = 26;
            Text(m, who, "h2 accent").style.marginTop = 0;
            var t = Text(m, text); t.style.fontSize = 19; t.style.minHeight = 58;
            return m;
        }
        private void Speak(string who, string[] lines, int i, Action<VisualElement> last)
        {
            var m = Talkbox(who, lines[i]);
            var r = Box(m, "row gap"); r.style.justifyContent = Justify.FlexEnd;
            if (i < lines.Length - 1) Btn(r, "次へ", () => Speak(who, lines, i + 1, last), "primary"); else last(r);
        }

        private readonly Dictionary<string, int> chat = new Dictionary<string, int>();
        public void Talk(Npc n)
        {
            var ms = game.Missions; var active = ms.Active;
            if (active != null && active.Giver == n.Name)
            {
                Speak(n.Name, new[] { "目的：" + (string.IsNullOrEmpty(ms.Current?.Why) ? active.Goal : ms.Current.Why) + "\nやること：" + (ms.Current?.Text ?? "") + (string.IsNullOrEmpty(ms.Current?.Hint) ? "" : "\n手順：" + ms.Current.Hint) }, 0, r =>
                {
                    if (ms.Current?.Quiz != null) Btn(r, "答える (Q)", () => OpenQuiz(ms.Current.Quiz(ms.Context)), "primary");
                    Btn(r, "最初からやり直す", () => Confirm("ミッションを最初からやり直す？ 都市の設定も、開始時の状態に戻る。", () => game.Accept(active)));
                    Btn(r, "あきらめる", () => Confirm("受注中のミッションをあきらめる？ 都市の設定も元に戻る。", game.Abandon), "danger");
                    Btn(r, "続ける", CloseModal, ms.Current?.Quiz != null ? "" : "primary");
                });
                return;
            }
            var offers = Content.Missions.All.Where(m => m.Giver == n.Name && ms.Available(m)).ToList();
            if (offers.Count == 0) { Chat(n); return; }
            var box = Talkbox(n.Name, active != null ? "頼みたいことがあるけど、先に「" + active.Title + "」を終わらせてからの方がよさそう。" : "頼みたいことがあるんだ。どれを引き受けてくれる？");
            var list = Box(box, "gap");
            if (active == null) foreach (var m in offers) Btn(list, (m.Main ? "【メイン】" : "【サブ】") + m.Title + "　" + m.Kind + "・" + m.Level + "　報酬 " + m.Chips, () => Offer(m), "left" + (m.Main ? " primary" : ""));
            var r2 = Box(box, "row gap"); r2.style.justifyContent = Justify.FlexEnd; Btn(r2, "おしゃべりする", () => Chat(n)); Btn(r2, "またあとで", CloseModal);
        }
        private void Chat(Npc n)
        {
            chat.TryGetValue(n.Id, out var i); chat[n.Id] = i + 1;
            Speak(n.Name, new[] { n.Chat[i % n.Chat.Length] }, 0, r => Btn(r, "話を終える", CloseModal, "primary"));
        }
        public void Offer(Mission m, int page = 0) => Speak(m.Giver, m.Intro, page, r => { var g = Box(r.parent, "box"); r.parent.Insert(r.parent.IndexOf(r), g); Text(g, "ミッションの目的", "tiny accent"); Text(g, m.Goal); Btn(r, "またあとで", CloseModal); Btn(r, "引き受ける", () => { CloseModal(); game.Accept(m); }, "primary"); });

        public void OpenQuiz(Question q, string note = "")
        {
            var m = OpenModal("card"); m.style.width = 820; m.style.paddingTop = 24; m.style.paddingBottom = 24; m.style.paddingLeft = 30; m.style.paddingRight = 30;
            Text(m, "確認問題", "dim small"); Text(m, q.Text, "big"); if (note != "") Text(m, note, "bad gap");
            var l = Box(m, "gap");
            for (var i = 0; i < q.Options.Length; i++)
            {
                var k = i;
                Btn(l, q.Options[i], () =>
                {
                    if (k != q.Answer) { Sfx.Play("fail"); OpenQuiz(q, "「" + q.Options[k] + "」ではない。もう一度考えてみよう。"); return; }
                    Sfx.Play("ok");
                    var r = OpenModal("card"); r.style.width = 820; r.style.paddingTop = 24; r.style.paddingBottom = 24; r.style.paddingLeft = 30; r.style.paddingRight = 30;
                    onModalClose = game.Answered;
                    Text(r, "正解！", "h1 good"); Text(r, q.Options[k], "big gap"); Text(r, q.Explain, "gap");
                    var f = Box(r, "row gap"); f.style.justifyContent = Justify.FlexEnd; Btn(f, "わかった", CloseModal, "primary");
                }, "left").style.fontSize = 18;
            }
            var foot = Box(m, "row gap"); foot.style.justifyContent = Justify.FlexEnd; Btn(foot, "あとで答える (Esc)", CloseModal);
        }

        public void MissionClear(Mission m)
        {
            game.Obs.Resume();
            Speak(m.Giver, m.Outro, 0, r => Btn(r, "次へ", () =>
            {
                var c = OpenModal("card"); c.style.width = 700; c.style.paddingTop = 26; c.style.paddingBottom = 26; c.style.paddingLeft = 32; c.style.paddingRight = 32;
                Text(c, "ミッション達成", "gold h2"); Text(c, m.Title, "h1"); Text(c, "報酬：チップ " + m.Chips, "gap");
                if (!string.IsNullOrEmpty(m.Unlock)) Text(c, "新しい地区が開通：" + City.Area(m.Unlock).Name, "big good gap");
                Text(c, "図鑑で学べること", "dim small gap");
                var w = Box(c, "wrap"); foreach (var p in m.Pedia) Btn(w, Pedia.Find(p).Name, () => { OpenMenu("図鑑"); ShowEntry(p); }, "mini");
                var done = Content.Missions.All.Count(x => game.Progress.Done(x.Id));
                Text(c, "達成 " + done + " / " + Content.Missions.All.Length, "small dim gap");
                var f = Box(c, "row gap"); f.style.justifyContent = Justify.FlexEnd; Btn(f, "探索に戻る", CloseModal, "primary");
            }, "primary"));
        }

        public void ShowFragment(Fragment f)
        {
            var c = OpenModal("card"); c.style.width = 680; c.style.paddingTop = 24; c.style.paddingBottom = 24; c.style.paddingLeft = 30; c.style.paddingRight = 30;
            Text(c, "隠しデータを発見　" + game.Progress.fragments.Count + "/" + Fragments.All.Length + "　チップ +20", "gold small"); Text(c, f.Title, "h1"); var t = Text(c, f.Text, "gap"); t.style.fontSize = 18;
            var r = Box(c, "row gap"); r.style.justifyContent = Justify.FlexEnd; Btn(r, "閉じる", CloseModal, "primary");
        }

        public void Welcome()
        {
            var c = OpenModal("card"); c.style.width = 760; c.style.paddingTop = 26; c.style.paddingBottom = 26; c.style.paddingLeft = 32; c.style.paddingRight = 32;
            Text(c, "探索ロボット、起動完了", "h1"); Text(c, "ここは、すべてがネットワークでつながった未来都市。機器を調べて通信を送り、データが届くまでの流れを確かめよう。\nまずは、目の前にいる案内係の「リン」と話そう。黄色い目印が付いている。", "gap");
            foreach (var (k, v) in new[] { ("WASD", "移動（Shift でダッシュ、Space でジャンプ）"), ("マウス", "カメラ（矢印キーか、右ドラッグでも動かせる）"), ("E", "機器を調べる・住民と話す"), ("F", "スキャン：機器の名前と通信ケーブルが見える"), ("Tab", "ミッション・通信記録・図鑑・地図・ロボットの強化"), ("P / N", "通信を一時停止 ／ 1ステップずつ進める"), ("V", "パケットをカメラで追いかける") })
            { var r = Box(c, "row gap"); var l = Text(r, k, "key"); l.style.width = 84; Text(r, v); }
            var f = Box(c, "row gap"); f.style.justifyContent = Justify.FlexEnd; Btn(f, "冒険を始める", CloseModal, "primary");
        }

        // ───────── タイトル ─────────
        public void ShowTitle()
        {
            Show(title, true); Show(hud, false); Show(tags, false); Show(bench, false); Show(observe, false); HideObserve(); ClearToasts();
            title.Clear();
            var g = Box(title); g.style.position = Position.Absolute; g.style.left = 100; g.style.top = 120;
            Text(g, "PACKET", "gametitle"); var t = Text(g, "ADVENTURE", "gametitle"); t.style.marginTop = -22; t.style.color = Art.Hex(0x6EE2FF);
            Text(g, "未来都市を冒険しながら、ネットワークの仕組みを体験する", "big").style.marginBottom = 30;
            var saved = game.Progress.completed.Count > 0 || game.Progress.active != "" || game.Progress.playSeconds > 5;
            if (saved) Btn(g, "つづきから　（達成 " + game.Progress.completed.Count + "/" + Content.Missions.All.Length + "）", game.StartCity, "titlebtn primary");
            Btn(g, "はじめから", () => { if (saved) Confirm("いまの冒険の記録を消して、最初から始める？（構築モードの作品は残る）", game.NewGame); else game.NewGame(); }, "titlebtn" + (saved ? "" : " primary"));
            Btn(g, "実験モード", () => game.StartBench(false), "titlebtn"); Btn(g, "構築モード", () => game.StartBench(true), "titlebtn");
            Btn(g, "設定", () => OpenMenu("設定"), "titlebtn");
            if (Application.platform != RuntimePlatform.WebGLPlayer) Btn(g, "終了", Application.Quit, "titlebtn");
            var v = Text(title, "ver " + Application.version, "tiny dim"); v.style.position = Position.Absolute; v.style.right = 14; v.style.bottom = 8;
        }
        public void HideTitle() { Show(title, false); Show(tags, true); Show(bench, game.Mode == Mode.Bench); Show(hud, game.Mode == Mode.City); shownComm = null; missionKey = ""; }

        public void Confirm(string text, Action yes)
        {
            var c = OpenModal("card"); c.style.width = 560; c.style.paddingTop = 24; c.style.paddingBottom = 20; c.style.paddingLeft = 28; c.style.paddingRight = 28;
            Text(c, text, "big");
            var r = Box(c, "row gap"); r.style.justifyContent = Justify.FlexEnd; Btn(r, "やめる", CloseModal); Btn(r, "はい", () => { CloseModal(); yes(); }, "danger");
        }
    }
}
