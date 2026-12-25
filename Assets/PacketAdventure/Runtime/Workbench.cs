using System.Collections.Generic;
using System.Linq;
using PacketAdventure.Content;
using PacketAdventure.Net;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PacketAdventure.Game
{
    /// <summary>実験モードと構築モードの作業台。機器を置き、つなぎ、条件を変えて試す。</summary>
    public sealed class Workbench : MonoBehaviour
    {
        public static readonly Vector3 Place = new Vector3(2000, 0, 0);
        public const float HalfX = 30, HalfZ = 18, Size = 0.8f;
        public ObservationSystem Obs { get; private set; }
        public NetworkSystem Net { get; private set; }
        public bool Building { get; private set; }
        public Presets.Preset Preset { get; private set; }
        public string Tool = "select";            // select / connect / delete / 機器の種類名
        public string Selected { get; private set; } = "";
        public string SelectedLink { get; private set; } = "";
        public string ConnectFrom { get; private set; } = "";
        public readonly Dictionary<string, GameObject> Models = new Dictionary<string, GameObject>();
        private Camera cam; private GameObject ring, floor; private string drag = ""; private Vector2 pressed; private bool moved;
        private float yaw, pitch = 52, zoom = 46; private Vector3 center;

        public static readonly (DeviceKind kind, string label, int ports)[] Palette =
        {
            (DeviceKind.Pc, "PC", 1), (DeviceKind.Tablet, "タブレット", 1), (DeviceKind.Server, "サーバー", 1), (DeviceKind.Switch, "スイッチ", 8), (DeviceKind.Hub, "ハブ", 6),
            (DeviceKind.Router, "ルーター", 4), (DeviceKind.Firewall, "ファイアウォール", 4), (DeviceKind.AccessPoint, "アクセスポイント", 6),
        };

        public void Init(Camera c)
        {
            cam = c;
            Net = new NetworkSystem(new NetworkSpec());
            Obs = new GameObject("BenchObservation").AddComponent<ObservationSystem>(); Obs.transform.SetParent(transform);
            Obs.Origin = Place; Obs.Scale = Size; Obs.Bind(Net);
            var k = new MeshKit();
            k.Box(Art.Lit(Art.Hex(0x222A4C), 0, 0.75f, 0.2f), new Vector3(0, -0.5f, 0), new Vector3(HalfX * 2 + 6, 1, HalfZ * 2 + 6), 0.2f);
            for (var x = -10; x <= 10; x++) k.Box(Art.Lit(Art.Hex(0x3D5BB5), 0.35f), new Vector3(x * 3, 0.005f, 0), new Vector3(0.05f, 0.02f, HalfZ * 2), 0);
            for (var z = -6; z <= 6; z++) k.Box(Art.Lit(Art.Hex(0x3D5BB5), 0.35f), new Vector3(0, 0.005f, z * 3), new Vector3(HalfX * 2, 0.02f, 0.05f), 0);
            foreach (var s in new[] { -1f, 1f }) { k.Box(Art.Glow(Art.Hex(0x35D6FF), 2), new Vector3(0, 0.05f, s * (HalfZ + 2)), new Vector3(HalfX * 2 + 4, 0.1f, 0.12f), 0.02f); k.Box(Art.Glow(Art.Hex(0x35D6FF), 2), new Vector3(s * (HalfX + 2), 0.05f, 0), new Vector3(0.12f, 0.1f, HalfZ * 2 + 4), 0.02f); }
            floor = k.Build(transform, "作業台", false); floor.transform.position = Place;
            k.Ring(Art.Glow(Art.Hex(0xFFE27A), 2.6f), Vector3.zero, 2.1f, 0.07f, 48, 0.5f); ring = k.Build(transform, "選択", false); ring.SetActive(false);
            Show(false);
        }

        public void Show(bool on) { gameObject.SetActive(on); }

        public void Open(NetworkSpec spec, bool build, Presets.Preset preset)
        {
            Building = build; Preset = preset; Tool = "select"; ConnectFrom = ""; drag = ""; moved = false;
            Net.Load(spec);
            Select(""); center = Vector3.zero; yaw = 0; pitch = 52; zoom = 54;
            RebuildModels(); Obs.Resume(); Obs.ClearPulses(); Obs.Refresh(); shift = -0.078f;
        }

        public void SetTool(string tool) { Tool = tool; ConnectFrom = ""; drag = ""; }

        public void Changed() { if (Building) GameManager.I.Save(); }

        public void RebuildModels()
        {
            foreach (var m in Models.Values) Destroy(m);
            Models.Clear();
            foreach (var d in Net.Spec.devices) AddModel(d);
        }

        private void AddModel(DeviceSpec d)
        {
            var g = DeviceModels.Build(d, transform);
            g.transform.localScale = Vector3.one * Size;
            g.transform.position = Obs.Pos(d);
            var t = Art.Text(g.transform, d.name, new Vector3(0, DeviceModels.HeightOf(d.kind), 0), 1.35f, Color.Lerp(DeviceModels.ColorOf(d.kind), Color.white, 0.6f));
            t.gameObject.AddComponent<Billboard>().Lift = 2.1f * Size;
            Models[d.id] = g;
        }

        public void Select(string id)
        {
            var d = string.IsNullOrEmpty(id) ? null : Net.Spec.Device(id);
            Selected = d != null ? id : ""; SelectedLink = "";
            ring.SetActive(d != null);
            if (d != null) ring.transform.position = Obs.Pos(d) + Vector3.up * 0.1f;
        }
        private void SelectCable(string id) { Select(""); SelectedLink = id; }

        public DeviceSpec Add(DeviceKind kind, float x, float z)
        {
            var p = Palette.First(q => q.kind == kind);
            var n = 1;
            string Id(int i) => p.label + i;
            while (Net.Spec.Device(Id(n)) != null) n++;
            var d = Net.Spec.Add(kind, Id(n), Id(n), p.ports, x, z);
            if (d.IsHost) { var h = 10; while (Net.Spec.devices.Any(o => o.Ip == "192.168.1." + h)) h++; d.ports[0].ip = "192.168.1." + h; }
            if (kind == DeviceKind.Server) { d.http = d.receiver = true; d.pages.Add(new PageSpec { path = "/", body = d.name + " へようこそ。" }); d.certName = "www.my.net"; }
            if (kind == DeviceKind.Firewall) d.rules.Add(new RuleSpec());
            AddModel(d);
            return d;
        }

        public bool Connect(string a, string b)
        {
            if (Net.Spec.Device(a) == null || Net.Spec.Device(b) == null) return false;
            if (Net.Spec.LinkBetween(a, b) != null) { GameManager.I.Ui.Toast("この2台はもうつながっている", "bad"); return false; }
            if (Net.Spec.Connect(a, b) == null) { GameManager.I.Ui.Toast("空いているポートが無い", "bad"); return false; }
            return true;
        }

        public void Delete(string id)
        {
            Net.Spec.Remove(id);
            if (Models.TryGetValue(id, out var g)) Destroy(g);
            Models.Remove(id);
            if (ConnectFrom == id) ConnectFrom = "";
            if (drag == id) drag = "";
            Select("");
            GameManager.I.NetworkChanged();
        }
        public void DeleteLink(string id) { Net.Spec.links.RemoveAll(l => l.id == id); Select(""); GameManager.I.NetworkChanged(); }

        public void Tick(bool typing)
        {
            var kb = Keyboard.current; var mouse = Mouse.current;
            if (mouse == null) return;
            var over = GameManager.I.Ui.PointerOverUi(mouse.position.ReadValue());
            if (!over)
            {
                zoom = Mathf.Clamp(zoom * (1 - Mathf.Clamp(mouse.scroll.ReadValue().y, -1, 1) * 0.08f), 18, 80);
                if (mouse.rightButton.isPressed) { var d = mouse.delta.ReadValue(); yaw += d.x * 0.2f; pitch = Mathf.Clamp(pitch - d.y * 0.15f, 20, 88); }
            }
            if (kb != null && !typing && !GameManager.I.Ui.ModalOpen)
            {
                var v = new Vector3((kb.dKey.isPressed ? 1 : 0) - (kb.aKey.isPressed ? 1 : 0), 0, (kb.wKey.isPressed ? 1 : 0) - (kb.sKey.isPressed ? 1 : 0));
                center += Quaternion.Euler(0, yaw, 0) * v * zoom * 0.6f * Time.deltaTime;
                center = new Vector3(Mathf.Clamp(center.x, -HalfX, HalfX), 0, Mathf.Clamp(center.z, -HalfZ, HalfZ));
                if (kb.deleteKey.wasPressedThisFrame)
                {
                    if (Selected != "") { Delete(Selected); GameManager.I.Ui.RefreshBench(); }
                    else if (SelectedLink != "") { DeleteLink(SelectedLink); GameManager.I.Ui.RefreshBench(); }
                }
            }
            View();
            if (GameManager.I.Ui.ModalOpen) { drag = ""; return; }
            if (ConnectFrom != "" && Net.Spec.Device(ConnectFrom) == null) ConnectFrom = "";

            var ray = cam.ScreenPointToRay(mouse.position.ReadValue());
            if (mouse.leftButton.wasPressedThisFrame && !over)
            {
                var hit = Hit(ray);
                pressed = mouse.position.ReadValue(); moved = false;
                if (Tool == "select") { drag = hit; if (hit != "") Select(hit); else { var c = Obs.CableUnder(ray, 0.6f); if (c != null) SelectCable(c); else Select(""); } GameManager.I.Ui.RefreshBench(); }
                else if (Tool == "delete") { if (hit != "") Delete(hit); else { var c = Obs.CableUnder(ray, 0.6f); if (c != null) DeleteLink(c); } GameManager.I.Ui.RefreshBench(); }
                else if (Tool == "connect")
                {
                    if (hit == "") { ConnectFrom = ""; Select(""); }
                    else if (ConnectFrom == "" || ConnectFrom == hit) { Select(hit); ConnectFrom = hit; }
                    else { if (Connect(ConnectFrom, hit)) { Sfx.Play("ok"); GameManager.I.NetworkChanged(); } ConnectFrom = ""; Select(hit); }
                    GameManager.I.Ui.RefreshBench();
                }
                else if (hit == "" && Ground(ray, out var g))
                {
                    if (Net.Spec.devices.Any(o => o.x == g.x && o.z == g.z)) GameManager.I.Ui.Toast("そこにはもう機器がある", "bad");
                    else { var d = Add((DeviceKind)System.Enum.Parse(typeof(DeviceKind), Tool), g.x, g.z); Sfx.Play("click"); GameManager.I.NetworkChanged(); Select(d.id); GameManager.I.Ui.RefreshBench(); }
                }
                else if (hit != "") { Select(hit); GameManager.I.Ui.RefreshBench(); }
            }
            if (drag != "" && mouse.leftButton.isPressed && Net.Spec.Device(drag) != null)
            {
                if (!moved && (mouse.position.ReadValue() - pressed).magnitude > 8) moved = true;
                if (moved && Ground(ray, out var g))
                {
                    var d = Net.Spec.Device(drag);
                    if (!Net.Spec.devices.Any(o => o != d && o.x == g.x && o.z == g.z) && (d.x != g.x || d.z != g.z)) { d.x = g.x; d.z = g.z; Models[drag].transform.position = Obs.Pos(d); Select(drag); Obs.Refresh(); }
                }
            }
            if (mouse.leftButton.wasReleasedThisFrame) { if (drag != "" && moved) { GameManager.I.NetworkChanged(false); GameManager.I.Ui.RefreshBench(); } drag = ""; }
        }

        private float shift;
        public void View()
        {
            cam.fieldOfView = 42;
            var rot = Quaternion.Euler(pitch, yaw, 0);
            // 左右の画面に隠れない範囲の中央に、作業台が来るようにずらす
            shift = Mathf.Lerp(shift, GameManager.I.Ui.DockOpen ? 0.083f : -0.078f, 1 - Mathf.Exp(-7 * Time.deltaTime));
            var zoom = this.zoom * (1 + (shift + 0.078f) * 1.7f);   // 設定を開いている間は少し引く
            var width = 2 * zoom * Mathf.Tan(21 * Mathf.Deg2Rad) * cam.aspect;
            cam.transform.SetPositionAndRotation(Place + center + rot * new Vector3(shift * width, 0, -zoom), rot);
        }

        private bool Ground(Ray ray, out Vector3 g)
        {
            g = Vector3.zero;
            if (ray.direction.y > -0.01f) return false;
            var p = ray.GetPoint(-ray.origin.y / ray.direction.y) - Place;
            g = new Vector3(Mathf.Round(p.x / 3) * 3, 0, Mathf.Round(p.z / 3) * 3);
            return Mathf.Abs(g.x) <= HalfX && Mathf.Abs(g.z) <= HalfZ;
        }

        private string Hit(Ray ray)
        {
            if (Physics.Raycast(ray, out var h, 300, ~0, QueryTriggerInteraction.Ignore)) foreach (var kv in Models) if (h.transform == kv.Value.transform || h.transform.IsChildOf(kv.Value.transform)) return kv.Key;
            return "";
        }
    }
}
