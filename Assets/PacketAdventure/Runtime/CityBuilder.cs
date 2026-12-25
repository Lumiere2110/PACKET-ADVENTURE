using System.Collections.Generic;
using System.Linq;
using PacketAdventure.Content;
using PacketAdventure.Net;
using UnityEngine;

namespace PacketAdventure.Game
{
    public enum Target { Device, Npc, Fragment }
    /// <summary>近づいて E で調べられるもの。</summary>
    public sealed class Interactable : MonoBehaviour { public Target Kind; public string Id, Label; public float Radius = 4.2f, Height = 3; }

    public sealed class Gate : MonoBehaviour
    {
        public string A, B; public GameObject Barrier; public TMPro.TextMeshPro[] Signs;
        public void Set(bool open, string text) { Barrier.SetActive(!open); foreach (var s in Signs) s.text = text; }
    }

    /// <summary>都市の見た目と当たり判定を組み立てる。中身（機器・住民・隠しデータ）は Content の表から置く。</summary>
    public sealed class CityBuilder : MonoBehaviour
    {
        public readonly List<Gate> Gates = new List<Gate>();
        public readonly Dictionary<string, Interactable> Devices = new Dictionary<string, Interactable>(), People = new Dictionary<string, Interactable>(), Data = new Dictionary<string, Interactable>();
        private readonly List<(Transform t, Vector3 a, Vector3 b, float s, float o)> cars = new List<(Transform, Vector3, Vector3, float, float)>();
        private const float H = City.HalfSize;

        public static Vector3 Center(string area) { var a = City.Area(area); return new Vector3(a.X, 0, a.Z) * City.Spacing; }

        public void Build(NetworkSpec city)
        {
            foreach (var a in City.Areas) BuildArea(a, city);
            for (var i = 0; i < City.Areas.Length; i++)
                foreach (var n in City.Areas[i].Next)
                    if (string.CompareOrdinal(City.Areas[i].Id, n) < 0) BuildBridge(City.Areas[i], City.Area(n));
            foreach (var d in city.devices) PlaceDevice(d);
            foreach (var n in Npcs.All)
            {
                var g = NpcModel.Build(n.Id, Art.Hex(n.Color), transform);
                g.transform.position = Center(n.Area) + new Vector3(n.X, 0, n.Z);
                if (n.Id != "atlas")
                {
                    g.transform.rotation = Quaternion.Euler(0, 180, 0); g.AddComponent<FacePlayer>();
                    // カメラは住民にぶつからず、間に入った住民は隠す
                    foreach (var t in g.GetComponentsInChildren<Transform>()) t.gameObject.layer = 2;
                    var hide = g.AddComponent<HideNear>(); hide.Room = 1.3f; hide.Height = 1.3f;
                }
                People[n.Id] = Mark(g, Target.Npc, n.Id, n.Name, 3.2f, n.Id == "atlas" ? 3.4f : 2.4f);
            }
            foreach (var f in Fragments.All)
            {
                var k = new MeshKit();
                k.Lathe(Art.Glow(Art.Hex(0xFFE27A), 2.6f), Vector3.zero, 4, new Vector2(0, -0.38f), new Vector2(0.24f, 0), new Vector2(0, 0.38f));
                k.Ring(Art.Holo(Art.Hex(0xFFE27A), 0.6f), Vector3.zero, 0.48f, 0.02f, 32);
                var g = k.Build(transform, "隠しデータ " + f.Id);
                g.transform.position = Center(f.Area) + new Vector3(f.X, f.Y, f.Z);
                var s = g.AddComponent<Spin>(); s.Speed = new Vector3(0, 70, 0); s.Bob = 0.12f;
                Data[f.Id] = Mark(g, Target.Fragment, f.Id, f.Title, 1.8f, 0.8f);
                if (f.Y > 3) { Block(Center(f.Area) + new Vector3(f.X, 0, f.Z), new Vector3(3.2f, 3.1f, 3.2f), f.Area); Block(Center(f.Area) + new Vector3(f.X + 3.1f, 0, f.Z), new Vector3(3, 1.5f, 3), f.Area); }
            }
            Skyline(); Traffic();
        }

        private static Interactable Mark(GameObject g, Target kind, string id, string label, float radius, float height)
        {
            var i = g.AddComponent<Interactable>(); i.Kind = kind; i.Id = id; i.Label = label; i.Radius = radius; i.Height = height; return i;
        }

        private void PlaceDevice(DeviceSpec d)
        {
            var g = DeviceModels.Build(d, transform);
            var c = Center(d.area);
            g.transform.position = new Vector3(d.x, 0, d.z);
            // 正面（操作する側）を地区の中心へ向ける
            var away = g.transform.position - c; away.y = 0;
            if (d.kind == DeviceKind.Firewall || d.kind == DeviceKind.Gateway || d.kind == DeviceKind.Switch || d.kind == DeviceKind.Hub) g.transform.rotation = Quaternion.identity;
            else if (away.sqrMagnitude > 1) g.transform.rotation = Quaternion.Euler(0, Mathf.Round(Quaternion.LookRotation(away).eulerAngles.y / 45) * 45, 0);
            var big = d.kind == DeviceKind.Firewall || d.kind == DeviceKind.Gateway;
            Devices[d.id] = Mark(g, Target.Device, d.id, d.name, big ? 6f : 4.4f, DeviceModels.HeightOf(d.kind));
            var plate = Art.Text(g.transform, d.name, new Vector3(0, DeviceModels.HeightOf(d.kind) + 0.75f, 0), 0.62f, Color.Lerp(DeviceModels.ColorOf(d.kind), Color.white, 0.55f));
            plate.gameObject.AddComponent<WorldLabel>();
        }

        private void Block(Vector3 at, Vector3 size, string area)
        {
            var c = Art.Hex(City.Area(area).Color);
            var k = new MeshKit();
            k.Box(Art.Lit(Art.Hex(0x39436B), 0, 0.5f, 0.2f), new Vector3(0, size.y / 2, 0), size, 0.1f);
            k.Box(Art.Glow(c, 1.8f), new Vector3(0, size.y - 0.18f, 0), new Vector3(size.x + 0.04f, 0.06f, size.z + 0.04f), 0.01f);
            var g = k.Build(transform, "足場"); g.transform.position = at;
            var b = g.AddComponent<BoxCollider>(); b.center = new Vector3(0, size.y / 2, 0); b.size = size;
        }

        private static bool Opens(Area a, int side)   // 0:+x 1:+z 2:-x 3:-z
        {
            float dx = side == 0 ? 1 : side == 2 ? -1 : 0, dz = side == 1 ? 1 : side == 3 ? -1 : 0;
            return a.Next.Any(n => { var b = City.Area(n); return Mathf.Approximately(b.X - a.X, dx) && Mathf.Approximately(b.Z - a.Z, dz); });
        }

        private void Wall(Transform parent, Vector3 center, Vector3 size) { var g = new GameObject("見えない壁") { layer = 2 }; g.transform.SetParent(parent, false); g.transform.localPosition = center; g.AddComponent<BoxCollider>().size = size; }

        private void BuildArea(Area a, NetworkSpec city)
        {
            var root = new GameObject("地区 " + a.Name).transform;
            root.SetParent(transform, false);
            root.position = Center(a.Id);
            var c = Art.Hex(a.Color);
            Material floor = Art.Lit(Color.Lerp(Art.Hex(0x2B3357), c, 0.07f), 0, 0.72f, 0.15f), tile = Art.Lit(Color.Lerp(Art.Hex(0x3A446F), c, 0.1f), 0, 0.6f, 0.15f), edge = Art.Glow(c, 2.2f), line = Art.Lit(c, 0.55f), metal = Art.Lit(Art.Hex(0x4A5583), 0, 0.6f, 0.4f), leaf = Art.Lit(Color.Lerp(Art.Hex(0x2FA876), c, 0.25f), 0.18f, 0.2f), trunk = Art.Lit(Art.Hex(0x5A4A5E), 0, 0.3f), dark = Art.Lit(Art.Hex(0x1C2340), 0, 0.5f, 0.3f);
            var k = new MeshKit();
            k.Box(floor, new Vector3(0, -1, 0), new Vector3(H * 2, 2, H * 2), 0.3f);
            k.Lathe(dark, new Vector3(0, -14, 0), 40, new Vector2(0, 0), new Vector2(5, 0.5f), new Vector2(9, 6), new Vector2(24, 11.8f), new Vector2(24, 12.1f), new Vector2(0, 12.1f));
            k.Ring(edge, new Vector3(0, -5, 0), 14.6f, 0.12f, 56);
            // 床の模様
            for (var x = -3; x <= 3; x++) for (var z = -3; z <= 3; z++) if ((x + z) % 2 == 0) k.Box(tile, new Vector3(x * 8.6f, 0.005f, z * 8.6f), new Vector3(8.2f, 0.03f, 8.2f), 0.012f);
            k.Ring(edge, new Vector3(0, 0.03f, 0), 7.5f, 0.07f, 72, 0.5f); k.Ring(line, new Vector3(0, 0.03f, 0), 6.7f, 0.04f, 72, 0.5f);
            for (var i = 0; i < 8; i++) { k.At(Vector3.zero, i * 45 + 22.5f); k.Box(line, new Vector3(0, 0.035f, 8.7f), new Vector3(0.12f, 0.03f, 1.8f), 0.01f); }
            // 縁と手すり
            for (var s = 0; s < 4; s++)
            {
                k.At(Vector3.zero, 90 - s * 90);
                var open = Opens(a, s);
                foreach (var part in open ? new[] { (-18.5f, 27f), (18.5f, 27f) } : new[] { (0f, 64f) })
                {
                    k.Box(edge, new Vector3(part.Item1, 0.06f, H - 0.12f), new Vector3(part.Item2, 0.1f, 0.12f), 0.02f);
                    k.Box(Art.Holo(c, 0.1f), new Vector3(part.Item1, 0.62f, H - 0.3f), new Vector3(part.Item2, 1f, 0.05f), 0);
                    k.Box(metal, new Vector3(part.Item1, 1.14f, H - 0.3f), new Vector3(part.Item2, 0.08f, 0.12f), 0.02f);
                    var w = new GameObject("Rail").transform; w.SetParent(root, false); w.localRotation = Quaternion.Euler(0, 90 - s * 90, 0);
                    Wall(w, new Vector3(part.Item1, 5, H + 0.2f), new Vector3(part.Item2, 14, 1));
                }
                for (var x = -30; x <= 30; x += 5) if (!open || Mathf.Abs(x) > 5) k.Box(metal, new Vector3(x, 0.6f, H - 0.3f), new Vector3(0.14f, 1.2f, 0.16f), 0.03f);
            }
            k.M = Matrix4x4.identity;

            // 縁に並ぶ建物・木・街灯（機器・住民・隠しデータ・通路をよける）
            var keep = city.devices.Where(d => d.area == a.Id).Select(d => (new Vector2(d.x, d.z) - new Vector2(root.position.x, root.position.z), d.kind == DeviceKind.Gateway || d.kind == DeviceKind.Firewall ? 7.5f : 5.2f)).ToList();
            keep.AddRange(Npcs.All.Where(n => n.Area == a.Id).Select(n => (new Vector2(n.X, n.Z), 4f)));
            keep.AddRange(Fragments.All.Where(f => f.Area == a.Id).Select(f => (new Vector2(f.X, f.Z), f.Y > 3 ? 6f : 3.6f)));
            keep.Add((new Vector2(0, -13), 6.5f));   // 地区に着いたときの立ち位置とカメラ
            if (a.Id == "manage") keep.Add((new Vector2(-7f, -19f), 8.5f));
            var links = city.links.Select(l => (city.Device(l.a), city.Device(l.b))).Where(p => p.Item1.area == a.Id && p.Item2.area == a.Id).ToList();
            bool Free(Vector2 p, float r)
            {
                if (Mathf.Abs(p.x) > H - r || Mathf.Abs(p.y) > H - r) return false;
                if ((Mathf.Abs(p.x) < 5 + r && Mathf.Abs(p.y) > 15) || (Mathf.Abs(p.y) < 5 + r && Mathf.Abs(p.x) > 15)) return false;
                if (p.magnitude < 9 + r) return false;
                foreach (var (at, rad) in keep) if ((at - p).magnitude < rad + r * 0.75f) return false;
                foreach (var (da, db) in links)
                {
                    Vector2 s = new Vector2(da.x - root.position.x, da.z - root.position.z), e = new Vector2(db.x - root.position.x, db.z - root.position.z), v = e - s;
                    var t = Mathf.Clamp01(Vector2.Dot(p - s, v) / v.sqrMagnitude);
                    if ((s + v * t - p).magnitude < r + 0.8f) return false;
                }
                return true;
            }
            var rnd = new System.Random(a.Id.Length * 977 + a.Color);
            float R(float lo, float hi) => lo + (hi - lo) * (float)rnd.NextDouble();
            for (var i = 0; i < 260; i++)
            {
                var p = new Vector2(R(-29, 29), R(-29, 29));
                var kind = i < 110 ? 0 : i < 170 ? 1 : 2;
                if (kind == 0 && Mathf.Max(Mathf.Abs(p.x), Mathf.Abs(p.y)) < 22) continue;
                var r = kind == 0 ? R(2.2f, 3.4f) : kind == 1 ? 1.3f : 0.7f;
                if (!Free(p, r)) continue;
                keep.Add((p, kind == 0 ? r + 1.2f : r + 0.4f));
                var at = new Vector3(p.x, 0, p.y);
                if (kind == 0)
                {
                    var h = R(4.5f, 12); var w = r * 1.35f;
                    k.At(at); k.Box(Art.Facade(rnd.Next(6)), new Vector3(0, h / 2, 0), new Vector3(w, h, w), 0.08f); k.Box(metal, new Vector3(0, h + 0.12f, 0), new Vector3(w + 0.25f, 0.24f, w + 0.25f), 0.06f); k.Box(edge, new Vector3(0, h + 0.02f, 0), new Vector3(w + 0.3f, 0.05f, w + 0.3f), 0.01f);
                    k.Box(dark, new Vector3(0, 0.25f, 0), new Vector3(w + 0.4f, 0.5f, w + 0.4f), 0.08f);
                    if (rnd.Next(2) == 0) { k.Box(metal, new Vector3(w * 0.2f, h + 0.6f, 0), new Vector3(w * 0.4f, 0.8f, w * 0.5f), 0.08f); k.Cyl(metal, new Vector3(-w * 0.25f, h + 0.2f, 0), 0.05f, 2.2f, 0.02f, 8); k.Ball(Art.Glow(Art.Hex(0xFF4D5E), 3), new Vector3(-w * 0.25f, h + 2.45f, 0), 0.09f, 1, 10); }
                    else k.Lathe(metal, new Vector3(0, h + 0.2f, 0), 20, new Vector2(w * 0.35f, 0), new Vector2(w * 0.3f, 0.5f), new Vector2(0, 0.8f));
                    var g = new GameObject("ビル"); g.transform.SetParent(root, false); g.transform.localPosition = at + Vector3.up * h / 2; g.AddComponent<BoxCollider>().size = new Vector3(w + 0.4f, h, w + 0.4f);
                }
                else if (kind == 1)
                {
                    var h = R(1.3f, 2.1f);
                    k.At(at); k.Cyl(metal, Vector3.zero, 0.95f, 0.45f, 1.05f, 20); k.Ring(line, new Vector3(0, 0.44f, 0), 1.0f, 0.035f, 24); k.Cyl(trunk, new Vector3(0, 0.4f, 0), 0.13f, h, 0.08f, 10);
                    var lk = new MeshKit(); lk.Ball(leaf, new Vector3(0, 0.2f, 0), 0.95f, 0.85f, 18); lk.Ball(leaf, new Vector3(0.5f, -0.2f, 0.3f), 0.6f, 0.85f, 14); lk.Ball(leaf, new Vector3(-0.45f, -0.25f, -0.3f), 0.62f, 0.85f, 14);
                    var lg = lk.Build(root, "葉"); lg.transform.localPosition = at + Vector3.up * (h + 0.7f); lg.AddComponent<HideNear>(); WorldLabel.Block(lg.transform, new Vector3(0, -0.05f, 0), new Vector3(1.9f, 1.7f, 1.6f));
                    var g = new GameObject("木") { layer = 2 }; g.transform.SetParent(root, false); g.transform.localPosition = at + Vector3.up; var col = g.AddComponent<CapsuleCollider>(); col.radius = 0.9f; col.height = 3;
                }
                else { k.At(at, rnd.Next(8) * 45); k.Box(metal, new Vector3(0, 0.42f, 0), new Vector3(1.7f, 0.1f, 0.55f), 0.03f); k.Box(line, new Vector3(0, 0.35f, 0), new Vector3(1.5f, 0.03f, 0.35f), 0.01f); foreach (var s in new[] { -0.65f, 0.65f }) k.Box(dark, new Vector3(s, 0.2f, 0), new Vector3(0.12f, 0.4f, 0.45f), 0.02f); }
            }
            foreach (var p in new[] { new Vector2(12, 12), new Vector2(-12, 12), new Vector2(12, -12), new Vector2(-12, -12) })
            {
                k.At(new Vector3(p.x, 0, p.y)); k.Cyl(metal, Vector3.zero, 0.09f, 4.2f, 0.06f, 12); k.Cyl(dark, Vector3.zero, 0.22f, 0.4f, 0.16f, 14); k.Ball(Art.Glow(Color.Lerp(c, Color.white, 0.5f), 3), new Vector3(0, 4.4f, 0), 0.24f, 1, 16); k.Ring(metal, new Vector3(0, 4.4f, 0), 0.3f, 0.03f, 20);
                var g = new GameObject("街灯"); g.transform.SetParent(root, false); g.transform.localPosition = new Vector3(p.x, 4.4f, p.y);
                var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = Color.Lerp(c, Color.white, 0.55f); l.range = 24; l.intensity = 26;
                Wall(root, new Vector3(p.x, 1.5f, p.y), new Vector3(0.4f, 3, 0.4f)); WorldLabel.Block(root, new Vector3(p.x, 2.4f, p.y), new Vector3(0.6f, 4.8f, 0.6f)); WorldLabel.Block(root, new Vector3(p.x, 4.4f, p.y), new Vector3(1.1f, 1.1f, 1.1f));
            }
            k.Build(root, "地形");
            var fc = root.gameObject.AddComponent<BoxCollider>(); fc.center = new Vector3(0, -1, 0); fc.size = new Vector3(H * 2, 2, H * 2);

            // 中央に浮かぶ地区の名前
            var sign = new GameObject("看板").transform; sign.SetParent(root, false); sign.localPosition = new Vector3(0, 12.5f, 0); 
            Art.Text(sign, a.Name, Vector3.zero, 2.3f, Color.Lerp(c, Color.white, 0.35f)); Art.Text(sign, a.Theme, new Vector3(0, -1.75f, 0), 0.85f, Color.Lerp(c, Color.white, 0.7f));
            var name = sign.gameObject.AddComponent<WorldLabel>(); name.Near = 26; name.Far = 130; name.Priority = 1;
            for (var i = 0; i < 2; i++) k.Ring(Art.Holo(c, 0.4f - i * 0.15f), new Vector3(0, i * 0.5f, 0), 4.6f + i * 0.9f, 0.05f, 72);
            var halo = k.Build(root, "光の輪", false); halo.transform.localPosition = new Vector3(0, 9.0f, 0); halo.AddComponent<Spin>().Bob = 0.3f;
        }

        private void BuildBridge(Area a, Area b)
        {
            Vector3 ca = Center(a.Id), cb = Center(b.Id), dir = (cb - ca).normalized, mid = (ca + cb) / 2;
            var len = City.Spacing - H * 2;
            var root = new GameObject("橋 " + a.Name + "–" + b.Name).transform;
            root.SetParent(transform, false); root.SetPositionAndRotation(mid, Quaternion.LookRotation(dir));
            Color x = Art.Hex(a.Color), y = Art.Hex(b.Color);
            var k = new MeshKit();
            k.Box(Art.Lit(Art.Hex(0x333C64), 0, 0.7f, 0.2f), new Vector3(0, -0.3f, 0), new Vector3(9, 0.6f, len + 0.5f), 0.1f);
            foreach (var s in new[] { -1f, 1f })
            {
                k.Box(Art.Glow(x, 2.2f), new Vector3(s * 4.4f, 0.06f, -len / 4), new Vector3(0.12f, 0.1f, len / 2), 0.02f); k.Box(Art.Glow(y, 2.2f), new Vector3(s * 4.4f, 0.06f, len / 4), new Vector3(0.12f, 0.1f, len / 2), 0.02f);
                k.Box(Art.Lit(Art.Hex(0x4A5583), 0, 0.6f, 0.4f), new Vector3(s * 4.4f, 1.1f, 0), new Vector3(0.12f, 0.08f, len), 0.02f);
                k.Box(Art.Lit(Art.Hex(0x232A45), 0, 0.6f, 0.4f), new Vector3(s * 4.3f, 2.6f, 0), new Vector3(1, 5.2f, 1.2f), 0.14f); k.Box(Art.Glow(Color.Lerp(x, y, 0.5f), 2.4f), new Vector3(s * 3.77f, 2.6f, 0), new Vector3(0.05f, 4.4f, 0.12f), 0.01f);
                Wall(root, new Vector3(s * 4.9f, 5, 0), new Vector3(1, 14, len + 1));
            }
            k.Box(Art.Lit(Art.Hex(0x10162C), 0, 0.4f, 0.2f), new Vector3(0, 6.1f, 0), new Vector3(9.9f, 2.2f, 1.4f), 0.1f);
            foreach (var e in new[] { 5.05f, 7.15f }) k.Box(Art.Glow(Color.Lerp(x, y, 0.5f), 1.6f), new Vector3(0, e, 0), new Vector3(9.6f, 0.05f, 1.46f), 0.01f);
            for (var z = -8; z <= 8; z += 4) k.Box(Art.Lit(Color.Lerp(x, y, (z + 8) / 16f), 0.5f), new Vector3(0, 0.012f, z), new Vector3(1.6f, 0.02f, 0.16f), 0.004f);
            k.Build(root, "橋");
            var fc = root.gameObject.AddComponent<BoxCollider>(); fc.center = new Vector3(0, -0.3f, 0); fc.size = new Vector3(9, 0.6f, len + 0.5f);
            var g = root.gameObject.AddComponent<Gate>(); g.A = a.Id; g.B = b.Id;
            for (var i = 0; i < 7; i++) k.Box(Art.Holo(Art.Hex(0xFF5B5B), 0.35f), new Vector3(0, 0.6f + i * 0.72f, 0), new Vector3(7.6f, 0.1f, 0.06f), 0);
            k.Box(Art.Holo(Art.Hex(0xFF5B5B), 0.1f), new Vector3(0, 2.6f, 0), new Vector3(7.6f, 5, 0.03f), 0);
            g.Barrier = k.Build(root, "ゲート", false); var bc = g.Barrier.AddComponent<BoxCollider>(); bc.center = new Vector3(0, 5, 0); bc.size = new Vector3(8, 14, 0.5f);
            g.Barrier.layer = 9; // 見えない高さまである壁なので、文字は遮らない（見える部分だけ下で遮る）
            WorldLabel.Block(g.Barrier.transform, new Vector3(0, 2.6f, 0), new Vector3(7.6f, 5.2f, 0.1f));
            WorldLabel.Block(root, new Vector3(0, 6.1f, 0), new Vector3(9.9f, 2.2f, 1.4f)); foreach (var s in new[] { -4.3f, 4.3f }) WorldLabel.Block(root, new Vector3(s, 2.6f, 0), new Vector3(1, 5.2f, 1.2f));
            // 梁を兼ねた看板。両面に同じ文字を、板に収まる大きさで書く
            g.Signs = new[] { 0f, 180f }.Select(turn =>
            {
                var t = Art.Text(root, "", Quaternion.Euler(0, turn, 0) * new Vector3(0, 6.1f, -0.77f), 0.72f, Color.white); t.transform.localRotation = Quaternion.Euler(0, turn, 0);
                t.rectTransform.sizeDelta = new Vector2(9.2f, 1.9f); t.enableAutoSizing = true; t.fontSizeMin = 3; t.fontSizeMax = 7.2f; return t;
            }).ToArray();
            Gates.Add(g);
        }

        private void Skyline()
        {
            var rnd = new System.Random(42);
            float R(float lo, float hi) => lo + (hi - lo) * (float)rnd.NextDouble();
            var k = new MeshKit();
            var placed = new List<Vector2>();
            for (var i = 0; i < 1500 && placed.Count < 210; i++)
            {
                var p = new Vector2(R(-300, 300), R(-300, 300));
                var inside = City.Areas.Any(a => Mathf.Abs(p.x - a.X * City.Spacing) < 54 && Mathf.Abs(p.y - a.Z * City.Spacing) < 54);
                if (inside || p.magnitude > 310 || placed.Any(q => (q - p).magnitude < 17)) continue;
                placed.Add(p);
                float w = R(9, 17), h = R(28, 60) + Mathf.Max(0, p.magnitude - 150) * 0.28f, top = h - 34;
                k.At(new Vector3(p.x, 0, p.y));
                var f = Art.Facade(rnd.Next(6));
                k.Box(f, new Vector3(0, top - h / 2, 0), new Vector3(w, h, w * R(0.7f, 1.2f)), 0.2f); WorldLabel.Block(transform, new Vector3(p.x, top - h / 2, p.y), new Vector3(w, h, w));
                if (rnd.Next(3) > 0) { var h2 = R(6, 18); k.Box(f, new Vector3(0, top + h2 / 2, 0), new Vector3(w * 0.62f, h2, w * 0.6f), 0.2f); top += h2; }
                k.Box(Art.Glow(Art.Hex(City.Areas[rnd.Next(8)].Color), 2), new Vector3(0, top + 0.1f, 0), new Vector3(w * 0.64f, 0.25f, w * 0.62f), 0.05f);
                if (rnd.Next(3) == 0) { k.Cyl(Art.Lit(Art.Hex(0x4A5583)), new Vector3(0, top, 0), 0.3f, 9, 0.06f, 8); k.Ball(Art.Glow(Art.Hex(0xFF4D5E), 3), new Vector3(0, top + 9.2f, 0), 0.4f, 1, 10); }
            }
            k.M = Matrix4x4.identity;
            k.Box(Art.Lit(Art.Hex(0x141A38), 0, 0.85f, 0.3f), new Vector3(0, -40, 0), new Vector3(900, 1, 900), 0);
            for (var i = -14; i <= 14; i++) { k.Box(Art.Lit(Art.Hex(0x2D6BD8), 0.7f), new Vector3(i * 26, -39.4f, 0), new Vector3(0.5f, 0.1f, 760), 0); k.Box(Art.Lit(Art.Hex(0x2D6BD8), 0.7f), new Vector3(0, -39.4f, i * 26), new Vector3(760, 0.1f, 0.5f), 0); }
            k.Build(transform, "遠景", false);
        }

        private void Traffic()
        {
            var rnd = new System.Random(5);
            float R(float lo, float hi) => lo + (hi - lo) * (float)rnd.NextDouble();
            for (var i = 0; i < 46; i++)
            {
                var c = Art.Hex(City.Areas[rnd.Next(8)].Color);
                var k = new MeshKit();
                k.Box(Art.Lit(Art.Hex(0x2A3154), 0, 0.8f, 0.4f), Vector3.zero, new Vector3(1.2f, 0.5f, 2.6f), 0.18f); k.Box(Art.Glow(c, 2.4f), new Vector3(0, 0, -1.32f), new Vector3(0.95f, 0.12f, 0.05f), 0.01f); k.Box(Art.Glow(Color.white, 2.4f), new Vector3(0, 0, 1.32f), new Vector3(0.85f, 0.1f, 0.05f), 0.01f);
                var g = k.Build(transform, "飛ぶ車", false);
                var lane = (rnd.Next(2) == 0 ? -1 : 1) * (rnd.Next(2) == 0 ? 42 : 126) + R(-4, 4); var y = R(14, 34); var along = rnd.Next(2) == 0; var sign = rnd.Next(2) == 0 ? 1 : -1;
                Vector3 a = along ? new Vector3(lane, y, -260 * sign) : new Vector3(-260 * sign, y, lane), b = along ? new Vector3(lane, y, 260 * sign) : new Vector3(260 * sign, y, lane);
                g.transform.rotation = Quaternion.LookRotation(b - a);
                cars.Add((g.transform, a, b, R(0.02f, 0.05f), R(0, 1)));
            }
        }

        private void Update() { foreach (var (t, a, b, s, o) in cars) t.position = Vector3.Lerp(a, b, Mathf.Repeat(Time.time * s + o, 1)); }
    }
}
