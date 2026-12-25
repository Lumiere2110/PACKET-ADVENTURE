using System.Collections.Generic;
using TMPro;
using UnityEngine;

namespace PacketAdventure.Game
{
    /// <summary>材質・色・文字。モデルはすべてコードで組み立てる（外部アセットは使わない）。</summary>
    public static class Art
    {
        private static readonly Dictionary<string, Material> cache = new Dictionary<string, Material>();
        private static Material Base(string name) => Resources.Load<Material>("Materials/" + name);

        public static Color Hex(int rgb) => new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f);

        /// <summary>光を受ける材質。glow は自分で光る強さ。</summary>
        public static Material Lit(Color c, float glow = 0, float smooth = 0.45f, float metal = 0.1f)
        {
            var key = "L" + ColorUtility.ToHtmlStringRGB(c) + glow + "/" + smooth + "/" + metal;
            if (cache.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(Base("Lit")) { name = key };
            m.SetColor("_BaseColor", c); m.SetFloat("_Smoothness", smooth); m.SetFloat("_Metallic", metal);
            m.SetColor("_EmissionColor", c.linear * glow);
            return cache[key] = m;
        }

        /// <summary>光るだけの材質（ネオン管・表示灯）。ブルームでにじむ。</summary>
        public static Material Glow(Color c, float power = 2f)
        {
            var key = "G" + ColorUtility.ToHtmlStringRGB(c) + power;
            if (cache.TryGetValue(key, out var m) && m != null) return m;
            m = new Material(Base("Glow")) { name = key };
            m.SetColor("_BaseColor", Bright(c, power));
            return cache[key] = m;
        }

        /// <summary>半透明に光る材質（ホログラム・電波・ゲート）。</summary>
        public static Material Holo(Color c, float alpha)
        {
            var key = "H" + ColorUtility.ToHtmlStringRGB(c) + alpha;
            if (cache.TryGetValue(key, out var m) && m != null) return m;
            m = NewHolo(c, alpha);
            m.name = key;
            return cache[key] = m;
        }
        public static Material NewHolo(Color c, float alpha)
        {
            var m = new Material(Base("Holo"));
            c.a = alpha;
            m.SetColor("_BaseColor", c);
            return m;
        }
        public static Material NewGlow(Color c, float power) { var m = new Material(Base("Glow")); m.SetColor("_BaseColor", Bright(c, power)); return m; }
        // _BaseColor は sRGB として扱われるので、明るさの倍率もその曲線に合わせる
        public static Color Bright(Color c, float power) { var k = Mathf.Pow(power, 1 / 2.2f); return new Color(c.r * k, c.g * k, c.b * k, 1); }

        /// <summary>窓の明かりが並ぶ、ビルの壁。</summary>
        public static Material Facade(int variant)
        {
            var key = "F" + variant;
            if (cache.TryGetValue(key, out var m) && m != null) return m;
            var rnd = new System.Random(100 + variant);
            const int n = 128, cell = 8;
            var basis = new Texture2D(n, n, TextureFormat.RGBA32, true) { filterMode = FilterMode.Bilinear };
            var light = new Texture2D(n, n, TextureFormat.RGBA32, true) { filterMode = FilterMode.Bilinear };
            var tints = new[] { Hex(0x6FD8FF), Hex(0xFFD9A0), Hex(0xB9A2FF), Hex(0x9BFFD6) };
            var wall = Color.Lerp(Hex(0x20264A), Hex(0x2E2550), (variant % 4) / 3f);
            var on = new Color[n / cell, n / cell];
            for (var y = 0; y < n / cell; y++)
            {
                var row = rnd.NextDouble();
                for (var x = 0; x < n / cell; x++)
                    on[x, y] = rnd.NextDouble() < (row < 0.25 ? 0.75 : 0.22) ? tints[(variant + (rnd.NextDouble() < 0.2 ? 1 : 0)) % tints.Length] * (0.45f + 0.55f * (float)rnd.NextDouble()) : Color.black;
            }
            for (var y = 0; y < n; y++)
                for (var x = 0; x < n; x++)
                {
                    int cx = x % cell, cy = y % cell;
                    var window = cx >= 1 && cx <= 6 && cy >= 2 && cy <= 5;
                    basis.SetPixel(x, y, window ? wall * 0.55f : wall * (cy == 0 ? 1.5f : 1f));
                    light.SetPixel(x, y, window ? on[x / cell, y / cell] : Color.black);
                }
            basis.Apply(); light.Apply();
            m = new Material(Base("Lit")) { name = key };
            m.SetTexture("_BaseMap", basis); m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_EmissionMap", light); m.SetColor("_EmissionColor", Color.white * 1.7f);
            m.SetFloat("_Smoothness", 0.6f); m.SetFloat("_Metallic", 0.2f);
            return cache[key] = m;
        }

        private static Font font;
        public static Font Font => font != null ? font : font = Resources.Load<Font>("Fonts/NotoSansJP-Regular");
        private static TMP_FontAsset tmp;
        private static TMP_FontAsset Tmp
        {
            get
            {
                if (tmp != null) return tmp;
                tmp = TMP_FontAsset.CreateFontAsset(Font);
                tmp.name = "PA_World";
                tmp.fallbackFontAssetTable = new List<TMP_FontAsset>();
                return tmp;
            }
        }

        /// <summary>空間に置く文字。height はおよその文字の高さ（m）。</summary>
        public static TextMeshPro Text(Transform parent, string text, Vector3 pos, float height, Color color, float glow = 1f)
        {
            var go = new GameObject("Text " + text);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var t = go.AddComponent<TextMeshPro>();
            t.font = Tmp; t.text = text; t.fontSize = height * 10f; t.alignment = TextAlignmentOptions.Center;
            t.textWrappingMode = TextWrappingModes.NoWrap;
            t.color = color * glow;
            t.rectTransform.sizeDelta = new Vector2(40, 4);
            return t;
        }

        /// <summary>プロトコルごとのカプセルの色。</summary>
        public static Color Protocol(string p)
        {
            switch (p)
            {
                case "ARP": return Hex(0xFFD23D);
                case "ICMP": return Hex(0xE8F2FF);
                case "TCP": return Hex(0x3DA5FF);
                case "UDP": return Hex(0x3DFF8B);
                case "DNS": return Hex(0xC77DFF);
                case "DHCP": return Hex(0xFF9F40);
                case "HTTP": return Hex(0x40E8FF);
                case "HTTPS": return Hex(0xFF6FB5);
                default: return Color.white;
            }
        }
    }

    /// <summary>材質ごとに面をためて、最後に1つのメッシュへまとめる。</summary>
    public sealed class MeshKit
    {
        private sealed class Buf { public readonly List<Vector3> V = new List<Vector3>(), N = new List<Vector3>(); public readonly List<Vector2> U = new List<Vector2>(); public readonly List<int> T = new List<int>(); }
        private readonly Dictionary<Material, Buf> bufs = new Dictionary<Material, Buf>();
        public Matrix4x4 M = Matrix4x4.identity;

        public MeshKit At(Vector3 p, float yaw = 0) { M = Matrix4x4.TRS(p, Quaternion.Euler(0, yaw, 0), Vector3.one); return this; }
        public MeshKit At(Vector3 p, Quaternion q) { M = Matrix4x4.TRS(p, q, Vector3.one); return this; }

        private Buf Get(Material m) { if (!bufs.TryGetValue(m, out var b)) bufs[m] = b = new Buf(); return b; }

        /// <summary>凸な平面。outward の向きが表になるように並べる。</summary>
        public void Face(Material m, Vector3 outward, params Vector3[] p)
        {
            var b = Get(m);
            var n = Vector3.Cross(p[1] - p[0], p[2] - p[0]).normalized;
            var flip = Vector3.Dot(n, outward) < 0;
            if (flip) n = -n;
            var wn = M.MultiplyVector(n).normalized;
            var start = b.V.Count;
            // 面の座標をそのままUVにする（1m＝1）。ビルの窓の大きさがどのビルでもそろう
            var right = Mathf.Abs(n.y) > 0.7f ? Vector3.right : Vector3.Cross(Vector3.up, n).normalized;
            var up = Vector3.Cross(n, right);
            foreach (var v in p) { b.V.Add(M.MultiplyPoint3x4(v)); b.N.Add(wn); b.U.Add(new Vector2(Vector3.Dot(v, right), Vector3.Dot(v, up)) / 16f); }
            for (var i = 1; i < p.Length - 1; i++) { b.T.Add(start); b.T.Add(start + (flip ? i + 1 : i)); b.T.Add(start + (flip ? i : i + 1)); }
        }

        /// <summary>角を面取りした箱。</summary>
        public MeshKit Box(Material m, Vector3 c, Vector3 size, float bevel = 0.06f)
        {
            var h = size / 2;
            bevel = Mathf.Min(bevel, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.9f);
            var q = h - Vector3.one * bevel;
            for (var axis = 0; axis < 3; axis++)
                for (var s = -1; s <= 1; s += 2)
                {
                    int u = (axis + 1) % 3, w = (axis + 2) % 3;
                    Vector3 P(int a, int b) { var v = Vector3.zero; v[axis] = s * h[axis]; v[u] = a * q[u]; v[w] = b * q[w]; return c + v; }
                    var o = Vector3.zero; o[axis] = s;
                    Face(m, o, P(-1, -1), P(1, -1), P(1, 1), P(-1, 1));
                }
            if (bevel <= 0.001f) return this;
            for (var axis = 0; axis < 3; axis++)          // 12本の辺
                for (var s = -1; s <= 1; s += 2)
                    for (var t = -1; t <= 1; t += 2)
                    {
                        int u = (axis + 1) % 3, w = (axis + 2) % 3;
                        Vector3 P(int e, bool first) { var v = Vector3.zero; v[axis] = e * q[axis]; v[u] = s * (first ? h[u] : q[u]); v[w] = t * (first ? q[w] : h[w]); return c + v; }
                        var o = Vector3.zero; o[u] = s; o[w] = t;
                        Face(m, o, P(-1, true), P(1, true), P(1, false), P(-1, false));
                    }
            for (var i = 0; i < 8; i++)                    // 8つの角
            {
                var s = new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1);
                Vector3 P(int axis) { var v = Vector3.Scale(s, q); v[axis] = s[axis] * h[axis]; return c + v; }
                Face(m, s, P(0), P(1), P(2));
            }
            return this;
        }

        /// <summary>縦の輪郭（x＝半径、y＝高さ）を回して作る、なめらかな立体。</summary>
        public MeshKit Lathe(Material m, Vector3 c, int seg, params Vector2[] profile)
        {
            var b = Get(m);
            for (var k = 0; k < profile.Length - 1; k++)
            {
                Vector2 a = profile[k], d = profile[k + 1];
                Vector2 Nor(int i, Vector2 self)
                {
                    // 隣の線分との角度が小さければ、法線をなめらかにつなぐ
                    if (i < 0 || i >= profile.Length - 1) return self;
                    var e = profile[i + 1] - profile[i];
                    var o = new Vector2(e.y, -e.x).normalized;
                    return Vector2.Angle(o, self) < 50 ? (o + self).normalized : self;
                }
                var n0 = new Vector2(d.y - a.y, -(d.x - a.x)).normalized;
                Vector2 na = Nor(k - 1, n0), nd = Nor(k + 1, n0);
                var start = b.V.Count;
                for (var i = 0; i <= seg; i++)
                {
                    var t = i * Mathf.PI * 2 / seg;
                    float x = Mathf.Cos(t), z = Mathf.Sin(t);
                    b.V.Add(M.MultiplyPoint3x4(c + new Vector3(a.x * x, a.y, a.x * z))); b.N.Add(M.MultiplyVector(new Vector3(na.x * x, na.y, na.x * z)).normalized); b.U.Add(new Vector2((float)i / seg, 0));
                    b.V.Add(M.MultiplyPoint3x4(c + new Vector3(d.x * x, d.y, d.x * z))); b.N.Add(M.MultiplyVector(new Vector3(nd.x * x, nd.y, nd.x * z)).normalized); b.U.Add(new Vector2((float)i / seg, 1));
                }
                for (var i = 0; i < seg; i++)
                {
                    var o = start + i * 2;
                    b.T.Add(o); b.T.Add(o + 1); b.T.Add(o + 2); b.T.Add(o + 2); b.T.Add(o + 1); b.T.Add(o + 3);
                }
            }
            return this;
        }

        private static Vector2 V(float x, float y) => new Vector2(x, y);
        /// <summary>Lathe の輪郭をなめらかにつなぐ。</summary>
        public static Vector2[] Smooth(params Vector2[] p)
        {
            var r = new List<Vector2>();
            for (var i = 0; i < p.Length - 1; i++)
            {
                Vector2 a = i > 0 ? p[i - 1] : new Vector2(-p[1].x, p[1].y), b = p[i], c = p[i + 1], d = i + 2 < p.Length ? p[i + 2] : new Vector2(-p[i].x, p[i].y);
                for (var j = 0; j < 5; j++) { var t = j / 5f; var v = 0.5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t * t * t); r.Add(new Vector2(Mathf.Max(0, v.x), v.y)); }
            }
            r.Add(p[p.Length - 1]);
            return r.ToArray();
        }
        public MeshKit Cyl(Material m, Vector3 bottom, float r, float h, float rTop = -1, int seg = 24)
        {
            if (rTop < 0) rTop = r;
            var e = Mathf.Min(0.06f, Mathf.Min(r, h) * 0.3f);
            return Lathe(m, bottom, seg, V(0, 0), V(r - e, 0), V(r, e), V(rTop, h - e), V(Mathf.Max(0, rTop - e), h), V(0, h));
        }
        public MeshKit Ball(Material m, Vector3 c, float r, float squash = 1, int seg = 24)
        {
            var p = new Vector2[13];
            for (var i = 0; i < 13; i++) { var t = -Mathf.PI / 2 + Mathf.PI * i / 12; p[i] = V(Mathf.Max(0, Mathf.Cos(t) * r), Mathf.Sin(t) * r * squash); }
            return Lathe(m, c, seg, p);
        }
        public MeshKit Ring(Material m, Vector3 c, float r, float thick, int seg = 40, float flat = 1)
        {
            var p = new Vector2[9];
            for (var i = 0; i < 9; i++) { var t = Mathf.PI * 2 * i / 8 - Mathf.PI / 2; p[i] = V(r + Mathf.Cos(t) * thick, Mathf.Sin(t) * thick * flat); }
            return Lathe(m, c, seg, p);
        }

        /// <summary>折れ線に沿った帯（床のケーブルや空中の光の道）。</summary>
        public MeshKit Tube(Material m, IList<Vector3> path, float r)
        {
            for (var i = 0; i < path.Count - 1; i++)
            {
                var d = path[i + 1] - path[i];
                if (d.sqrMagnitude < 1e-5f) continue;
                var q = Quaternion.LookRotation(d);
                Vector3 x = q * Vector3.right * r, y = q * Vector3.up * r, a = path[i], b = path[i + 1];
                Face(m, y, a - x + y, a + x + y, b + x + y, b - x + y); Face(m, -y, a - x - y, a + x - y, b + x - y, b - x - y);
                Face(m, x, a + x - y, a + x + y, b + x + y, b + x - y); Face(m, -x, a - x - y, a - x + y, b - x + y, b - x - y);
            }
            return this;
        }

        public GameObject Build(Transform parent, string name, bool shadows = true)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var mesh = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            var v = new List<Vector3>(); var n = new List<Vector3>(); var u = new List<Vector2>();
            var mats = new List<Material>(); var subs = new List<List<int>>();
            foreach (var kv in bufs)
            {
                var o = v.Count;
                v.AddRange(kv.Value.V); n.AddRange(kv.Value.N); u.AddRange(kv.Value.U);
                subs.Add(kv.Value.T.ConvertAll(t => t + o));
                mats.Add(kv.Key);
            }
            mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, u);
            mesh.subMeshCount = subs.Count;
            for (var i = 0; i < subs.Count; i++) mesh.SetTriangles(subs[i], i);
            mesh.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterials = mats.ToArray();
            r.shadowCastingMode = shadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            bufs.Clear();
            M = Matrix4x4.identity;
            return go;
        }
    }

    /// <summary>カメラと主人公の間に入った葉や住民を隠す。</summary>
    public sealed class HideNear : MonoBehaviour
    {
        public static Transform Player; public float Room = 3.2f, Height; private Renderer[] all;
        private void Start() => all = GetComponentsInChildren<Renderer>();
        private void LateUpdate()
        {
            var cam = Camera.main; if (cam == null || Player == null) return;
            Vector3 a = cam.transform.position, v = Player.position + Vector3.up - a, p = transform.position + Vector3.up * Height - a;
            var t = v.sqrMagnitude > 900 ? 0 : Mathf.Clamp01(Vector3.Dot(p, v) / Mathf.Max(0.01f, v.sqrMagnitude));
            var show = (p - v * t).sqrMagnitude > (t < 0.9f ? Room : 0.5f);
            foreach (var r in all) if (r != null && r.enabled != show) r.enabled = show;
        }
    }

    /// <summary>近くに来た主人公のほうを向く。</summary>
    public sealed class FacePlayer : MonoBehaviour
    {
        private void Update()
        {
            if (HideNear.Player == null) return;
            var d = HideNear.Player.position - transform.position; d.y = 0;
            var want = d.sqrMagnitude < 64 && d.sqrMagnitude > 0.1f ? Quaternion.LookRotation(d) : Quaternion.Euler(0, 180, 0);
            transform.rotation = Quaternion.Slerp(transform.rotation, want, Time.deltaTime * 5);
        }
    }

    /// <summary>ゆっくり回る・上下に揺れる飾り。</summary>
    public sealed class Spin : MonoBehaviour
    {
        public Vector3 Speed; public float Bob; private Vector3 home; private float seed;
        private void Start() { home = transform.localPosition; seed = home.x * 0.7f + home.z; }
        private void Update()
        {
            transform.Rotate(Speed * Time.deltaTime, Space.Self);
            if (Bob > 0) transform.localPosition = home + Vector3.up * Mathf.Sin(Time.time * 1.6f + seed) * Bob;
        }
    }

    /// <summary>いつもカメラの方を向く（実験・構築モードの名札）。Lift だけ画面の上へずらし、機体に重ねない。</summary>
    public sealed class Billboard : MonoBehaviour
    {
        public float Lift; private Vector3 home;
        private void Awake() => home = transform.localPosition;
        private void LateUpdate()
        {
            var cam = Camera.main;
            if (cam == null) return;
            transform.rotation = cam.transform.rotation;
            transform.position = transform.parent.TransformPoint(home) + cam.transform.up * Lift;
        }
    }
}
