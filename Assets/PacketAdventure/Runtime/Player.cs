using UnityEngine;
using UnityEngine.InputSystem;

namespace PacketAdventure.Game
{
    /// <summary>ロボットの移動。WASD・ダッシュ・ジャンプ（強化で2段ジャンプ）。</summary>
    [RequireComponent(typeof(CharacterController))]
    public sealed class PlayerController : MonoBehaviour
    {
        public RobotModel Model;
        public CameraController Cam;
        public int MoveLevel;
        public bool Frozen;
        public Vector2 AutoMove;      // 自動撮影用
        private CharacterController body;
        private Vector3 velocity;
        private float fall, coyote;
        private bool second, wasGrounded = true;

        private void Awake()
        {
            body = GetComponent<CharacterController>();
            body.radius = 0.42f; body.height = 1.45f; body.center = new Vector3(0, 0.76f, 0); body.stepOffset = 0.35f; body.slopeLimit = 50; body.skinWidth = 0.04f;
        }

        public void Teleport(Vector3 p) { body.enabled = false; transform.position = p; body.enabled = true; velocity = Vector3.zero; fall = 0; }

        private void Update()
        {
            if (GameManager.I == null || GameManager.I.Mode != Mode.City)
            {
                velocity = Vector3.zero;
                if (Model != null) Model.Velocity = Vector3.zero;
                return;
            }
            var kb = Keyboard.current;
            var input = AutoMove; var run = false; var jump = false;
            if (!Frozen && kb != null)
            {
                input += new Vector2((kb.dKey.isPressed ? 1 : 0) - (kb.aKey.isPressed ? 1 : 0), (kb.wKey.isPressed ? 1 : 0) - (kb.sKey.isPressed ? 1 : 0));
                run = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                jump = kb.spaceKey.wasPressedThisFrame;
            }
            input = Vector2.ClampMagnitude(input, 1);
            var yaw = Quaternion.Euler(0, Cam.Yaw, 0);
            var speed = 7.2f * (1 + 0.15f * Mathf.Min(MoveLevel, 2)) * (run ? 1.75f : 1);
            var want = yaw * new Vector3(input.x, 0, input.y) * speed;
            velocity = Vector3.MoveTowards(velocity, want, (body.isGrounded ? 60 : 26) * Time.deltaTime);
            if (want.sqrMagnitude > 0.1f) transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(want), 720 * Time.deltaTime);

            if (body.isGrounded) { coyote = 0.12f; second = MoveLevel >= 3; if (fall < 0) fall = -2; }
            else coyote -= Time.deltaTime;
            var power = MoveLevel >= 2 ? 10.4f : 9.2f;
            if (jump && coyote > 0) { fall = power; coyote = 0; Sfx.Play("jump"); }
            else if (jump && second) { fall = power * 0.9f; second = false; Sfx.Play("jump"); }
            fall -= 21 * Time.deltaTime;
            body.Move((velocity + Vector3.up * fall) * Time.deltaTime);
            var grounded = body.isGrounded;
            if (grounded && !wasGrounded && fall < -6) { Model.Squash(Mathf.Clamp01(-fall / 16)); Sfx.Play("land"); }
            wasGrounded = grounded;
            Model.Velocity = velocity; Model.Grounded = grounded || coyote > 0;
            if (transform.position.y < -14) GameManager.I.Respawn();
        }
    }

    /// <summary>三人称カメラ。マウスで回し、ホイールで距離を変える。V でパケットを追いかける。</summary>
    public sealed class CameraController : MonoBehaviour
    {
        public Transform Target;
        public float Yaw, Pitch = 16, Distance = 7.5f, Sensitivity = 1;
        public bool Frozen, Follow;
        public float? Turn;           // 会話のとき、2人が並んで見える向き
        public Vector3? Focus;        // 追いかける相手（パケット・タイトル画面など）
        private Vector3 pivot; private float dist = 7.5f, blend;

        private void LateUpdate()
        {
            var mouse = Mouse.current; var kb = Keyboard.current;
            if (!Frozen)
            {
                if (mouse != null && (GameManager.MouseLocked || mouse.rightButton.isPressed))
                {
                    var d = mouse.delta.ReadValue();
                    Yaw += d.x * 0.11f * Sensitivity; Pitch -= d.y * 0.09f * Sensitivity;
                }
                if (mouse != null) Distance = Mathf.Clamp(Distance - Mathf.Clamp(mouse.scroll.ReadValue().y, -1, 1) * 0.7f, 3.5f, 16);
                if (kb != null)
                {
                    Yaw += ((kb.rightArrowKey.isPressed ? 1 : 0) - (kb.leftArrowKey.isPressed ? 1 : 0)) * 110 * Time.deltaTime;
                    Pitch -= ((kb.upArrowKey.isPressed ? 1 : 0) - (kb.downArrowKey.isPressed ? 1 : 0)) * 70 * Time.deltaTime;
                }
            }
            if (Turn.HasValue)
            {
                if (!Frozen || Mathf.Abs(Mathf.DeltaAngle(Yaw, Turn.Value)) < 0.5f) Turn = null;
                else Yaw = Mathf.LerpAngle(Yaw, Turn.Value, 1 - Mathf.Exp(-6 * Time.deltaTime));
            }
            Pitch = Mathf.Clamp(Pitch, -18, 72);
            blend = Mathf.MoveTowards(blend, Focus.HasValue ? 1 : 0, Time.deltaTime * 2.5f);
            var goal = Focus ?? Target.position + Vector3.up * 1.35f;
            pivot = (goal - pivot).sqrMagnitude > 2500 ? goal : Vector3.Lerp(pivot, goal, 1 - Mathf.Exp(-(Focus.HasValue ? 9 : 16) * Time.deltaTime));
            var rot = Quaternion.Euler(Mathf.Lerp(Pitch, Mathf.Max(Pitch, 20), blend), Yaw, 0);
            var back = rot * Vector3.back;
            var wantDist = Mathf.Lerp(Distance, Mathf.Max(Distance, 11), blend);
            if (Physics.SphereCast(pivot, 0.25f, back, out var hit, wantDist, ~(1 << 2), QueryTriggerInteraction.Ignore) && hit.transform != Target && !hit.transform.IsChildOf(Target)) wantDist = Mathf.Max(2.2f, hit.distance);
            dist = wantDist < dist ? wantDist : Mathf.Lerp(dist, wantDist, Time.deltaTime * 6);
            transform.SetPositionAndRotation(pivot + back * dist, rot);
        }
        public void Snap() { pivot = Focus ?? Target.position + Vector3.up * 1.35f; dist = Distance; }
    }

    /// <summary>効果音。波形をその場で合成する（音声ファイルは使わない）。</summary>
    public static class Sfx
    {
        private static AudioSource source, music;
        private static readonly System.Collections.Generic.Dictionary<string, AudioClip> clips = new System.Collections.Generic.Dictionary<string, AudioClip>();
        public static float Volume = 0.7f;

        public static void Init(GameObject host) { source = host.AddComponent<AudioSource>(); music = host.AddComponent<AudioSource>(); music.loop = true; music.clip = Ambient(); music.Play(); SetVolume(Volume); }
        public static void SetVolume(float v) { Volume = v; if (source != null) { source.volume = v; music.volume = v * 0.3f; } }

        public static void Play(string name)
        {
            if (source == null) return;
            if (!clips.TryGetValue(name, out var c)) clips[name] = c = Make(name);
            source.PlayOneShot(c);
        }

        private static AudioClip Make(string n)
        {
            switch (n)
            {
                case "jump": return Tone(n, 0.18f, 0.22f, t => 320 + t * 1500, 0.1f);
                case "land": return Tone(n, 0.12f, 0.25f, t => 150 - t * 500, 0);
                case "scan": return Tone(n, 0.8f, 0.2f, t => 500 + Mathf.Sin(t * 22) * 60 + t * 900, 0.2f);
                case "open": return Notes(n, 0.06f, 660, 880);
                case "close": return Notes(n, 0.06f, 700, 520);
                case "click": return Notes(n, 0.05f, 900);
                case "send": return Tone(n, 0.22f, 0.18f, t => 700 + t * 2600, 0.3f);
                case "ok": return Notes(n, 0.09f, 784, 988, 1175);
                case "fail": return Notes(n, 0.14f, 330, 247);
                case "step": return Notes(n, 0.03f, 1250);
                case "get": return Notes(n, 0.07f, 988, 1319, 1568, 1976);
                case "clear": return Notes(n, 0.13f, 523, 659, 784, 1047, 784, 1047, 1319);
                default: return Notes(n, 0.05f, 800);
            }
        }
        private const int Rate = 44100;
        private static AudioClip Tone(string n, float len, float vol, System.Func<float, float> freq, float harmonic)
        {
            var d = new float[(int)(len * Rate)]; float ph = 0;
            for (var i = 0; i < d.Length; i++) { var t = i / (float)Rate; ph += freq(t) / Rate * Mathf.PI * 2; var e = Mathf.Min(1, t * 80) * Mathf.Pow(1 - t / len, 2); d[i] = (Mathf.Sin(ph) + Mathf.Sin(ph * 2) * harmonic) * e * vol; }
            var c = AudioClip.Create(n, d.Length, 1, Rate, false); c.SetData(d, 0); return c;
        }
        private static AudioClip Notes(string n, float step, params float[] f)
        {
            var d = new float[(int)((step * f.Length + 0.35f) * Rate)];
            for (var j = 0; j < f.Length; j++)
                for (var i = 0; i < (int)(0.35f * Rate); i++) { var t = i / (float)Rate; var at = (int)(j * step * Rate) + i; if (at < d.Length) d[at] += (Mathf.Sin(t * f[j] * Mathf.PI * 2) + 0.25f * Mathf.Sin(t * f[j] * Mathf.PI * 4)) * Mathf.Exp(-t * 13) * Mathf.Min(1, t * 300) * 0.16f; }
            var c = AudioClip.Create(n, d.Length, 1, Rate, false); c.SetData(d, 0); return c;
        }
        /// <summary>静かに揺れる和音（4つの和音 × 8秒でひと回り）。</summary>
        private static AudioClip Ambient()
        {
            const int rate = 22050; const float bar = 8;
            var chords = new[] { new[] { 110f, 164.8f, 220f, 261.6f, 329.6f }, new[] { 87.3f, 174.6f, 220f, 261.6f, 349.2f }, new[] { 130.8f, 196f, 246.9f, 329.6f, 392f }, new[] { 98f, 146.8f, 196f, 246.9f, 293.7f } };
            var d = new float[(int)(rate * bar * chords.Length)];
            for (var c = 0; c < chords.Length; c++)
                for (var i = 0; i < (int)(rate * (bar + 2)); i++)
                {
                    var t = i / (float)rate; var env = Mathf.Clamp01(t / 2) * Mathf.Clamp01((bar + 2 - t) / 2); float s = 0;
                    for (var n = 0; n < 5; n++) s += Mathf.Sin(t * chords[c][n] * Mathf.PI * 2 + Mathf.Sin(t * 0.7f + n) * 0.6f) * (n == 0 ? 0.35f : 0.2f);
                    var beat = t % 1f; var note = chords[c][1 + (int)(t * 1f) % 4] * 2; if (t < bar) s += Mathf.Sin(beat * note * Mathf.PI * 2) * Mathf.Exp(-beat * 5) * Mathf.Min(1, beat * 200) * 0.35f;
                    d[((int)(c * bar * rate) + i) % d.Length] += s * env * 0.22f;
                }
            var clip = AudioClip.Create("ambient", d.Length, 1, rate, false); clip.SetData(d, 0); return clip;
        }
    }
}
