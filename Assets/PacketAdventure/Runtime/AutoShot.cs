using System.Collections;
using System.Linq;
using PacketAdventure.Content;
using PacketAdventure.Net;
using UnityEngine;

namespace PacketAdventure.Game
{
    /// <summary>
    /// 動作確認用：PacketAdventure.exe -pa-autoshot フォルダ で、ゲームを自動で遊びながら画面を保存する。
    /// セーブデータには触らない。最後に result.txt へ結果を書く。
    /// </summary>
    public sealed class AutoShot : MonoBehaviour
    {
        public string Folder;
        private int n; private readonly System.Text.StringBuilder log = new System.Text.StringBuilder(); private bool failed;
        private GameManager G => GameManager.I;

        private void Awake()
        {
            Application.runInBackground = true; AudioListener.volume = 0;
            Application.logMessageReceived += (m, s, t) => { if (t == LogType.Error || t == LogType.Exception || t == LogType.Assert) { failed = true; log.AppendLine("ERROR " + m + "\n" + s); } };
        }
        private IEnumerator Shot(string name, float wait = 0.5f)
        {
            yield return new WaitForSecondsRealtime(wait);
            yield return new WaitForEndOfFrame();
            ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(Folder, (++n).ToString("00") + "-" + name + ".png"));
            yield return null; yield return null;
        }
        private void Check(bool ok, string what) { log.AppendLine((ok ? "OK   " : "FAIL ") + what); if (!ok) failed = true; }
        private void Near(string device, float back = 4f, float yaw = 0)
        {
            var d = G.City.Devices[device].transform; var f = -d.forward;
            G.Player.Teleport(d.position + Quaternion.Euler(0, yaw, 0) * f * back + Vector3.up * 0.3f); var look = d.position - G.Player.transform.position; look.y = 0; G.Player.transform.rotation = Quaternion.LookRotation(look); G.Cam.Yaw = Quaternion.LookRotation(look).eulerAngles.y + 22; G.Cam.Pitch = 13; G.Cam.Snap();
        }

        private IEnumerator Start()
        {
            System.IO.Directory.CreateDirectory(Folder);
            Screen.SetResolution(1600, 900, FullScreenMode.Windowed);
            yield return Shot("title", 3);
            G.NewGame(); yield return Shot("welcome", 1); G.Ui.CloseModal();
            yield return Shot("plaza", 3.8f);
            // 歩く：1秒間前進して、実際に動いたか
            var from = G.Player.transform.position; G.Player.AutoMove = new Vector2(0, 1); yield return Shot("walk", 0.6f); G.Player.AutoMove = Vector2.zero;
            Check((G.Player.transform.position - from).magnitude > 2 && Mathf.Abs(G.Player.transform.position.y) < 0.3f, "歩いて移動できる " + (G.Player.transform.position - from));
            G.Use(G.City.People["rin"]); G.Cam.Distance = 3.6f; yield return Shot("talk", 1); G.Cam.Distance = 7.5f;
            G.Ui.CloseModal();
            // 住民がカメラとの間に入っても、寄りすぎない
            var rin = G.City.People["rin"].transform.position; G.Player.Teleport(rin + new Vector3(-0.4f, 0.1f, 1.8f)); G.Cam.Yaw = 0; G.Cam.Pitch = 14; G.Cam.Snap(); yield return new WaitForSecondsRealtime(1);
            var gap = Vector3.Distance(G.Camera.transform.position, G.Player.transform.position); Check(gap > 6, "住民の前に立ってもカメラが寄らない " + gap.ToString("0.0")); yield return Shot("blocked");
            G.Use(G.City.People["rin"]); yield return Shot("talk-turn", 1.6f); G.Ui.CloseModal();
            // ゲートの看板が梁や奥の文字に重ならない（閉鎖中・両側・近い・遠い）
            foreach (var gate in G.City.Gates.Where(x => x.A == "plaza" || x.B == "plaza"))
            {
                var home = CityBuilder.Center("plaza"); var to = gate.transform.position - home; to.y = 0; var yaw = Quaternion.LookRotation(to).eulerAngles.y;
                G.Player.Teleport(gate.transform.position - to.normalized * 5 + Vector3.up * 0.2f); G.Cam.Yaw = yaw; G.Cam.Pitch = 4; G.Cam.Snap(); yield return Shot("gate-" + gate.A + "-" + gate.B, 1);
            }
            G.Player.Teleport(CityBuilder.Center("plaza") + new Vector3(3, 0.2f, 14)); G.Cam.Yaw = 0; G.Cam.Pitch = 8; G.Cam.Snap(); yield return Shot("gate-far", 1);
            var m1 = Content.Missions.Find("m1"); G.Ui.Offer(m1, m1.Intro.Length - 1); yield return Shot("offer", 0.5f); G.Accept(m1); G.Ui.CloseModal(); yield return Shot("guide-1", 0.5f);
            G.Scan(); yield return Shot("scan", 1.2f); Check(G.Progress.step == 1, "スキャンの目標が進む");
            Near("pc-a"); yield return new WaitForSecondsRealtime(0.6f); Check(G.Near != null && G.Near.Id == "pc-a", "近づくと調べられる：" + G.Near?.Id); yield return Shot("near");
            DevicePanel.Remember("pc-a", "ping", "192.168.1.11"); G.Use(G.City.Devices["pc-a"]); yield return Shot("device");
            G.Ui.CloseModal(); G.Run("ping", "pc-a", "192.168.1.11", 5);
            G.Cam.Yaw = -60; G.Cam.Pitch = 34; G.Cam.Distance = 15; yield return Shot("ping", 1.1f);
            var t = 0f; while (G.CityObs.Active && t < 40) { t += Time.unscaledDeltaTime; yield return null; }
            yield return null; yield return null; Check(G.Progress.step == 3, "ping の目標が進む step=" + G.Progress.step);
            G.OpenDevice("sw1"); yield return null; G.Ui.CloseModal(); G.See("sw1", "mac"); yield return null; yield return null; Check(G.Progress.Done("m1"), "最初のミッションを達成できる"); yield return Shot("clear");
            G.Ui.CloseModal(); G.Cam.Distance = 7.5f;
            // MVP のミッション：サーバーへデータを届け、止めながら観察する
            G.Accept(Content.Missions.Find("m2")); G.See("r1", "routes"); yield return null; yield return null;
            Near("sw1", 6, 40); G.Cam.Pitch = 30; G.Cam.Distance = 14; G.Run("TCP", "pc-a", "192.168.10.5", 5); yield return new WaitForSecondsRealtime(2.5f); G.CityObs.TogglePause(); yield return Shot("paused");
            var before = G.CityNet.Now; for (var i = 0; i < 3; i++) { G.CityObs.Step(); while (G.CityObs.Stepping) yield return null; } Check(G.CityNet.Now > before && G.CityObs.Paused, "1ステップずつ進められる"); yield return Shot("step");
            G.CityObs.SkipToEnd(); yield return null; yield return null; Check(G.Progress.step == 2, "サーバーへ届いた step=" + G.Progress.step);
            G.Run("TCP", "pc-a", "192.168.10.5", 5); for (var i = 0; i < 5; i++) { G.CityObs.Step(); while (G.CityObs.Stepping) yield return null; } yield return null; yield return null; Check(G.Missions.Current?.Quiz != null, "観察の目標が進む");
            G.Ui.OpenQuiz(G.Missions.Current.Quiz(G.Missions.Context)); yield return Shot("quiz"); G.Ui.CloseModal(); G.Answered(); yield return null; yield return null;
            Check(G.Progress.areas.Contains("connect"), "接続地区が開く"); G.Ui.CloseModal(); G.CityObs.SkipToEnd(); G.Cam.Distance = 7.5f;
            // 依頼の目標を、1つずつ表示する
            foreach (var id in new[] { "m2", "s1", "m5", "m8", "m17" }) { var g = Content.Missions.Find(id); G.Accept(g); for (var i = 0; i < g.Steps.Length; i++) { G.Progress.step = i; yield return Shot("guide-" + id + "-" + (i + 1), 0.4f); } G.Ui.Talk(Content.Npcs.All.First(x => x.Name == g.Giver)); yield return Shot("guide-" + id + "-talk", 0.4f); G.Ui.CloseModal(); G.Missions.Abandon(); }
            // 全地区と全メニュー
            foreach (var a in City.Areas) if (!G.Progress.areas.Contains(a.Id)) G.Progress.areas.Add(a.Id);
            foreach (var m in Content.Missions.All.Take(9)) if (!G.Progress.Done(m.Id)) G.Progress.completed.Add(m.Id);
            foreach (var e in Pedia.All.Take(30)) if (!G.Progress.pedia.Contains(e.Id)) G.Progress.pedia.Add(e.Id);
            G.Progress.chips = 260; G.Progress.scan = 2; G.Missions.RestoreCity(); G.Missions.Abandon();
            foreach (var a in City.Areas)
            {
                G.Warp(a.Id); G.Cam.Pitch = 24; G.Cam.Distance = 15; G.Cam.Yaw = 20; G.Cam.Snap();
                yield return Shot("area-" + a.Id, 4f);
                var d = Vector3.Distance(G.Camera.transform.position, G.Player.transform.position);
                Check(d > 10, "ワープ後にカメラが遮られない：" + a.Id + " " + d.ToString("0.0"));
            }
            G.Warp("defense"); G.Run("HTTP", "sec", "https://portal.city.net/", 5); G.PacketCam = true; yield return Shot("packetcam", 5); G.PacketCam = false; G.CityObs.SkipToEnd(); yield return null;
            Check(G.CityNet.Comms.Last().Ok, "防衛地区から HTTPS：" + G.CityNet.Comms.Last().Result);
            G.OpenDevice("fw"); yield return Shot("fw"); G.Ui.CloseModal(); G.OpenDevice("r2"); yield return Shot("router"); G.Ui.CloseModal(); G.OpenDevice("dns"); yield return Shot("dns"); G.Ui.CloseModal(); G.OpenDevice("sw-m1"); yield return Shot("switch"); G.Ui.CloseModal();
            foreach (var tab in new[] { "ミッション", "通信記録", "図鑑", "地図", "ロボット", "設定" }) { G.Ui.OpenMenu(tab); yield return Shot("menu-" + tab, 0.3f); G.Ui.CloseModal(); }
            G.StartBench(false, Presets.All[1]); yield return Shot("experiment", 1); G.Bench.Select("PC-1"); G.Ui.RefreshBench(); G.Run("ping", "PC-1", "192.168.2.80", 5); yield return Shot("experiment-ping", 2.2f);
            G.Obs.SkipToEnd(); yield return null; Check(G.Net.Comms.Last().Ok, "実験モードの ping");
            Check(G.CityObs.Suspended, "実験モード中は都市の通信を止めている");
            var stay = G.Player.transform.position; G.Player.AutoMove = new Vector2(0, 1); yield return new WaitForSecondsRealtime(0.3f); G.Player.AutoMove = Vector2.zero;
            Check((G.Player.transform.position - stay).sqrMagnitude < 0.001f, "実験モード中は都市のロボットが動かない");
            G.StartBench(true); yield return Shot("build-empty");
            foreach (var (k, x, z) in new[] { (DeviceKind.Pc, -15f, 6f), (DeviceKind.Switch, -6f, 3f), (DeviceKind.Router, 3f, 3f), (DeviceKind.Server, 12f, 3f), (DeviceKind.AccessPoint, -6f, -6f), (DeviceKind.Tablet, -12f, -9f), (DeviceKind.Firewall, 12f, -9f) }) G.Bench.Add(k, x, z);
            G.NetworkChanged(); foreach (var (a, b) in new[] { ("PC1", "スイッチ1"), ("スイッチ1", "ルーター1"), ("ルーター1", "サーバー1"), ("スイッチ1", "アクセスポイント1"), ("タブレット1", "アクセスポイント1") }) Check(G.Bench.Connect(a, b), a + " と " + b + " をつなぐ");
            var tmp = G.Bench.Add(DeviceKind.Pc, 15f, -9f); G.NetworkChanged(); G.Bench.Delete(tmp.id); Check(!G.Bench.Connect(tmp.id, "PC1"), "削除済み機器への接続が安全に失敗する");
            AutoConfig.Apply(G.Net.Spec); G.NetworkChanged(); G.Ui.RefreshBench(); Check(AutoConfig.CheckAll(G.Net.Spec, out _).Count == 0, "構築モードの自動設定で全端末がつながる"); yield return Shot("build");
            G.GoTitle(); yield return Shot("title2", 1);
            log.AppendLine("平均 fps " + (Time.frameCount / Time.realtimeSinceStartup).ToString("0"));
            log.Insert(0, failed ? "NG\n" : "ALL OK\n");
            System.IO.File.WriteAllText(System.IO.Path.Combine(Folder, "result.txt"), log.ToString());
            Application.Quit(failed ? 1 : 0);
        }
    }
}
