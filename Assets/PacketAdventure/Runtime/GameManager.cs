using System;
using System.Collections.Generic;
using System.Linq;
using PacketAdventure.Content;
using PacketAdventure.Net;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace PacketAdventure.Game
{
    /// <summary>セーブとロード（SaveSystem）。PC版はファイル、Web版はブラウザの保存領域。</summary>
    public static class SaveSystem
    {
        public static bool Disabled;      // 自動撮影のとき、遊んでいる人のセーブに触らない
        private const string Key = "packet-adventure-save";
        private static string Path => System.IO.Path.Combine(Application.persistentDataPath, "save.json");
        private static bool Web => Application.platform == RuntimePlatform.WebGLPlayer;

        public static bool Exists => !Disabled && (Web ? PlayerPrefs.HasKey(Key) : System.IO.File.Exists(Path));

        public static void Save(Progress p)
        {
            if (Disabled) return;
            try
            {
                var json = JsonUtility.ToJson(p);
                if (Web) { PlayerPrefs.SetString(Key, json); PlayerPrefs.Save(); return; }
                System.IO.Directory.CreateDirectory(Application.persistentDataPath);
                var tmp = Path + ".tmp";
                System.IO.File.WriteAllText(tmp, json);
                if (System.IO.File.Exists(Path)) System.IO.File.Replace(tmp, Path, Path + ".bak"); else System.IO.File.Move(tmp, Path);
            }
            catch (Exception e) { Debug.LogWarning("[PA] セーブに失敗: " + e.Message); }
        }

        public static Progress Load()
        {
            if (!Exists) return null;
            foreach (var text in Web ? new Func<string>[] { () => PlayerPrefs.GetString(Key) } : new Func<string>[] { () => System.IO.File.ReadAllText(Path), () => System.IO.File.ReadAllText(Path + ".bak") })
                try { var p = JsonUtility.FromJson<Progress>(text()); if (p != null && p.version > 0) return p; }
                catch (Exception e) { Debug.LogWarning("[PA] セーブを読めない: " + e.Message); }
            return null;
        }
    }

    public enum Mode { Title, City, Bench }

    /// <summary>ゲーム全体の進行。各システムを作ってつなぐ。</summary>
    public sealed class GameManager : MonoBehaviour
    {
        public static GameManager I { get; private set; }
        public Mode Mode { get; private set; } = Mode.Title;
        public Progress Progress = new Progress();
        public MissionSystem Missions { get; private set; }
        public NetworkSystem CityNet { get; private set; }
        public ObservationSystem CityObs { get; private set; }
        public Workbench Bench { get; private set; }
        public CityBuilder City { get; private set; }
        public PlayerController Player { get; private set; }
        public CameraController Cam { get; private set; }
        public Camera Camera { get; private set; }
        public Ui Ui { get; private set; }
        public Interactable Near { get; private set; }
        public bool PacketCam;
        public float ScanUntil { get; private set; }
        public readonly List<Interactable> Scanned = new List<Interactable>();
        public string Area { get; private set; } = "";
        private float autosave; private RobotModel robot; private GameObject scanRing; private float scanAge = 9;
        private bool wantLock;

        public ObservationSystem Obs => Mode == Mode.Bench ? Bench.Obs : CityObs;
        public NetworkSystem Net => Obs.Net;
        public int MaxSpeed => Mathf.Min(4, 2 + Progress.comm);
        public int MemoryLimit => Progress.memory == 0 ? 10 : Progress.memory * 20;
        public float ScanRange => new[] { 26f, 40f, 60f, 110f }[Mathf.Clamp(Progress.scan, 0, 3)];
        public bool Touching => Ui.ModalOpen || Mode != Mode.City;

        private void Awake()
        {
            I = this;
            Application.targetFrameRate = -1;
            var args = Environment.GetCommandLineArgs();
            var shot = Array.IndexOf(args, "-pa-autoshot");
            Auto = shot >= 0; if (Auto) SaveSystem.Disabled = true;
            Environment_();
            CityNet = new NetworkSystem(PacketAdventure.Content.City.Healthy());
            City = new GameObject("City").AddComponent<CityBuilder>(); City.Build(CityNet.Spec);
            CityObs = new GameObject("CityObservation").AddComponent<ObservationSystem>();
            CityObs.SameArea = (a, b) => CityNet.Node(a)?.Spec.area == CityNet.Node(b)?.Spec.area;
            CityObs.Bind(CityNet);
            var p = new GameObject("Player") { layer = 2 }; p.AddComponent<CharacterController>();
            Player = p.AddComponent<PlayerController>(); Cam.Target = p.transform; HideNear.Player = p.transform; Player.Cam = Cam;
            robot = RobotModel.Create(p.transform); Player.Model = robot;
            Bench = new GameObject("Workbench").AddComponent<Workbench>(); Bench.Init(Camera);
            Ui = new GameObject("UI").AddComponent<Ui>(); Ui.Init(this); gameObject.AddComponent<LabelDirector>();
            Sfx.Init(gameObject);
            foreach (var o in new[] { CityObs, Bench.Obs })
            {
                o.Recorded += r => { if (o == Obs) { Ui.OnRecord(r); if (o.Stepping || o.Paused) Sfx.Play("step"); } };
                o.ManualStep += () => { if (Mode == Mode.City) { Missions.Context.ManualSteps++; pendingEvaluate = true; } };
            }
            Adopt(SaveSystem.Load() ?? new Progress());
            GoTitle();
            if (shot >= 0) gameObject.AddComponent<AutoShot>().Folder = args[shot + 1];
        }

        private void Environment_()
        {
            var cam = new GameObject("Camera") { tag = "MainCamera" };
            Camera = cam.AddComponent<Camera>(); cam.AddComponent<AudioListener>();
            Camera.fieldOfView = 58; Camera.farClipPlane = 700; Camera.nearClipPlane = 0.15f; Camera.allowHDR = true;
            var data = cam.AddComponent<UniversalAdditionalCameraData>(); data.renderPostProcessing = true; data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            Cam = cam.AddComponent<CameraController>();
            var v = new GameObject("Volume").AddComponent<Volume>(); v.isGlobal = true; v.sharedProfile = Resources.Load<VolumeProfile>("PA_Volume");
            var sun = new GameObject("Moon").AddComponent<Light>(); sun.type = LightType.Directional; sun.color = Art.Hex(0xC4CCFF); sun.intensity = 1.35f; sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.72f;
            sun.transform.rotation = Quaternion.Euler(48, -38, 0);
            RenderSettings.skybox = Resources.Load<Material>("Materials/Sky"); RenderSettings.sun = sun;
            RenderSettings.ambientMode = AmbientMode.Trilight; RenderSettings.ambientSkyColor = Art.Hex(0x6A74B8); RenderSettings.ambientEquatorColor = Art.Hex(0x6B5590); RenderSettings.ambientGroundColor = Art.Hex(0x2A2C50);
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogColor = Art.Hex(0x4A3A74); RenderSettings.fogDensity = 0.0042f;
            DynamicGI.UpdateEnvironment();
        }

        // ───────── モード ─────────

        private void Adopt(Progress p)
        {
            Progress = p;
            PacketCam = false; pendingEvaluate = false; ClearScan();
            CityObs.Resume(); CityObs.ClearPulses(); CityObs.SpeedIndex = 1;
            if (p.city.devices.Count > 0) CityNet.Load(p.city);
            Missions = new MissionSystem(p, CityNet);
            if (p.city.devices.Count == 0) Missions.RestoreCity();
            else if (Missions.Active != null) Missions.Active.OnStart(CityNet);
            Missions.StepCleared += (m, o) => { Sfx.Play("ok"); Ui.Toast("目標クリア：" + o.Text, "good"); };
            Missions.Completed += OnMissionDone;
            Missions.Changed += () => { CityObs.Refresh(); RefreshGates(); Save(); };
            Cam.Sensitivity = p.sensitivity; Sfx.SetVolume(p.volume);
            Player.MoveLevel = p.move;
            foreach (var kv in City.Data) kv.Value.gameObject.SetActive(!p.fragments.Contains(kv.Key));
            Dress(); RefreshGates(); CityObs.Refresh();
            CityNet.CommFinished -= OnCityComm; CityNet.CommFinished += OnCityComm;
            Bench.Net.CommFinished -= OnBenchComm; Bench.Net.CommFinished += OnBenchComm;
            if (p.hasPosition) { Player.Teleport(new Vector3(p.x, p.y + 0.1f, p.z)); } else Respawn();
        }

        public void GoTitle()
        {
            Mode = Mode.Title; Ui.CloseModal(); Bench.Show(false); Cam.enabled = false;
            CityObs.Suspended = true; Player.Frozen = true; lockedFor = 0; PacketCam = false; ClearScan(); Lock(false);
            Ui.ShowTitle();
            Save();
        }
        public void NewGame() { var keep = Progress; DevicePanel.ResetMemory(); Ui.ResetState(); Adopt(new Progress { volume = keep.volume, sensitivity = keep.sensitivity, build = keep.build }); StartCity(); Ui.Welcome(); }
        public void StartCity()
        {
            Mode = Mode.City; Bench.Show(false); Cam.enabled = true; Cam.Snap(); CityObs.Suspended = false; lockedFor = 0;
            Ui.ClearToasts(); Ui.HideTitle(); Ui.CloseModal();
            Camera.fieldOfView = 58; Area = "";
            Lock(true);
        }
        public void StartBench(bool build, Presets.Preset preset = null)
        {
            Mode = Mode.Bench; Cam.enabled = false; CityObs.Suspended = true; Player.Frozen = true; lockedFor = 0;
            Ui.ClearToasts(); Ui.HideTitle(); Ui.CloseModal(); PacketCam = false; ClearScan();
            Lock(false);
            Bench.Open(build ? Progress.build : (preset ?? Presets.All[0]).Make(), build, preset ?? (build ? null : Presets.All[0]));
            Bench.Show(true); Ui.ShowBench(); Bench.View();
        }

        /// <summary>自動確認（-pa-autoshot）で動いている。</summary>
        public bool Auto { get; private set; }
        private float lockedFor;
#if UNITY_WEBGL && !UNITY_EDITOR
        [System.Runtime.InteropServices.DllImport("__Internal")] private static extern int PA_IsPointerLocked();
        public static bool MouseLocked => PA_IsPointerLocked() == 1;
#else
        public static bool MouseLocked => Cursor.lockState == CursorLockMode.Locked;
#endif
        public void Lock(bool on)
        {
            wantLock = on;
            if (Auto) return; // 自動確認では、人のマウスをつかまない
            if (on && !MouseLocked) Cursor.lockState = CursorLockMode.None; // ブラウザで外れたあとは、いったん戻さないと固定し直されない
            Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None; Cursor.visible = !on;
        }

        public void Save()
        {
            if (Mode == Mode.City) { var t = Player.transform.position; Progress.x = t.x; Progress.y = t.y; Progress.z = t.z; Progress.hasPosition = true; }
            Progress.city = CityNet.Spec;
            SaveSystem.Save(Progress);
        }

        public void Respawn()
        {
            var a = PacketAdventure.Content.City.Areas.Where(x => Progress.areas.Contains(x.Id)).OrderBy(x => (CityBuilder.Center(x.Id) - Player.transform.position).sqrMagnitude).First().Id;
            if (!Progress.hasPosition) a = "plaza";
            Warp(a);
        }
        public void Warp(string area)
        {
            var offset = area == "manage" ? new Vector3(-4.5f, 0.3f, -10.5f) : area == "external" ? new Vector3(0, 0.3f, -14.5f) : new Vector3(0, 0.3f, -11);
            Player.Teleport(CityBuilder.Center(area) + offset);
            Player.transform.rotation = Quaternion.identity; Cam.Yaw = 0; Cam.Pitch = 14; Cam.Snap();
        }

        public void Dress()
        {
            var part = RobotPart.All.FirstOrDefault(r => r.Id == Progress.color) ?? RobotPart.All[0];
            robot.Dress(Art.Hex(part.Color), Progress.top);
        }

        private void RefreshGates()
        {
            foreach (var g in City.Gates)
            {
                var locked = new[] { g.A, g.B }.FirstOrDefault(x => !Progress.areas.Contains(x));
                var m = locked == null ? null : PacketAdventure.Content.Missions.All.First(x => x.Unlock == locked);
                g.Set(locked == null, locked == null
                    ? PacketAdventure.Content.City.Area(g.A).Name + " ⇔ " + PacketAdventure.Content.City.Area(g.B).Name
                    : PacketAdventure.Content.City.Area(locked).Name + "：閉鎖中\n「" + m.Title + "」の達成で開通");
            }
        }

        // ───────── 出来事 ─────────

        private void OnCityComm(Comm c) { if (Mode == Mode.City) OnComm(c); }
        private void OnBenchComm(Comm c) { if (Mode == Mode.Bench) OnComm(c); }
        private void OnComm(Comm c)
        {
            Ui.OnCommFinished(c);
            Sfx.Play(c.Ok ? "ok" : "fail");
            if (Mode != Mode.City) return;
            Missions.Context.Comms.Add(c);
            pendingEvaluate = true;   // 次のフレームで判定（通信処理の途中で都市を組み直さないため）
        }
        private bool pendingEvaluate;
        public void Answered() { Missions.Context.Answered = true; pendingEvaluate = true; }

        private void OnMissionDone(Mission m)
        {
            Sfx.Play("clear");
            foreach (var r in RobotPart.Refresh(Progress)) Ui.Toast("外見パーツを獲得：" + r.Name, "gold");
            Ui.MissionClear(m);
        }

        /// <summary>設定・配線が変わったとき。</summary>
        public void NetworkChanged(bool topology = true)
        {
            if (topology) Net.Rebuild(); else Net.ConfigChanged();
            Obs.Refresh();
            if (Mode == Mode.City) { Missions.Evaluate(); Save(); } else Bench.Changed();
        }

        public void See(string id, string tab = null)
        {
            if (Mode != Mode.City) return;
            Missions.Context.Seen.Add(id); if (tab != null) Missions.Context.Seen.Add(id + ":" + tab);
            if (!Progress.seen.Contains(id)) { Progress.seen.Add(id); var node = CityNet.Node(id); if (node != null) Learn(Pedia.ForKind(node.Kind)); }
            pendingEvaluate = true;
        }

        public void Learn(string id)
        {
            var e = Pedia.Find(id);
            if (e == null || Progress.pedia.Contains(id)) return;
            Progress.pedia.Add(id);
            Ui.Toast("図鑑に登録：" + e.Name, "info");
        }

        public void OpenDevice(string id) { Sfx.Play("open"); Ui.OpenDevice(id); See(id); }

        public Comm Run(string kind, string from, string target, int count)
        {
            var n = Net; var d = n.Node(from);
            if (!n.Idle && Mode == Mode.City) n.ClearTraffic();
            Sfx.Play("send");
            Obs.Resume();
            target = (target ?? "").Trim();
            var c = kind == "ping" ? CommSystem.Ping(n, d, target) : kind == "TCP" ? CommSystem.TcpTransfer(n, d, target, count) : kind == "UDP" ? CommSystem.UdpStream(n, d, target, count)
                : kind == "HTTP" ? CommSystem.Http(n, d, target) : kind == "DNS" ? CommSystem.Dns(n, d, target) : kind == "traceroute" ? CommSystem.Traceroute(n, d, target) : CommSystem.Dhcp(n, d);
            if (kind == "DHCP") Obs.Refresh();
            Ui.OnCommStarted(c);
            return c;
        }

        private void Talk(string id)
        {
            var n = Npcs.All.First(x => x.Id == id);
            var t = City.People[id].transform; var d = Player.transform.position - t.position; d.y = 0;
            if (id != "atlas") t.rotation = Quaternion.LookRotation(d);
            var toward = Quaternion.LookRotation(-d).eulerAngles.y; var side = Mathf.DeltaAngle(toward, Cam.Yaw) < 0 ? -50 : 50;
            Cam.Frozen = true; Cam.Turn = toward + side;
            Sfx.Play("open");
            Ui.Talk(n);
        }

        public void Accept(Mission m) { CityObs.Resume(); CityObs.ClearPulses(); PacketCam = false; Ui.HideObserve(); Missions.Start(m); Sfx.Play("get"); Ui.Toast("ミッション開始：" + m.Title, "gold"); }
        public void Abandon() { CityObs.Resume(); CityObs.ClearPulses(); PacketCam = false; Ui.HideObserve(); Missions.Abandon(); }
        public void TogglePacketCam() { PacketCam = !PacketCam; Ui.Toast(PacketCam ? "パケット追跡カメラ：オン" : "パケット追跡カメラ：オフ", "info"); }

        // ───────── 毎フレーム ─────────

        private void Update()
        {
            var kb = Keyboard.current; var mouse = Mouse.current;
            foreach (var pr in CityNet.SeenProtocols) if (Mode == Mode.City && !Progress.pedia.Contains(Pedia.ForProtocol(pr))) { Learn(Pedia.ForProtocol(pr)); break; }
            if (Mode == Mode.Title) { if (kb != null && kb.escapeKey.wasPressedThisFrame && Ui.ModalOpen) Ui.CloseModal(); TitleCamera(); return; }
            Progress.playSeconds += Time.deltaTime;
            var typing = Ui.Typing;
            if (kb != null && !typing) ObservationKeys(kb);
            if (Mode == Mode.Bench)
            {
                Bench.Tick(typing);
                if (kb != null && kb.escapeKey.wasPressedThisFrame) { if (Ui.ModalOpen) Ui.CloseModal(); else if (typing) Ui.BlurInput(); else Ui.OpenMenu("設定"); }
                return;
            }

            // ブラウザは Esc をマウスの解放に使い、ゲームにはキーが届かない。しばらく固定されていたマウスが外れたら Esc とみなす
            var locked = MouseLocked;
            if (Application.platform == RuntimePlatform.WebGLPlayer && wantLock && !locked && lockedFor > 0.3f && !Ui.ModalOpen) Ui.OpenMenu("設定");
            lockedFor = locked ? lockedFor + Time.unscaledDeltaTime : 0;

            // カーソル：操作画面を開いている間だけ出す
            if (wantLock && !Ui.ModalOpen && !MouseLocked && mouse != null && mouse.leftButton.wasPressedThisFrame && !Ui.PointerOverButton(mouse.position.ReadValue())) Lock(true);
            Player.Frozen = Ui.ModalOpen; Cam.Frozen = Ui.ModalOpen;
            Obs.Chase = PacketCam;
            var lead = PacketCam && Obs.Active ? Obs.Leading : null;
            var at = lead == null ? null : Obs.PositionOf(lead);
            if (at.HasValue) Cam.Focus = at + Vector3.up; else if (!PacketCam || !Obs.Active) Cam.Focus = null;

            FindNear();
            if (kb != null && kb.escapeKey.wasPressedThisFrame) { if (Ui.ModalOpen) Ui.CloseModal(); else Ui.OpenMenu("設定"); }
            else if (kb != null && !typing)
            {
                if (kb.tabKey.wasPressedThisFrame) { if (Ui.ModalOpen) Ui.CloseModal(); else Ui.OpenMenu("ミッション"); }
                else if (!Ui.ModalOpen)
                {
                    if (kb.eKey.wasPressedThisFrame && Near != null) Use(Near);
                    if (kb.fKey.wasPressedThisFrame) Scan();
                    if (kb.qKey.wasPressedThisFrame && Missions.Current?.Quiz != null) Ui.OpenQuiz(Missions.Current.Quiz(Missions.Context));
                }
            }
            if (ScanUntil > 0 && Time.time > ScanUntil) ClearScan();
            if (scanRing != null) { scanAge += Time.deltaTime; var r = scanAge * 55; scanRing.transform.localScale = Vector3.one * r; if (r > ScanRange) DestroyScanRing(); }

            if (pendingEvaluate) { pendingEvaluate = false; Missions.Evaluate(); }
            autosave += Time.deltaTime; if (autosave > 20) { autosave = 0; Save(); }

            if (!Ui.ModalOpen)
            {
                var here = PacketAdventure.Content.City.Areas.OrderBy(a => (CityBuilder.Center(a.Id) - Player.transform.position).sqrMagnitude).First().Id;
                if (here != Area && (CityBuilder.Center(here) - Player.transform.position).magnitude < 40) { Area = here; Ui.EnterArea(PacketAdventure.Content.City.Area(here)); }
            }
        }

        private void ObservationKeys(Keyboard kb)
        {
            if (Ui.ModalOpen) return;
            if (kb.pKey.wasPressedThisFrame && (Obs.Active || Obs.Paused)) Obs.TogglePause();
            if (kb.nKey.wasPressedThisFrame) Obs.Step();
            if (kb.oKey.wasPressedThisFrame) { Obs.CycleSpeed(MaxSpeed); }
            if (kb.lKey.wasPressedThisFrame && Obs.Active) Obs.SkipToEnd();
            if (kb.vKey.wasPressedThisFrame && Mode == Mode.City) TogglePacketCam();
        }

        private void FindNear()
        {
            Near = null;
            if (Ui.ModalOpen) return;
            var p = Player.transform.position; var best = 99f;
            void Try(Interactable i)
            {
                if (!i.gameObject.activeSelf) return;
                var d = i.transform.position - p; if (i.Kind == Target.Device) d.y = 0;
                var m = d.magnitude;
                if (i.Kind == Target.Fragment) { if ((d + Vector3.down * 0.7f).magnitude < i.Radius) Collect(i); return; }
                if (m > i.Radius) return;
                m += Vector3.Angle(Player.transform.forward, new Vector3(d.x, 0, d.z)) / 45f - (i.Kind == Target.Npc ? 0.5f : 0);
                if (m < best) { best = m; Near = i; }
            }
            foreach (var i in City.Devices.Values) Try(i);
            foreach (var i in City.People.Values) Try(i);
            foreach (var i in City.Data.Values) Try(i);
        }

        public void Use(Interactable i) { if (i.Kind == Target.Device) OpenDevice(i.Id); else if (i.Kind == Target.Npc) Talk(i.Id); }

        private void Collect(Interactable i)
        {
            if (Progress.fragments.Contains(i.Id)) return;
            Progress.fragments.Add(i.Id); Progress.chips += 20; i.gameObject.SetActive(false);
            Sfx.Play("get"); CityObs.Pulse(i.transform.position, Art.Hex(0xFFE27A), 3);
            foreach (var r in RobotPart.Refresh(Progress)) Ui.Toast("外見パーツを獲得：" + r.Name, "gold");
            Ui.ShowFragment(Fragments.All.First(f => f.Id == i.Id));
            Save();
        }

        private void DestroyScanRing()
        {
            if (scanRing == null) return;
            var mf = scanRing.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null) Destroy(mf.sharedMesh);
            Destroy(scanRing); scanRing = null;
        }
        private void ClearScan() { ScanUntil = 0; Scanned.Clear(); if (CityObs != null) CityObs.Highlight(false); DestroyScanRing(); }

        public void Scan()
        {
            Sfx.Play("scan");
            Scanned.Clear();
            var p = Player.transform.position;
            foreach (var i in City.Devices.Values.Concat(City.People.Values).Concat(Progress.scan >= 3 ? City.Data.Values : Enumerable.Empty<Interactable>()))
                if (i.gameObject.activeSelf && (i.transform.position - p).magnitude < ScanRange) Scanned.Add(i);
            ScanUntil = Time.time + 9;
            CityObs.Highlight(true);
            Missions.Context.Scans++; pendingEvaluate = true;
            DestroyScanRing();
            var k = new MeshKit(); k.Ring(Art.Holo(Art.Hex(0x6FE8FF), 0.7f), Vector3.zero, 1, 0.012f, 96, 3); scanRing = k.Build(null, "スキャン", false); scanRing.transform.position = p + Vector3.up * 0.4f; scanAge = 0;
        }

        private void TitleCamera()
        {
            var t = Time.time * 3.2f + 200;
            Camera.fieldOfView = 50;
            Camera.transform.position = Quaternion.Euler(0, t, 0) * new Vector3(0, 30, -74);
            Camera.transform.rotation = Quaternion.LookRotation(new Vector3(0, 7, 0) - Camera.transform.position);
        }

        private void OnApplicationFocus(bool on) { if (on && Mode == Mode.City && wantLock && !Ui.ModalOpen) Lock(true); }
        private void OnApplicationQuit() => Save();
        private void OnApplicationPause(bool paused) { if (paused && Missions != null) Save(); }
        /// <summary>操作画面の開閉に合わせてカーソルを切り替える。</summary>
        public void ModalChanged(bool open) { if (Mode == Mode.City) Lock(!open); }
    }
}
