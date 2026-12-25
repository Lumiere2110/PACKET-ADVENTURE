using System;
using System.Collections.Generic;
using System.Linq;
using PacketAdventure.Net;

namespace PacketAdventure.Content
{
    public sealed class Question
    {
        public string Text; public string[] Options; public int Answer; public string Explain;
        public Question(string text, int answer, string explain, params string[] options) { Text = text; Answer = answer; Explain = explain; Options = options; }
    }

    /// <summary>ミッションの判定に使う、いまの段階が始まってからの出来事。</summary>
    public sealed class MissionContext
    {
        public NetworkSystem Net;
        public Progress Progress;
        public readonly List<Comm> Comms = new List<Comm>();
        public readonly HashSet<string> Seen = new HashSet<string>();   // 「機器id」「機器id:タブ」
        public int Scans, ManualSteps;
        public bool Answered;
        public void Reset() { Comms.Clear(); Seen.Clear(); Scans = 0; ManualSteps = 0; Answered = false; }

        /// <summary>都市の複製で通信を試し、結果だけを見る（プレイヤーの画面には出ない）。</summary>
        public Comm Probe(string from, Func<NetworkSystem, Node, Comm> run)
        {
            var n = Net.Clone();
            var c = run(n, n.Node(from));
            n.RunToEnd();
            return c;
        }
        public bool Ping(string from, string to) => Probe(from, (n, d) => CommSystem.Ping(n, d, to)).Ok;
        public bool Http(string from, string url) => Probe(from, (n, d) => CommSystem.Http(n, d, url)).Ok;
        public Comm Did(string kind, string from, string target, bool? ok = true) =>
            Comms.FirstOrDefault(c => (kind == null || c.Kind == kind) && (from == null || c.FromId == from) && (target == null || string.Equals(c.Target.TrimEnd('/'), target.TrimEnd('/'), StringComparison.OrdinalIgnoreCase) || Ip.TryParse(target, out var t) && c.ResolvedIp == t) && (ok == null || c.Ok == ok));
        public string RouteVia(string router, string dst)
        {
            var r = RouterSystem.Lookup(Net, Net.Node(router), Ip.Parse(dst));
            return r == null ? "" : Net.LinkAt(Net.Node(router), r.Port)?.Other(Net.Node(router)).Id ?? "";
        }
    }

    public sealed class Objective
    {
        public string Text, Hint, Marker, Why = "";   // やること・手順・目印を付ける機器・目的
        public Func<MissionContext, bool> Done;
        public Func<MissionContext, Question> Quiz;
        public Objective(string marker, string text, string hint, Func<MissionContext, bool> done) { Marker = marker; Text = text; Hint = hint; Done = done; }
        public Objective(string text, string hint, Func<MissionContext, Question> quiz) { Text = text; Hint = hint; Quiz = quiz; Done = c => c.Answered; }
        /// <summary>この目標の目的を書き足す。</summary>
        public Objective For(string why) { Why = why; return this; }
    }

    public sealed class Mission
    {
        public string Id, Title, Area, Kind, Level, Giver, Unlock;
        public string Goal = "";     // ミッション全体の目的
        public bool Main;
        public string[] Requires = { };
        public string[] Intro = { }, Outro = { };
        public string[] Pedia = { };
        public int Chips = 60;
        public Action<NetworkSpec> Fault = n => { };
        public Action<NetworkSystem> OnStart = n => { };
        public Objective[] Steps = { };
    }

    /// <summary>ミッションの受注・判定・達成。都市のネットワークは「正常な状態＋受注中ミッションの障害」に組み直してから始める。</summary>
    public sealed class MissionSystem
    {
        public readonly Progress Progress;
        public readonly NetworkSystem Net;
        public readonly MissionContext Context;
        public event Action<Mission, Objective> StepCleared;
        public event Action<Mission> Completed;
        public event Action Changed;

        public MissionSystem(Progress p, NetworkSystem net) { Progress = p; Net = net; Context = new MissionContext { Net = net, Progress = p }; }

        public Mission Active => Missions.Find(Progress.active);
        public Objective Current => Active != null && Progress.step < Active.Steps.Length ? Active.Steps[Progress.step] : null;

        public bool Available(Mission m) => !Progress.Done(m.Id) && Progress.areas.Contains(m.Area) && m.Requires.All(Progress.Done);

        public static NetworkSpec CityFor(Mission active) { var n = City.Healthy(); active?.Fault(n); return n; }

        public void Start(Mission m)
        {
            Progress.active = m.Id; Progress.step = 0;
            RestoreCity();
            m.OnStart(Net);
            Changed?.Invoke();
        }

        /// <summary>都市を「正常＋受注中の障害」に戻す（設定をいじって壊したときの復旧にも使う）。</summary>
        public void RestoreCity()
        {
            Net.Load(CityFor(Active));
            Progress.city = Net.Spec;
            Context.Reset();
        }

        public void Abandon() { Progress.active = ""; Progress.step = 0; RestoreCity(); Changed?.Invoke(); }

        /// <summary>状況が変わったときに呼ぶ。いまの目標が済んでいれば次へ進める。</summary>
        public void Evaluate()
        {
            for (var guard = 0; guard < 10; guard++)
            {
                var m = Active; var o = Current;
                if (o == null || !o.Done(Context)) return;
                Context.Reset();
                Progress.step++;
                StepCleared?.Invoke(m, o);
                if (Progress.step >= m.Steps.Length) { Complete(m); return; }
                Changed?.Invoke();
            }
        }

        private void Complete(Mission m)
        {
            Progress.active = ""; Progress.step = 0;
            if (!Progress.completed.Contains(m.Id)) { Progress.completed.Add(m.Id); Progress.chips += m.Chips; }
            if (!string.IsNullOrEmpty(m.Unlock) && !Progress.areas.Contains(m.Unlock)) Progress.areas.Add(m.Unlock);
            foreach (var p in m.Pedia) if (!Progress.pedia.Contains(p)) Progress.pedia.Add(p);
            Completed?.Invoke(m);
            Changed?.Invoke();
        }
    }
}
