using System;
using System.Collections.Generic;
using System.Linq;
using PacketAdventure.Net;
using UnityEngine;

namespace PacketAdventure.Game
{
    /// <summary>
    /// 通信の可視化。NetworkSystem の時計を進め、結果（移動中のフレーム・処理の記録）を3Dで見せるだけで、
    /// ネットワークの処理そのものには関わらない。都市と実験フィールドの両方で使う。
    /// </summary>
    public sealed class ObservationSystem : MonoBehaviour
    {
        /// <summary>等倍のとき、現実の1秒で進むシミュレーション時間（ミリ秒）。</summary>
        public const float MsPerSecond = 15f;
        public NetworkSystem Net { get; private set; }
        public bool Paused { get; private set; }
        public bool Suspended;
        public int SpeedIndex = 1;
        public static readonly float[] Speeds = { 0.5f, 1, 2, 4, 8 };
        public bool Stepping { get; private set; }
        public StepRecord Last { get; private set; }
        public Comm Focus { get; private set; }
        public float Scale = 1f;
        public Vector3 Origin;
        public Func<string, string, bool> SameArea = (a, b) => true;
        public event Action<StepRecord> Recorded;
        public event Action ManualStep;

        private sealed class Cable { public Link Link; public GameObject Go; public List<Vector3> Path; public float[] Len; public string Look; }
        private sealed class Capsule { public GameObject Go; public Renderer Core, Shell; public TrailRenderer Trail; }
        private readonly List<Cable> cables = new List<Cable>();
        private readonly Dictionary<Transit, Capsule> capsules = new Dictionary<Transit, Capsule>();
        private readonly List<Transit> gone = new List<Transit>();
        private readonly Stack<Capsule> pool = new Stack<Capsule>();
        private readonly Dictionary<string, GameObject> radios = new Dictionary<string, GameObject>();
        private readonly List<(GameObject go, Material m, float t, Color c)> pulses = new List<(GameObject, Material, float, Color)>();
        private Mesh capsuleMesh, pulseMesh;
        private bool highlight;

        public void Bind(NetworkSystem net)
        {
            if (Net != null) Net.Stepped -= OnStep;
            Net = net;
            net.Stepped += OnStep;
            var k = new MeshKit();
            k.Lathe(Art.Glow(Color.white), Vector3.zero, 16, P(0, -0.5f), P(0.13f, -0.46f), P(0.22f, -0.34f), P(0.25f, -0.2f), P(0.25f, 0.2f), P(0.22f, 0.34f), P(0.13f, 0.46f), P(0, 0.5f));
            var g = k.Build(transform, "tmp"); capsuleMesh = g.GetComponent<MeshFilter>().sharedMesh; Destroy(g);
            k.Ring(Art.Glow(Color.white), Vector3.zero, 1, 0.05f, 40, 0.5f);
            g = k.Build(transform, "tmp"); pulseMesh = g.GetComponent<MeshFilter>().sharedMesh; Destroy(g);
            Refresh();
        }
        private static Vector2 P(float x, float y) => new Vector2(x, y);

        private void OnStep(StepRecord r)
        {
            if (r.CommId != 0) Focus = Net.Comm(r.CommId) ?? Focus;
            Last = r;
            var node = Net.Node(r.NodeId);
            if (node != null && r.Verdict != Verdict.Info && r.Verdict != Verdict.Discard)
                Pulse(Pos(node.Spec) + Vector3.up * 0.4f * Scale, r.Verdict == Verdict.Drop ? Art.Hex(0xFF3344) : r.Verdict == Verdict.Deliver || r.Verdict == Verdict.Reply ? Art.Hex(0x5BFF9A) : DeviceModels.ColorOf(node.Kind), 3.2f);
            Recorded?.Invoke(r);
        }

        public Vector3 Pos(DeviceSpec d) => Origin + new Vector3(d.x, 0, d.z);

        // ───────── 再生の操作 ─────────
        public void TogglePause() { Paused = !Paused; Stepping = false; }
        public void Resume() { Paused = false; Stepping = false; }
        public void Step() { if (Net.Idle) return; Paused = true; Stepping = true; ManualStep?.Invoke(); }
        public void CycleSpeed(int max) { SpeedIndex = (SpeedIndex + 1) % (max + 1); }
        public void SkipToEnd() { Paused = false; Stepping = false; var guard = 0; while (!Net.Idle && guard++ < 400) Net.Advance(100000); }
        public bool Active => !Net.Idle;

        private void Update()
        {
            if (Net == null || Suspended) return;
            var dt = Mathf.Min(Time.deltaTime, 0.05f) * MsPerSecond;
            if (Stepping) { if (Net.Advance(dt * 1.6f, true) != null || Net.Idle) Stepping = false; }
            else if (!Paused) Net.Advance(Mathf.Min(dt * Speeds[SpeedIndex], ChaseLimit()));
            if (Net.Idle && Paused && !Stepping && Net.InFlight.Count == 0) Paused = false;
            DrawCapsules();
            DrawPulses();
        }

        // ───────── ケーブル ─────────

        private static void DestroyMeshObject(GameObject go)
        {
            if (go == null) return;
            var mf = go.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) Destroy(mf.sharedMesh);
            Destroy(go);
        }

        /// <summary>ケーブルと電波の見た目を、いまの接続状態に合わせる。</summary>
        public void Refresh()
        {
            for (var i = cables.Count - 1; i >= 0; i--)
                if (!Net.Links.Contains(cables[i].Link)) { DestroyMeshObject(cables[i].Go); cables.RemoveAt(i); }
            foreach (var l in Net.Links)
            {
                var c = cables.Find(x => x.Link == l);
                if (c == null) cables.Add(c = new Cable { Link = l });
                Draw(c);
            }
            foreach (var r in radios.Values) DestroyMeshObject(r);
            radios.Clear();
            foreach (var n in Net.Nodes.Values)
            {
                if (n.Kind != DeviceKind.AccessPoint || !n.Spec.power) continue;
                var k = new MeshKit();
                k.Ring(Art.Holo(Art.Hex(0x5BE0FF), 0.5f), Vector3.zero, n.Spec.RadioRange, 0.07f, 72, 0.4f); k.Ring(Art.Holo(Art.Hex(0x5BE0FF), 0.2f), Vector3.zero, n.Spec.RadioRange * 0.66f, 0.05f, 72, 0.4f);
                var g = k.Build(transform, "電波", false);
                g.transform.position = Pos(n.Spec) + Vector3.up * 0.12f;
                radios[n.Id] = g;
            }
        }

        public void Highlight(bool on) { if (highlight == on) return; highlight = on; Refresh(); }

        private void Draw(Cable c)
        {
            var l = c.Link;
            var up = l.Up;
            var a = Pos(l.A.Spec); var b = Pos(l.B.Spec);
            var look = up + "/" + (l.Spec.loss > 0) + "/" + highlight + "/" + a + b;
            if (c.Look == look) return;
            c.Look = look;
            DestroyMeshObject(c.Go);
            c.Path = MakePath(a, b, SameArea(l.A.Id, l.B.Id), l.Spec.wireless);
            c.Len = new float[c.Path.Count];
            for (var i = 1; i < c.Path.Count; i++) c.Len[i] = c.Len[i - 1] + Vector3.Distance(c.Path[i - 1], c.Path[i]);
            if (l.Spec.wireless && !highlight && up) { c.Go = new GameObject("無線"); c.Go.transform.SetParent(transform); return; }
            var color = up ? (l.Spec.loss > 0 ? Art.Hex(0xFFC24D) : Art.Hex(0x3DA9FF)) : Art.Hex(0xFF3344);
            var m = l.Spec.wireless ? Art.Holo(color, 0.5f) : Art.Glow(color, highlight ? 3.4f : up ? 1.1f : 1.8f);
            var k = new MeshKit();
            var r = (highlight ? 0.085f : 0.055f) * Mathf.Max(0.7f, Scale);
            if (up) k.Tube(m, c.Path, r);
            else
            {
                k.Tube(m, Slice(c, 0, 0.4f), r); k.Tube(m, Slice(c, 0.6f, 1), r);
                k.Box(m, At(c, 0.4f), Vector3.one * 0.3f * Scale); k.Box(m, At(c, 0.6f), Vector3.one * 0.3f * Scale);
            }
            c.Go = k.Build(transform, "ケーブル " + l.Spec.id, false);
        }

        private List<Vector3> MakePath(Vector3 a, Vector3 b, bool near, bool wireless)
        {
            var d = b - a; d.y = 0;
            var u = d.normalized;
            var p = new List<Vector3>();
            if (wireless) { for (var i = 0; i <= 12; i++) { var t = i / 12f; p.Add(Vector3.Lerp(a, b, t) + Vector3.up * (Mathf.Lerp(2.2f, 4f, a.x < b.x ? t : 1 - t) + Mathf.Sin(t * Mathf.PI) * 1.2f) * Scale); } return p; }
            if (near)
            {
                var e = 1.9f * Scale;
                p.Add(a + u * e * 0.4f + Vector3.up * 0.9f * Scale); p.Add(a + u * e * 0.95f + Vector3.up * 0.55f * Scale); p.Add(a + u * e * 1.15f + Vector3.up * 0.09f);
                p.Add(b - u * e * 1.15f + Vector3.up * 0.09f); p.Add(b - u * e * 0.95f + Vector3.up * 0.55f * Scale); p.Add(b - u * e * 0.4f + Vector3.up * 0.9f * Scale);
                return p;
            }
            // 地区をまたぐ回線は、空中を渡る光の道
            var h = 7f + d.magnitude * 0.1f;
            for (var i = 0; i <= 28; i++) { var t = i / 28f; p.Add(Vector3.Lerp(a, b, t) + Vector3.up * (4.8f + Mathf.Sin(t * Mathf.PI) * h)); }
            return p;
        }

        private static Vector3 At(Cable c, float t)
        {
            var want = t * c.Len[c.Len.Length - 1];
            for (var i = 1; i < c.Len.Length; i++)
                if (c.Len[i] >= want) return Vector3.Lerp(c.Path[i - 1], c.Path[i], (want - c.Len[i - 1]) / Mathf.Max(1e-4f, c.Len[i] - c.Len[i - 1]));
            return c.Path[c.Path.Count - 1];
        }
        private static List<Vector3> Slice(Cable c, float from, float to)
        {
            var r = new List<Vector3> { At(c, from) };
            for (var i = 0; i < c.Path.Count; i++) { var t = c.Len[i] / c.Len[c.Len.Length - 1]; if (t > from && t < to) r.Add(c.Path[i]); }
            r.Add(At(c, to));
            return r;
        }

        public string CableUnder(Ray ray, float tolerance)
        {
            string best = null; var bd = tolerance;
            foreach (var c in cables)
                for (var t = 0.1f; t < 0.95f; t += 0.05f)
                {
                    var to = At(c, t) - ray.origin;
                    if (Vector3.Dot(to, ray.direction) <= 0) continue;
                    var d = Vector3.Cross(ray.direction, to).magnitude;
                    if (d < bd) { bd = d; best = c.Link.Spec.id; }
                }
            return best;
        }

        // ───────── カプセル ─────────
        public Vector3? PositionOf(Transit t)
        {
            var c = cables.Find(x => x.Link == t.Link);
            if (c == null) return null;
            var p = (float)t.Progress(Net.Now) * (t.Lost ? 0.5f : 1f);
            return At(c, t.From == t.Link.A ? p : 1 - p);
        }

        /// <summary>カメラで追いかけるカプセル。IPパケットを優先する。</summary>
        public Transit Leading
        {
            get
            {
                if (lead != null && lead.Start <= Net.Now && Net.InFlight.Contains(lead)) return lead;
                lead = Net.InFlight.Where(t => t.Start <= Net.Now && (Focus == null || t.Frame.CommId == Focus.Id)).OrderBy(t => t.Frame.Arp != null).ThenBy(t => t.Arrive).FirstOrDefault();
                if (lead == null && Focus != null) lead = Net.InFlight.Where(t => t.Start <= Net.Now).OrderBy(t => t.Frame.Arp != null).ThenBy(t => t.Arrive).FirstOrDefault();
                return lead;
            }
        }
        private Transit lead;
        /// <summary>追跡カメラの使用中。長い回線でもカメラが追いつける速さまで時計を遅くする。</summary>
        public bool Chase;
        private float ChaseLimit()
        {
            var t = Chase ? Leading : null;
            var c = t == null ? null : cables.Find(x => x.Link == t.Link);
            if (c == null || t.Arrive <= t.Start) return float.MaxValue;
            return 24f * Mathf.Min(Time.deltaTime, 0.05f) * (float)(t.Arrive - t.Start) / Mathf.Max(1, c.Len[c.Len.Length - 1]);
        }

        private void DrawCapsules()
        {
            if (capsules.Count == 0 && Net.InFlight.Count == 0) return;
            gone.Clear();
            foreach (var t in capsules.Keys) if (!Net.InFlight.Contains(t)) gone.Add(t);
            for (var i = 0; i < gone.Count; i++)
            {
                var g = gone[i];
                var c = capsules[g];
                capsules.Remove(g);
                if (g.Lost && g.Arrive <= Net.Now + 1) Pulse(c.Go.transform.position, Art.Hex(0xFF3344), 2.4f);
                c.Go.SetActive(false); pool.Push(c);
            }
            foreach (var t in Net.InFlight)
            {
                if (t.Start > Net.Now) continue;
                var at = PositionOf(t);
                if (at == null) continue;
                if (!capsules.TryGetValue(t, out var c))
                {
                    capsules[t] = c = pool.Count > 0 ? pool.Pop() : NewCapsule();
                    var color = Art.Protocol(t.Frame.Protocol);
                    c.Core.sharedMaterial = Art.Glow(color, 3.2f); c.Shell.sharedMaterial = Art.Holo(color, 0.35f);
                    c.Trail.sharedMaterial = Art.Holo(color, 0.55f);
                    c.Go.transform.position = at.Value + Vector3.up * 0.55f * Scale;
                    c.Go.SetActive(true); c.Trail.Clear();
                }
                var p = at.Value + Vector3.up * 0.55f * Scale;
                var d = p - c.Go.transform.position;
                if (d.sqrMagnitude > 1e-6f) c.Go.transform.rotation = Quaternion.LookRotation(d) * Quaternion.Euler(90, 0, 0);
                c.Go.transform.position = p;
            }
        }

        private Capsule NewCapsule()
        {
            var go = new GameObject("パケット");
            go.transform.SetParent(transform);
            GameObject Part(string n, float s) { var g = new GameObject(n); g.transform.SetParent(go.transform, false); g.transform.localScale = Vector3.one * s * Scale; g.AddComponent<MeshFilter>().sharedMesh = capsuleMesh; var r = g.AddComponent<MeshRenderer>(); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; return g; }
            var c = new Capsule { Go = go, Core = Part("Core", 0.85f).GetComponent<Renderer>(), Shell = Part("Shell", 1.5f).GetComponent<Renderer>() };
            c.Trail = go.AddComponent<TrailRenderer>();
            c.Trail.time = 0.55f; c.Trail.startWidth = 0.3f * Scale; c.Trail.endWidth = 0; c.Trail.minVertexDistance = 0.1f; c.Trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return c;
        }

        // ───────── 機器が処理したときの光の輪 ─────────
        public void Pulse(Vector3 at, Color c, float size)
        {
            if (pulses.Count > 40) return;
            var go = new GameObject("Pulse"); go.transform.SetParent(transform); go.transform.position = at; go.transform.localScale = Vector3.one * 0.01f;
            go.AddComponent<MeshFilter>().sharedMesh = pulseMesh;
            var m = Art.NewHolo(c, 0.9f);
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            c.a = size * Scale;
            pulses.Add((go, m, Time.time, c));
        }
        public void ClearPulses() { foreach (var p in pulses) { Destroy(p.go); Destroy(p.m); } pulses.Clear(); }
        private void DrawPulses()
        {
            for (var i = pulses.Count - 1; i >= 0; i--)
            {
                var (go, m, t, c) = pulses[i];
                var a = (Time.time - t) / 0.8f;
                if (a >= 1) { Destroy(go); Destroy(m); pulses.RemoveAt(i); continue; }
                go.transform.localScale = Vector3.one * c.a * (1 - (1 - a) * (1 - a));
                var x = c; x.a = (1 - a) * 0.9f; m.SetColor("_BaseColor", x);
            }
        }

        private void OnDestroy()
        {
            if (Net != null) Net.Stepped -= OnStep;
            ClearPulses();
            if (capsuleMesh != null) Destroy(capsuleMesh);
            if (pulseMesh != null) Destroy(pulseMesh);
        }
    }
}
