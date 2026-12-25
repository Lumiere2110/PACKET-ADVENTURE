using System;
using System.Collections.Generic;
using PacketAdventure.Net;

namespace PacketAdventure.Content
{
    /// <summary>セーブデータ。UnityのJsonUtilityで保存する。</summary>
    [Serializable] public class Progress
    {
        public int version = 1;
        public List<string> completed = new List<string>();
        public string active = "";
        public int step;
        public int chips;
        public List<string> areas = new List<string> { "plaza" };
        public List<string> pedia = new List<string>();
        public List<string> seen = new List<string>();         // 調べた機器
        public List<string> fragments = new List<string>();
        public List<string> parts = new List<string> { "color-blue", "top-antenna" };
        public string color = "color-blue", top = "top-antenna";
        public int move, scan, access, memory, comm;            // 強化レベル（0〜3）
        public float x, y, z;
        public bool hasPosition;
        public NetworkSpec city = new NetworkSpec();
        public NetworkSpec build = new NetworkSpec();
        public float volume = 0.7f, sensitivity = 1f;
        public float playSeconds;

        public bool Done(string mission) => completed.Contains(mission);
    }

    public sealed class Upgrade
    {
        public string Id, Name; public string[] Effects;
        public static readonly int[] Cost = { 60, 120, 200 };
        public static readonly Upgrade[] All =
        {
            new Upgrade { Id = "move", Name = "移動性能", Effects = new[] { "移動速度 +15%", "移動速度 +30%・ジャンプ強化", "空中でもう一度ジャンプできる" } },
            new Upgrade { Id = "scan", Name = "スキャン性能", Effects = new[] { "IPアドレスも表示・範囲拡大", "MACアドレスと回線の状態も表示", "隠しデータの方向もわかる・範囲最大" } },
            new Upgrade { Id = "access", Name = "アクセス性能", Effects = new[] { "同じ地区の機器を遠隔で操作", "解放済みの全地区の機器を遠隔で操作", "地図から地区へ瞬間移動" } },
            new Upgrade { Id = "memory", Name = "記憶容量", Effects = new[] { "通信記録を20件まで保存", "通信記録を40件まで保存", "通信記録を60件まで保存" } },
            new Upgrade { Id = "comm", Name = "通信性能", Effects = new[] { "通信の再生速度 4倍まで", "通信の再生速度 8倍まで", "一度に50個のデータを送れる" } },
        };
        public static int Level(Progress p, string id) => id == "move" ? p.move : id == "scan" ? p.scan : id == "access" ? p.access : id == "memory" ? p.memory : p.comm;
        public static bool Buy(Progress p, string id)
        {
            var lv = Level(p, id);
            if (lv >= 3 || p.chips < Cost[lv]) return false;
            p.chips -= Cost[lv];
            switch (id) { case "move": p.move++; break; case "scan": p.scan++; break; case "access": p.access++; break; case "memory": p.memory++; break; default: p.comm++; break; }
            return true;
        }
    }

    public sealed class RobotPart
    {
        public string Id, Name, How; public int Color; public Func<Progress, bool> Unlocked;
        public static readonly RobotPart[] All =
        {
            new RobotPart { Id = "color-blue", Name = "シアン", Color = 0x35D6FF, How = "最初から", Unlocked = p => true },
            new RobotPart { Id = "color-green", Name = "エメラルド", Color = 0x4DFFA6, How = "接続地区を復旧", Unlocked = p => p.Done("m5") },
            new RobotPart { Id = "color-amber", Name = "アンバー", Color = 0xFFC24D, How = "通信地区を復旧", Unlocked = p => p.Done("m7") },
            new RobotPart { Id = "color-pink", Name = "マゼンタ", Color = 0xFF7AC6, How = "隠しデータを8個発見", Unlocked = p => p.fragments.Count >= 8 },
            new RobotPart { Id = "color-red", Name = "クリムゾン", Color = 0xFF5B5B, How = "不正通信を撃退", Unlocked = p => p.Done("m13") },
            new RobotPart { Id = "top-antenna", Name = "アンテナ", How = "最初から", Unlocked = p => true },
            new RobotPart { Id = "top-dish", Name = "パラボラ", How = "電波のミッションを達成", Unlocked = p => p.Done("s3") },
            new RobotPart { Id = "top-halo", Name = "光の輪", How = "隠しデータを16個発見", Unlocked = p => p.fragments.Count >= 16 },
            new RobotPart { Id = "top-crown", Name = "管理者の冠", How = "最終ミッションを達成", Unlocked = p => p.Done("m17") },
        };
        public static List<RobotPart> Refresh(Progress p)
        {
            var added = new List<RobotPart>();
            foreach (var r in All) if (!p.parts.Contains(r.Id) && r.Unlocked(p)) { p.parts.Add(r.Id); added.Add(r); }
            return added;
        }
    }
}
