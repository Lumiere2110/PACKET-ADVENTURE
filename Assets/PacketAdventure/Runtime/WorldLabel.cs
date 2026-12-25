using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;

namespace PacketAdventure.Game
{
    /// <summary>空間に浮かぶ文字（地区名・機器名）。いつもカメラを向く。見せるかどうかは LabelDirector が決める。</summary>
    public sealed class WorldLabel : MonoBehaviour
    {
        /// <summary>文字だけを遮る当たり判定の層。人やカメラはぶつからない。</summary>
        public const int BlockLayer = 8;
        public static readonly List<WorldLabel> All = new List<WorldLabel>();
        public float Near, Far = 40; public int Priority;
        internal float Alpha = 0; internal bool Blocked = true, Want; internal float NextCheck, DistSq;
        private static Material basePlate;
        private TextMeshPro[] texts; private Bounds box; private Renderer plate; private Material plateMat; private Color plateColor;

        private void OnEnable() { All.Add(this); NextCheck = Time.unscaledTime + (All.Count % 8) * 0.01f; }
        private void OnDisable() => All.Remove(this);
        private void OnDestroy() { if (plateMat != null) Destroy(plateMat); }

        /// <summary>文字全体を囲む箱（自分の向きで）。</summary>
        internal Bounds Box
        {
            get
            {
                if (texts != null) return box;
                texts = GetComponentsInChildren<TextMeshPro>(true);
                for (var i = 0; i < texts.Length; i++)
                {
                    texts[i].ForceMeshUpdate(true);
                    var b = texts[i].textBounds; if (texts[i].transform != transform) b.center += texts[i].transform.localPosition;
                    if (i == 0) box = b; else box.Encapsulate(b);
                }
                // 後ろに木や窓の明かりがあっても読めるように、暗い下地を敷く
                var q = new GameObject("下地"); q.AddComponent<MeshFilter>().sharedMesh = Quad(); q.transform.SetParent(transform, false);
                box.Expand(new Vector3(box.size.y * 0.35f, box.size.y * 0.22f, 0)); q.transform.localPosition = box.center + Vector3.forward * 0.04f; q.transform.localScale = new Vector3(box.size.x, box.size.y, 1);
                plate = q.AddComponent<MeshRenderer>();
                if (basePlate == null) basePlate = Resources.Load<Material>("Materials/Plate");
                plateMat = new Material(basePlate); plate.sharedMaterial = plateMat;
                plate.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; plateColor = plateMat.GetColor("_BaseColor");
                Paint(0);
                return box;
            }
        }
        private static Mesh quad;
        /// <summary>当たり判定の無い四角形（CreatePrimitive は、ブラウザ版に無い MeshCollider を付けようとしてエラーになる）。</summary>
        private static Mesh Quad()
        {
            if (quad != null) return quad;
            quad = new Mesh { name = "下地", vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(0.5f, -0.5f, 0), new Vector3(-0.5f, 0.5f, 0), new Vector3(0.5f, 0.5f, 0) }, uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one }, triangles = new[] { 0, 3, 1, 3, 0, 2 } };
            quad.RecalculateNormals(); quad.RecalculateBounds(); return quad;
        }
        internal void Paint(float a) { Alpha = a; foreach (var t in texts) { t.alpha = a; t.enabled = a > 0.01f; } plate.enabled = a > 0.01f; var c = plateColor; c.a *= a; plateMat.SetColor("_BaseColor", c); }

        /// <summary>文字を遮る箱を置く。</summary>
        public static void Block(Transform parent, Vector3 center, Vector3 size)
        {
            var g = new GameObject("文字の遮り") { layer = BlockLayer }; g.transform.SetParent(parent, false); g.transform.localPosition = center;
            var c = g.AddComponent<BoxCollider>(); c.size = size; c.isTrigger = true;
        }
    }

    /// <summary>
    /// 浮かぶ文字が、物や他の文字と重ならないようにする。
    /// 一部でも物に隠れる文字、手前の文字や画面の表示に重なる文字、遠すぎて読めない文字は消す。
    /// </summary>
    [DefaultExecutionOrder(100)]
    public sealed class LabelDirector : MonoBehaviour
    {
        private readonly List<Rect> taken = new List<Rect>();
        private readonly List<WorldLabel> order = new List<WorldLabel>();
        private static readonly System.Comparison<WorldLabel> ByOrder = (a, b) =>
        {
            var c = b.Priority.CompareTo(a.Priority);
            return c != 0 ? c : a.DistSq.CompareTo(b.DistSq);
        };

        private void LateUpdate()
        {
            var g = GameManager.I; if (g == null || g.Camera == null || g.Ui == null) return;
            var off = g.Mode == Mode.Bench || (g.Mode == Mode.City && g.Ui.ModalOpen);
            var dt = Time.unscaledDeltaTime;
            if (off)
            {
                for (var i = 0; i < WorldLabel.All.Count; i++)
                {
                    var l = WorldLabel.All[i]; l.Want = false;
                    if (l.Alpha > 0) { var a = Mathf.MoveTowards(l.Alpha, 0, dt * 9); if (a != l.Alpha) l.Paint(a); }
                }
                return;
            }
            var cam = g.Camera; var eye = cam.transform.position; var turn = Quaternion.Euler(0, cam.transform.eulerAngles.y, 0);
            taken.Clear();
            g.Ui.Reserve(taken); if (g.Mode == Mode.City) Person(cam, g.Player.transform.position);
            foreach (var gate in g.City.Gates)
            {
                // 読める距離にあるゲートの看板にも重ねない
                if ((gate.transform.position - eye).sqrMagnitude > 140 * 140) continue;
                Project(cam, gate.transform, new Bounds(new Vector3(0, 6.1f, 0), new Vector3(9.9f, 2.2f, 0)), out var board); if (board.width > 0) taken.Add(board);
            }
            order.Clear();
            for (var i = 0; i < WorldLabel.All.Count; i++)
            {
                var l = WorldLabel.All[i];
                l.DistSq = (l.transform.position - eye).sqrMagnitude;
                order.Add(l);
            }
            order.Sort(ByOrder);
            for (var i = 0; i < order.Count; i++)
            {
                var l = order[i];
                var box = l.Box;
                var inRange = l.DistSq > l.Near * l.Near && l.DistSq < l.Far * l.Far;
                l.transform.rotation = turn;
                Rect r = default;
                var ok = inRange && Project(cam, l.transform, box, out r) && Free(ref r, l.Want);
                if (ok)
                {
                    if (Time.unscaledTime > l.NextCheck) { l.NextCheck = Time.unscaledTime + 0.08f; l.Blocked = Hidden(l.transform, box, eye); }
                    ok = !l.Blocked;
                }
                l.Want = ok;
                if (ok) taken.Add(r);
                var a = Mathf.MoveTowards(l.Alpha, ok ? 1 : 0, dt * (ok ? 4 : 9));
                if (a != l.Alpha) l.Paint(a);
            }
        }

        // 出ている文字は少し余裕を持って残し、境目でちらつかないようにする
        private bool Free(ref Rect r, bool shown)
        {
            var pad = shown ? 0f : 0.008f; var q = new Rect(r.x - pad, r.y - pad, r.width + pad * 2, r.height + pad * 2);
            foreach (var t in taken) if (t.Overlaps(q)) return false;
            return true;
        }

        private void Person(Camera cam, Vector3 at)
        {
            Vector3 a = cam.WorldToViewportPoint(at), b = cam.WorldToViewportPoint(at + Vector3.up * 2.1f); if (a.z < 0.3f || b.z < 0.3f) return;
            var h = Mathf.Abs(b.y - a.y); var w = h * 0.7f / cam.aspect; taken.Add(new Rect(a.x - w / 2, Mathf.Min(a.y, b.y), w, h));
        }

        /// <summary>画面上の範囲（0〜1、左下が原点）。</summary>
        private static bool Project(Camera cam, Transform t, Bounds b, out Rect r)
        {
            Vector2 lo = Vector2.one * 9, hi = Vector2.one * -9; r = default;
            for (var i = 0; i < 4; i++)
            {
                var v = cam.WorldToViewportPoint(t.TransformPoint(b.center + new Vector3((i & 1) == 0 ? -b.extents.x : b.extents.x, (i & 2) == 0 ? -b.extents.y : b.extents.y, 0)));
                if (v.z < 0.5f) return false;
                lo = Vector2.Min(lo, v); hi = Vector2.Max(hi, v);
            }
            r = Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
            return lo.x > 0 && lo.y > 0 && hi.x < 1 && hi.y < 1;   // 画面の端で切れる文字も出さない
        }

        private static bool Hidden(Transform t, Bounds b, Vector3 eye)
        {
            for (var x = -3; x <= 3; x++)
                for (var y = -1; y <= 1; y++)
                {
                    var p = t.TransformPoint(b.center + new Vector3(b.extents.x * 1.04f * x / 3f, b.extents.y * 1.1f * y, 0));
                    var v = p - eye; if (Physics.Raycast(eye, v, v.magnitude, 1 | 1 << WorldLabel.BlockLayer, QueryTriggerInteraction.Collide)) return true;
                }
            return false;
        }
    }
}
