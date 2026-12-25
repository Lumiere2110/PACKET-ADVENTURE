using PacketAdventure.Net;
using UnityEngine;

namespace PacketAdventure.Game
{
    /// <summary>ネットワーク機器の3Dモデル。種類ごとに、役割が見た目で伝わる形にする。</summary>
    public static class DeviceModels
    {
        private static readonly Color Dark = Art.Hex(0x232A45), Mid = Art.Hex(0x3C466E), Light = Art.Hex(0xC9D4F2), Black = Art.Hex(0x0E1224);

        /// <summary>機器の色。種類で決まる。</summary>
        public static Color ColorOf(DeviceKind k)
        {
            switch (k)
            {
                case DeviceKind.Switch: return Art.Hex(0x4DFFA6);
                case DeviceKind.Hub: return Art.Hex(0xC8B26A);
                case DeviceKind.Router: return Art.Hex(0xFFB03B);
                case DeviceKind.Server: return Art.Hex(0xA98BFF);
                case DeviceKind.Firewall: return Art.Hex(0xFF4D4D);
                case DeviceKind.AccessPoint: return Art.Hex(0x5BE0FF);
                case DeviceKind.Gateway: return Art.Hex(0x5C8CFF);
                case DeviceKind.Internet: return Art.Hex(0x3DDCFF);
                case DeviceKind.Attacker: return Art.Hex(0xFF2E63);
                default: return Art.Hex(0x35D6FF);
            }
        }

        public static float HeightOf(DeviceKind k)
        {
            switch (k)
            {
                case DeviceKind.Router: return 6.4f;
                case DeviceKind.Server: return 5.2f;
                case DeviceKind.Firewall: return 6.2f;
                case DeviceKind.Gateway: return 7.2f;
                case DeviceKind.Internet: return 7.4f;
                case DeviceKind.AccessPoint: return 5.4f;
                case DeviceKind.Switch: return 2.3f;
                case DeviceKind.Hub: return 1.9f;
                case DeviceKind.Tablet: return 2.5f;
                default: return 3.2f;
            }
        }

        public static GameObject Build(DeviceSpec d, Transform parent)
        {
            var root = new GameObject(d.name);
            root.transform.SetParent(parent, false);
            var c = ColorOf(d.kind);
            Material dark = Art.Lit(Dark, 0, 0.6f, 0.4f), mid = Art.Lit(Mid, 0, 0.55f, 0.3f), light = Art.Lit(Light, 0, 0.6f, 0.1f), black = Art.Lit(Black, 0, 0.85f, 0.2f), glow = Art.Glow(c, 2.4f), soft = Art.Lit(c, 0.5f);
            var k = new MeshKit();
            void Base(float r) { k.Cyl(mid, Vector3.zero, r, 0.25f, r * 0.94f, 40); k.Ring(glow, new Vector3(0, 0.26f, 0), r * 0.88f, 0.04f, 48); }
            void Collide(Vector3 center, Vector3 size) { var b = root.AddComponent<BoxCollider>(); b.center = center; b.size = size; }
            GameObject Part(string name, Vector3 pos, Vector3 spin, float bob = 0) { var g = k.Build(root.transform, name); g.transform.localPosition = pos; var s = g.AddComponent<Spin>(); s.Speed = spin; s.Bob = bob; return g; }

            switch (d.kind)
            {
                case DeviceKind.Pc:
                case DeviceKind.Attacker:
                {
                    var evil = d.kind == DeviceKind.Attacker;
                    Material body = evil ? black : light;
                    Base(1.7f);
                    k.Box(body, new Vector3(0, 0.75f, 0.25f), new Vector3(2.1f, 1.0f, 1.0f), 0.12f);          // 操作卓
                    k.At(new Vector3(0, 1.32f, -0.12f), Quaternion.Euler(-20, 0, 0)); k.Box(dark, Vector3.zero, new Vector3(1.9f, 0.1f, 0.75f), 0.04f);
                    for (var y = 0; y < 3; y++) for (var x = 0; x < 9; x++) k.Box((x * 7 + y * 3) % 11 == 0 ? glow : mid, new Vector3(-0.76f + x * 0.19f, 0.07f, -0.2f + y * 0.19f), new Vector3(0.14f, 0.05f, 0.14f), 0.02f);
                    k.At(new Vector3(0, 2.25f, 0.45f), Quaternion.Euler(8, 0, 0));
                    k.Box(body, Vector3.zero, new Vector3(2.5f, 1.6f, 0.22f), 0.1f); k.Box(black, new Vector3(0, 0, -0.1f), new Vector3(2.25f, 1.36f, 0.08f), 0.03f);
                    for (var i = 0; i < 5; i++) k.Box(i == 0 ? glow : soft, new Vector3(-0.35f + (i % 2) * 0.12f, 0.45f - i * 0.22f, -0.15f), new Vector3(i == 0 ? 1.3f : 1.1f - i * 0.17f, 0.07f, 0.02f), 0.005f);
                    k.Box(glow, new Vector3(0.75f, -0.35f, -0.15f), new Vector3(0.35f, 0.35f, 0.02f), 0.005f);
                    k.M = Matrix4x4.identity; k.Cyl(mid, new Vector3(0, 1.2f, 0.5f), 0.12f, 0.6f);
                    k.Cyl(mid, new Vector3(1.05f, 2.9f, 0.5f), 0.03f, 0.5f, 0.02f, 8); k.Ball(glow, new Vector3(1.05f, 3.45f, 0.5f), 0.08f, 1, 12);
                    Collide(new Vector3(0, 1.4f, 0.3f), new Vector3(2.4f, 2.8f, 1.3f));
                    break;
                }
                case DeviceKind.Tablet:
                    Base(0.8f);
                    k.Build(root.transform, "Base");
                    k.Box(light, Vector3.zero, new Vector3(1.0f, 1.45f, 0.1f), 0.05f); k.Box(black, new Vector3(0, 0, -0.04f), new Vector3(0.86f, 1.25f, 0.05f), 0.02f);
                    for (var i = 0; i < 3; i++) k.Box(i == 0 ? glow : soft, new Vector3(0, 0.35f - i * 0.28f, -0.07f), new Vector3(0.6f - i * 0.1f, 0.1f, 0.02f), 0.005f);
                    Part("Tablet", new Vector3(0, 1.6f, 0), Vector3.zero, 0.18f);
                    Collide(new Vector3(0, 1.2f, 0), new Vector3(1, 2.4f, 0.8f));
                    break;
                case DeviceKind.Server:
                    Base(1.9f);
                    k.Box(dark, new Vector3(0, 2.6f, 0), new Vector3(2.1f, 4.8f, 1.9f), 0.14f);
                    k.Box(black, new Vector3(0, 2.6f, -0.93f), new Vector3(1.75f, 4.3f, 0.08f), 0.02f);
                    for (var i = 0; i < 9; i++)
                    {
                        var y = 0.75f + i * 0.45f;
                        k.Box(mid, new Vector3(0, y, -0.98f), new Vector3(1.62f, 0.34f, 0.08f), 0.03f);
                        for (var j = 0; j < 4; j++) k.Box((i * 5 + j * 3) % 7 < 3 ? glow : soft, new Vector3(-0.66f + j * 0.15f, y, -1.03f), new Vector3(0.08f, 0.08f, 0.03f), 0.01f);
                        k.Box(black, new Vector3(0.35f, y, -1.03f), new Vector3(0.7f, 0.12f, 0.02f), 0.01f);
                    }
                    foreach (var s in new[] { -1f, 1f }) k.Box(glow, new Vector3(s * 1.07f, 2.6f, -0.6f), new Vector3(0.04f, 4.3f, 0.08f), 0.01f);
                    k.Build(root.transform, "Rack");
                    if (d.dnsServer) { k.Box(light, new Vector3(-0.32f, 0, 0), new Vector3(0.62f, 0.85f, 0.08f), 0.02f); k.Box(light, new Vector3(0.32f, 0, 0), new Vector3(0.62f, 0.85f, 0.08f), 0.02f); k.Box(glow, Vector3.zero, new Vector3(0.05f, 0.9f, 0.12f), 0.01f); }
                    else if (d.dhcpServer) { for (var i = 0; i < 3; i++) k.Box(i == 0 ? glow : soft, new Vector3(0, i * 0.22f - 0.2f, 0), new Vector3(0.8f - i * 0.15f, 0.12f, 0.5f), 0.02f); }
                    else { k.Ball(Art.Holo(c, 0.35f), Vector3.zero, 0.5f); k.Ring(glow, Vector3.zero, 0.5f, 0.02f); k.At(Vector3.zero, Quaternion.Euler(90, 0, 0)).Ring(glow, Vector3.zero, 0.5f, 0.02f); k.At(Vector3.zero, Quaternion.Euler(90, 90, 0)).Ring(glow, Vector3.zero, 0.5f, 0.02f); }
                    Part("Icon", new Vector3(0, 5.75f, 0), new Vector3(0, 40, 0), 0.12f);
                    Collide(new Vector3(0, 2.5f, 0), new Vector3(2.2f, 5, 2));
                    break;
                case DeviceKind.Switch:
                case DeviceKind.Hub:
                {
                    var hub = d.kind == DeviceKind.Hub;
                    var w = hub ? 2.4f : 3.8f;
                    k.Box(mid, new Vector3(0, 0.15f, 0), new Vector3(w + 0.7f, 0.3f, 2.6f), 0.08f);
                    k.Box(hub ? Art.Lit(Art.Hex(0x7C6F4B), 0, 0.2f) : dark, new Vector3(0, 0.95f, 0), new Vector3(w, 1.3f, 1.9f), 0.14f);
                    k.Box(black, new Vector3(0, 0.95f, -0.94f), new Vector3(w - 0.35f, 0.8f, 0.06f), 0.02f);
                    var n = Mathf.Max(4, d.ports.Count);
                    for (var i = 0; i < n; i++)
                    {
                        var x = (i - (n - 1) / 2f) * (w - 0.7f) / n;
                        k.Box(mid, new Vector3(x, 0.85f, -0.98f), new Vector3(0.3f, 0.3f, 0.06f), 0.03f); k.Box(black, new Vector3(x, 0.85f, -1.02f), new Vector3(0.2f, 0.18f, 0.03f), 0.01f);
                        k.Box(glow, new Vector3(x, 1.18f, -0.99f), new Vector3(0.12f, 0.07f, 0.04f), 0.01f);
                    }
                    k.Box(glow, new Vector3(0, 1.62f, 0), new Vector3(w - 0.5f, 0.05f, 0.08f), 0.01f);
                    k.Build(root.transform, "Body");
                    // 屋根の上の矢印：スイッチは行き先を選ぶ、ハブは全方向
                    if (hub) for (var i = 0; i < 4; i++) { k.At(Vector3.zero, i * 90); Arrow(k, glow, 0.1f, 0.7f); }
                    else { k.At(new Vector3(-0.35f, 0, 0.2f), 90); Arrow(k, glow, -0.2f, 1.2f); k.At(new Vector3(0.35f, 0, -0.2f), -90); Arrow(k, glow, -0.2f, 1.2f); }
                    Part("Arrows", new Vector3(0, 2.15f, 0), hub ? new Vector3(0, 30, 0) : Vector3.zero, 0.08f);
                    Collide(new Vector3(0, 0.85f, 0), new Vector3(w + 0.2f, 1.7f, 2.1f));
                    break;
                }
                case DeviceKind.Router:
                    Base(2.0f);
                    k.Lathe(dark, Vector3.zero, 40, new Vector2(1.5f, 0.25f), new Vector2(1.1f, 1.1f), new Vector2(0.75f, 2.8f), new Vector2(0.8f, 4.0f), new Vector2(1.2f, 4.6f), new Vector2(1.25f, 5.0f), new Vector2(0.9f, 5.35f), new Vector2(0, 5.5f));
                    for (var i = 0; i < 4; i++) { k.At(Vector3.zero, i * 90 + 45); k.Box(glow, new Vector3(0, 1.95f, -0.93f), new Vector3(0.08f, 1.5f, 0.06f), 0.01f); k.Box(mid, new Vector3(0, 0.75f, -1.35f), new Vector3(0.5f, 0.8f, 0.5f), 0.08f); }
                    k.M = Matrix4x4.identity; k.Ring(glow, new Vector3(0, 4.8f, 0), 1.27f, 0.06f);
                    k.Build(root.transform, "Tower");
                    k.Ring(light, Vector3.zero, 1.75f, 0.1f, 48, 1.6f);
                    for (var i = 0; i < 4; i++) { k.At(Vector3.zero, i * 90); Arrow(k, glow, 1.5f, 2.35f); }
                    Part("Ring", new Vector3(0, 3.3f, 0), new Vector3(0, 28, 0));
                    k.Ball(glow, Vector3.zero, 0.28f); Part("Beacon", new Vector3(0, 6.0f, 0), Vector3.zero, 0.12f);
                    Collide(new Vector3(0, 2.7f, 0), new Vector3(2.3f, 5.4f, 2.3f));
                    break;
                case DeviceKind.Firewall:
                    k.Box(mid, new Vector3(0, 0.15f, 0), new Vector3(8.4f, 0.3f, 2.6f), 0.08f);
                    foreach (var s in new[] { -1f, 1f })
                    {
                        k.Box(dark, new Vector3(s * 3.2f, 3, 0), new Vector3(1.6f, 5.6f, 1.9f), 0.16f); k.Box(glow, new Vector3(s * 3.2f, 3, -0.97f), new Vector3(0.12f, 4.6f, 0.05f), 0.01f); k.Box(glow, new Vector3(s * 3.2f, 3, 0.97f), new Vector3(0.12f, 4.6f, 0.05f), 0.01f);
                        k.Box(light, new Vector3(s * 3.2f, 5.95f, 0), new Vector3(1.9f, 0.35f, 2.2f), 0.1f);
                    }
                    k.Box(dark, new Vector3(0, 5.3f, 0), new Vector3(5, 1.0f, 1.4f), 0.12f);
                    // 盾の印
                    k.Face(glow, Vector3.back, new Vector3(-0.35f, 5.65f, -0.75f), new Vector3(0.35f, 5.65f, -0.75f), new Vector3(0.35f, 5.2f, -0.75f), new Vector3(0, 4.88f, -0.75f), new Vector3(-0.35f, 5.2f, -0.75f));
                    for (var y = 0; y < 6; y++) for (var x = 0; x < 4; x++) k.Box(Art.Holo(c, 0.22f), new Vector3(-1.75f + x * 1.15f + (y % 2) * 0.1f, 0.75f + y * 0.7f, 0), new Vector3(1.05f, 0.6f, 0.1f), 0.02f);
                    Collide(new Vector3(0, 3, 0), new Vector3(8, 6, 1.9f));
                    break;
                case DeviceKind.AccessPoint:
                    Base(1.3f);
                    k.Lathe(light, Vector3.zero, 24, new Vector2(0.45f, 0.25f), new Vector2(0.16f, 1.0f), new Vector2(0.12f, 3.9f), new Vector2(0, 3.95f));
                    k.Cyl(dark, new Vector3(0, 3.8f, 0), 0.75f, 0.3f, 0.9f, 32); k.Cyl(light, new Vector3(0, 4.1f, 0), 0.9f, 0.18f, 0.6f, 32);
                    foreach (var s in new[] { -1f, 1f }) { k.At(new Vector3(s * 0.55f, 4.1f, 0), Quaternion.Euler(0, 0, -s * 14)); k.Cyl(dark, Vector3.zero, 0.06f, 1.2f, 0.04f, 12); k.Ball(glow, new Vector3(0, 1.25f, 0), 0.09f, 1, 12); }
                    k.M = Matrix4x4.identity; k.Ring(glow, new Vector3(0, 3.95f, 0), 0.84f, 0.04f);
                    Collide(new Vector3(0, 2.1f, 0), new Vector3(1.2f, 4.2f, 1.2f));
                    break;
                case DeviceKind.Gateway:
                    k.Box(mid, new Vector3(0, 0.15f, 0), new Vector3(6.6f, 0.3f, 3f), 0.08f);
                    k.At(new Vector3(0, 3.5f, 0), Quaternion.Euler(90, 0, 0));
                    k.Ring(dark, Vector3.zero, 2.9f, 0.5f, 56, 1.3f); k.Ring(glow, Vector3.zero, 2.38f, 0.06f, 56); k.Ring(glow, new Vector3(0, 0.62f, 0), 2.9f, 0.06f, 56); k.Ring(glow, new Vector3(0, -0.62f, 0), 2.9f, 0.06f, 56);
                    k.Cyl(Art.Holo(c, 0.18f), new Vector3(0, -0.03f, 0), 2.4f, 0.06f, -1, 56);
                    k.Build(root.transform, "Arch");
                    k.At(Vector3.zero, Quaternion.Euler(90, 0, 0)); for (var i = 0; i < 6; i++) { k.At(Vector3.zero, Quaternion.Euler(0, 0, i * 60)); k.Box(light, new Vector3(0, 1.9f, 0), new Vector3(0.5f, 0.12f, 0.12f), 0.03f); }
                    Part("Inner", new Vector3(0, 3.5f, 0), new Vector3(0, 0, 20));
                    Collide(new Vector3(0, 3.4f, 0), new Vector3(6.6f, 6.8f, 1.4f));
                    break;
                case DeviceKind.Internet:
                    Base(2.4f);
                    k.Lathe(dark, Vector3.zero, 40, new Vector2(1.9f, 0.25f), new Vector2(0.8f, 1.1f), new Vector2(0.6f, 1.9f), new Vector2(0, 2.0f));
                    k.Build(root.transform, "Stand");
                    k.Ball(Art.Lit(Art.Hex(0x14305E), 0.4f, 0.8f), Vector3.zero, 1.9f, 1, 40);
                    for (var i = -2; i <= 2; i++) k.Ring(glow, new Vector3(0, i * 0.62f, 0), Mathf.Sqrt(1.93f * 1.93f - i * i * 0.384f), 0.018f, 48);
                    for (var i = 0; i < 4; i++) { k.At(Vector3.zero, Quaternion.Euler(90, i * 45, 0)); k.Ring(glow, Vector3.zero, 1.93f, 0.018f, 48); }
                    var rnd = new System.Random(3);
                    for (var i = 0; i < 26; i++) { var v = new Vector3((float)rnd.NextDouble() - .5f, (float)rnd.NextDouble() - .5f, (float)rnd.NextDouble() - .5f).normalized * 1.95f; k.At(v); k.Ball(Art.Glow(Art.Hex(0xFFE08A), 2.5f), Vector3.zero, 0.07f, 1, 8); }
                    Part("Globe", new Vector3(0, 4.4f, 0), new Vector3(0, 10, 0));
                    k.At(Vector3.zero, Quaternion.Euler(18, 0, 12)); k.Ring(light, Vector3.zero, 2.6f, 0.06f, 56); Part("Orbit", new Vector3(0, 4.4f, 0), new Vector3(0, -16, 0));
                    Collide(new Vector3(0, 3.2f, 0), new Vector3(3, 6.4f, 3));
                    break;
            }
            k.Build(root.transform, "Body");
            return root;
        }

        private static void Arrow(MeshKit k, Material m, float from, float to)
        {
            k.Box(m, new Vector3(0, 0, (from + to - 0.3f) / 2), new Vector3(0.12f, 0.06f, Mathf.Max(0.05f, to - from - 0.3f)), 0.01f);
            foreach (var y in new[] { 0.03f, -0.03f }) k.Face(m, new Vector3(0, y, 0), new Vector3(-0.22f, y, to - 0.32f), new Vector3(0, y, to), new Vector3(0.22f, y, to - 0.32f));
        }
    }

    /// <summary>主人公の小型ロボット。色と頭の飾りを付け替えられる。</summary>
    public sealed class RobotModel : MonoBehaviour
    {
        private Transform body, head, armL, armR, eyes, wheel;
        private GameObject topPart; private Light lamp;
        private float blink, phase, squash;
        public Vector3 Velocity; public bool Grounded = true;
        private Color color;

        public static RobotModel Create(Transform parent)
        {
            var go = new GameObject("Robot");
            go.transform.SetParent(parent, false);
            return go.AddComponent<RobotModel>();
        }

        public void Dress(Color c, string top)
        {
            foreach (Transform t in transform) Destroy(t.gameObject);
            color = c;
            Material white = Art.Lit(Art.Hex(0xEEF3FF), 0.04f, 0.75f, 0.05f), dark = Art.Lit(Art.Hex(0x1A2038), 0, 0.85f, 0.4f), paint = Art.Lit(c, 0.35f, 0.7f), glow = Art.Glow(c, 3f), black = Art.Lit(Art.Hex(0x070A16), 0, 0.95f, 0.1f);
            var k = new MeshKit();
            body = new GameObject("BodyPivot").transform; body.SetParent(transform, false);
            // 胴：たまご形＋帯
            k.Lathe(white, Vector3.zero, 40, MeshKit.Smooth(new Vector2(0, -0.3f), new Vector2(0.2f, -0.27f), new Vector2(0.33f, -0.15f), new Vector2(0.37f, 0), new Vector2(0.33f, 0.16f), new Vector2(0.2f, 0.26f), new Vector2(0, 0.29f)));
            k.Ring(paint, new Vector3(0, -0.02f, 0), 0.355f, 0.045f, 32, 1.2f);
            k.Ball(glow, new Vector3(0, 0.06f, 0.345f), 0.065f, 1, 16); k.Box(paint, new Vector3(0, 0.02f, -0.36f), new Vector3(0.36f, 0.34f, 0.16f), 0.06f);
            var b = k.Build(body, "Body"); b.transform.localPosition = new Vector3(0, 0.58f, 0);
            // 頭：丸い画面の顔
            head = new GameObject("Head").transform; head.SetParent(body, false); head.localPosition = new Vector3(0, 1.08f, 0);
            k.Lathe(white, Vector3.zero, 48, MeshKit.Smooth(new Vector2(0, -0.27f), new Vector2(0.24f, -0.235f), new Vector2(0.39f, -0.12f), new Vector2(0.43f, 0.03f), new Vector2(0.38f, 0.18f), new Vector2(0.23f, 0.29f), new Vector2(0, 0.33f)));
            k.Build(head, "Skull");
            k.Ball(black, Vector3.zero, 0.36f, 0.72f, 32);
            var visor = k.Build(head, "Visor"); visor.transform.localPosition = new Vector3(0, 0.02f, 0.125f);
            foreach (var s in new[] { -1f, 1f }) { k.At(new Vector3(s * 0.42f, 0.02f, 0), Quaternion.Euler(0, 0, 90)); k.Cyl(paint, new Vector3(0, -0.05f, 0), 0.13f, 0.1f, -1, 24); k.Ring(glow, new Vector3(0, -s * 0.055f, 0), 0.08f, 0.014f, 24); }
            k.Build(head, "Ears");
            eyes = new GameObject("Eyes").transform; eyes.SetParent(head, false); eyes.localPosition = new Vector3(0, 0.03f, 0.47f);
            foreach (var s in new[] { -1f, 1f }) { k.At(new Vector3(s * 0.13f, 0, -0.02f), Quaternion.Euler(0, s * 18, 0)); k.Box(glow, Vector3.zero, new Vector3(0.085f, 0.15f, 0.03f), 0.012f); }
            k.Build(eyes, "Eye");
            // 腕
            Transform Arm(float s)
            {
                var a = new GameObject("Arm").transform; a.SetParent(body, false); a.localPosition = new Vector3(s * 0.4f, 0.68f, 0);
                k.Ball(paint, Vector3.zero, 0.09f, 1, 16); k.Cyl(dark, new Vector3(0, -0.24f, 0), 0.04f, 0.2f, 0.045f, 12); k.Ball(white, new Vector3(0, -0.29f, 0), 0.085f, 1, 16);
                k.Build(a, "ArmMesh"); return a;
            }
            armL = Arm(-1); armR = Arm(1);
            // 足もとの球形ホイール
            wheel = new GameObject("Wheel").transform; wheel.SetParent(transform, false); wheel.localPosition = new Vector3(0, 0.21f, 0);
            k.Ball(dark, Vector3.zero, 0.2f); k.Ring(glow, Vector3.zero, 0.2f, 0.018f, 32); k.At(Vector3.zero, Quaternion.Euler(90, 0, 0)).Ring(glow, Vector3.zero, 0.2f, 0.018f, 32);
            k.Build(wheel, "Ball");
            // 頭の飾り
            switch (top)
            {
                case "top-dish": k.Cyl(dark, new Vector3(0, 0.3f, 0), 0.025f, 0.12f, -1, 10); k.At(new Vector3(0, 0.44f, 0), Quaternion.Euler(50, 0, 0)); k.Lathe(white, Vector3.zero, 28, new Vector2(0, 0), new Vector2(0.12f, 0.03f), new Vector2(0.2f, 0.1f)); k.Lathe(paint, Vector3.zero, 28, new Vector2(0.2f, 0.1f), new Vector2(0.12f, 0.04f), new Vector2(0, 0.01f)); k.Cyl(dark, Vector3.zero, 0.012f, 0.16f, -1, 8); k.Ball(glow, new Vector3(0, 0.17f, 0), 0.035f, 1, 12); break;
                case "top-halo": k.Ring(glow, new Vector3(0, 0.52f, 0), 0.26f, 0.025f, 40); break;
                case "top-crown": k.Ring(Art.Glow(Art.Hex(0xFFD23D), 1.6f), new Vector3(0, 0.31f, 0), 0.21f, 0.035f, 32, 1.6f); for (var i = 0; i < 6; i++) { k.At(Vector3.zero, i * 60); k.Lathe(Art.Lit(Art.Hex(0xFFD23D), 0.5f, 0.8f, 0.6f), new Vector3(0, 0.33f, 0.21f), 10, new Vector2(0.05f, 0), new Vector2(0, 0.17f)); k.Ball(glow, new Vector3(0, 0.52f, 0.21f), 0.025f, 1, 10); } break;
                default: k.Cyl(dark, new Vector3(0, 0.3f, 0), 0.02f, 0.26f, 0.012f, 10); k.Ball(glow, new Vector3(0, 0.6f, 0), 0.055f, 1, 16); break;
            }
            topPart = k.Build(head, "Top");
            var l = new GameObject("Lamp"); l.transform.SetParent(transform, false); l.transform.localPosition = new Vector3(0, 1.2f, 0.6f);
            lamp = l.AddComponent<Light>(); lamp.type = LightType.Point; lamp.color = Color.Lerp(c, Color.white, 0.4f); lamp.range = 7; lamp.intensity = 2.2f;
        }

        public void Squash(float amount) => squash = amount;

        private void Update()
        {
            if (body == null) return;
            var local = transform.InverseTransformDirection(Velocity);
            var speed = new Vector2(local.x, local.z).magnitude;
            phase += Time.deltaTime * (2.2f + speed * 0.9f);
            squash = Mathf.MoveTowards(squash, 0, Time.deltaTime * 2.2f);
            body.localPosition = new Vector3(0, 0.1f + Mathf.Sin(phase) * 0.025f - squash * 0.25f, 0);
            body.localScale = new Vector3(1 + squash * 0.25f, 1 - squash * 0.3f, 1 + squash * 0.25f);
            var tilt = Quaternion.Euler(Mathf.Clamp(local.z * 1.7f, -18, 18), 0, Mathf.Clamp(-local.x * 1.5f, -14, 14));
            body.localRotation = Quaternion.Slerp(body.localRotation, tilt, Time.deltaTime * 8);
            head.localRotation = Quaternion.Euler(Mathf.Sin(phase * 0.5f) * 2 - Mathf.Clamp(local.z * 1.0f, -9, 9), 0, Mathf.Sin(phase * 0.37f) * 2.5f);
            var swing = Grounded ? Mathf.Sin(phase * 1.4f) * Mathf.Clamp01(speed / 6) * 32 : -65;
            armL.localRotation = Quaternion.Euler(swing + speed * 2, 0, Grounded ? -10 : -40); armR.localRotation = Quaternion.Euler(-swing + speed * 2, 0, Grounded ? 10 : 40);
            wheel.Rotate(transform.right, speed * Time.deltaTime * 200, Space.World);
            blink -= Time.deltaTime;
            if (blink < -0.13f) blink = Random.Range(1.8f, 4.5f);
            eyes.localScale = new Vector3(1, blink < 0 ? 0.1f : 1, 1);
        }
    }

    /// <summary>住民のモデル。</summary>
    public static class NpcModel
    {
        public static GameObject Build(string id, Color c, Transform parent)
        {
            var root = new GameObject("NPC " + id);
            root.transform.SetParent(parent, false);
            var k = new MeshKit();
            var seed = 0; foreach (var ch in id) seed = seed * 31 + ch; seed &= 0xFFFF;
            Material coat = Art.Lit(c, 0.08f, 0.35f), trim = Art.Glow(c, 1.8f), dark = Art.Lit(Art.Hex(0x2A2F4A), 0, 0.5f), skin = Art.Lit(Art.Hex(new[] { 0xF6D2B8, 0xD9A27C, 0x8F5E42, 0xFFE3CF }[seed % 4]), 0.03f, 0.3f),
                hair = Art.Lit(Art.Hex(new[] { 0x2B2333, 0x6B3E2E, 0xD8C27A, 0x4A5A9A, 0xC05A7A }[seed / 4 % 5]), 0.03f, 0.55f), eye = Art.Lit(Art.Hex(0x141827), 0, 0.9f);
            if (id == "atlas")
            {
                k.Ball(Art.Holo(c, 0.35f), Vector3.zero, 0.75f); for (var i = 0; i < 3; i++) { k.At(Vector3.zero, Quaternion.Euler(i * 60, 0, 90)); k.Ring(Art.Glow(Art.Hex(0x9FE8FF), 2.4f), Vector3.zero, 0.95f + i * 0.14f, 0.025f, 48); }
                k.M = Matrix4x4.identity; k.Ball(Art.Glow(Color.white, 2.5f), Vector3.zero, 0.24f);
                var g = k.Build(root.transform, "Core"); g.transform.localPosition = new Vector3(0, 1.9f, 0); var s = g.AddComponent<Spin>(); s.Speed = new Vector3(8, 34, 0); s.Bob = 0.15f;
                k.Cyl(dark, Vector3.zero, 0.8f, 0.3f, 0.65f, 32); k.Ring(trim, new Vector3(0, 0.3f, 0), 0.6f, 0.03f); k.Build(root.transform, "Stand");
                return root;
            }
            foreach (var s in new[] { -1f, 1f }) { k.Cyl(dark, new Vector3(s * 0.13f, 0.05f, 0), 0.085f, 0.62f, 0.1f, 14); k.Box(dark, new Vector3(s * 0.13f, 0.07f, 0.05f), new Vector3(0.17f, 0.14f, 0.32f), 0.05f); }
            k.Lathe(coat, Vector3.zero, 28, new Vector2(0.36f, 0.5f), new Vector2(0.31f, 0.8f), new Vector2(0.24f, 1.08f), new Vector2(0.27f, 1.3f), new Vector2(0.2f, 1.44f), new Vector2(0.08f, 1.5f));
            k.Ring(trim, new Vector3(0, 0.51f, 0), 0.35f, 0.018f, 32); k.Ring(dark, new Vector3(0, 1.06f, 0), 0.245f, 0.03f, 28); k.Box(trim, new Vector3(0, 1.06f, 0.27f), new Vector3(0.1f, 0.07f, 0.03f), 0.01f);
            foreach (var s in new[] { -1f, 1f }) { k.At(new Vector3(s * 0.29f, 1.34f, 0), Quaternion.Euler(6, 0, s * 13)); k.Ball(coat, Vector3.zero, 0.1f, 1, 14); k.Cyl(coat, new Vector3(0, -0.5f, 0), 0.075f, 0.5f, 0.085f, 14); k.Ball(skin, new Vector3(0, -0.55f, 0), 0.075f, 1, 12); }
            k.M = Matrix4x4.identity;
            k.Cyl(skin, new Vector3(0, 1.42f, 0), 0.075f, 0.14f, -1, 12); k.Ball(skin, new Vector3(0, 1.76f, 0), 0.235f, 1.06f, 28);
            k.At(new Vector3(0, 1.79f, -0.02f), Quaternion.Euler(-24, 0, 0)); k.Lathe(hair, Vector3.zero, 28, new Vector2(0.262f, -0.02f), new Vector2(0.258f, 0.09f), new Vector2(0.19f, 0.2f), new Vector2(0, 0.262f)); k.M = Matrix4x4.identity; k.Ball(hair, new Vector3(0, 1.74f, -0.085f), 0.215f, seed % 2 == 0 ? 1.25f : 1.0f, 20);
            if (seed % 3 == 0) k.Ball(hair, new Vector3(0, 2.07f, -0.08f), 0.1f, 1, 16);
            foreach (var s in new[] { -1f, 1f }) k.Ball(eye, new Vector3(s * 0.085f, 1.75f, 0.212f), 0.034f, 1.5f, 12);
            if (id == "guard") { k.Lathe(dark, new Vector3(0, 1.84f, 0), 28, new Vector2(0.3f, 0), new Vector2(0.28f, 0.14f), new Vector2(0, 0.25f)); k.Ring(trim, new Vector3(0, 1.86f, 0), 0.295f, 0.02f, 28); }
            if (id == "mao") { k.Cyl(Art.Lit(Color.white, 0.05f), new Vector3(0, 1.93f, 0), 0.25f, 0.13f, 0.31f, 28); k.Cyl(dark, new Vector3(0, 1.88f, 0.05f), 0.28f, 0.05f, -1, 28); }
            if (id == "mina") foreach (var s in new[] { -1f, 1f }) k.At(new Vector3(s * 0.085f, 1.75f, 0.24f), Quaternion.Euler(90, 0, 0)).Ring(trim, Vector3.zero, 0.062f, 0.011f, 20);
            var body = k.Build(root.transform, "Body");
            body.transform.localScale = Vector3.one * (0.94f + seed % 5 * 0.03f);
            var col = root.AddComponent<CapsuleCollider>(); col.center = new Vector3(0, 1, 0); col.height = 2; col.radius = 0.35f;
            return root;
        }
    }
}
