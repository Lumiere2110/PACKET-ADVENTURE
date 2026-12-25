using System;
using System.Collections.Generic;
using PacketAdventure.Net;
using UnityEngine.UIElements;

namespace PacketAdventure.Game
{
    /// <summary>UI Toolkit の部品を短く書くための補助。見た目は Resources/PA_Style.uss。</summary>
    public static class UiKit
    {
        public static T Cls<T>(this T e, string classes) where T : VisualElement { if (!string.IsNullOrEmpty(classes)) foreach (var c in classes.Split(' ')) e.AddToClassList(c); return e; }
        public static T In<T>(this T e, VisualElement parent) where T : VisualElement { parent.Add(e); return e; }
        public static VisualElement Box(VisualElement parent, string cls = "") => new VisualElement().Cls(cls).In(parent);
        public static Label Text(VisualElement parent, string text, string cls = "") => new Label(text) { enableRichText = false }.Cls(cls).In(parent);
        public static Button Btn(VisualElement parent, string text, Action click, string cls = "")
        {
            var b = new Button { text = text, focusable = false };
            b.clicked += () => { Sfx.Play("click"); click(); };
            b.RemoveFromClassList("unity-button");
            return b.Cls("btn " + cls).In(parent);
        }
        public static ScrollView Scroll(VisualElement parent)
        {
            var s = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden, mouseWheelScrollSize = 90 };
            return s.Cls("scroll").In(parent);
        }
        public static TextField Input(VisualElement parent, string value, string cls = "")
        {
            var f = new TextField { value = value ?? "", isDelayed = false };
            return f.Cls("input " + cls).In(parent);
        }
        public static TextField Field(VisualElement parent, string label, string value, string cls = "")
        {
            var r = Box(parent, "field"); Text(r, label);
            return Input(r, value, cls);
        }
        /// <summary>入り切りのボタン。</summary>
        public static Button Toggle(VisualElement parent, string on, string off, bool value, Action<bool> change, string cls = "") =>
            Btn(parent, value ? on : off, () => change(!value), cls + (value ? " on" : ""));

        public static VisualElement Table(VisualElement parent, params (string head, float width)[] cols)
        {
            var t = Box(parent, "table");
            Row(t, "th", cols, Array.ConvertAll(cols, c => c.head));
            t.userData = cols;
            return t;
        }
        public static VisualElement Row(VisualElement table, params string[] cells) => Row(table, "", ((string, float)[])table.userData, cells);
        private static VisualElement Row(VisualElement table, string cls, (string head, float width)[] cols, string[] cells)
        {
            var r = Box(table, "tr");
            for (var i = 0; i < cells.Length; i++) { var c = Text(r, cells[i], "td " + cls); c.style.width = new Length(cols[i].width, LengthUnit.Percent); c.style.flexShrink = 0; }
            return r;
        }

        public static string KindName(DeviceKind k)
        {
            switch (k)
            {
                case DeviceKind.Pc: return "PC";
                case DeviceKind.Tablet: return "タブレット（無線端末）";
                case DeviceKind.Server: return "サーバー";
                case DeviceKind.Switch: return "スイッチ";
                case DeviceKind.Hub: return "ハブ";
                case DeviceKind.Router: return "ルーター";
                case DeviceKind.Firewall: return "ファイアウォール";
                case DeviceKind.AccessPoint: return "アクセスポイント";
                case DeviceKind.Gateway: return "ゲートウェイ";
                case DeviceKind.Internet: return "インターネット接続局";
                default: return "正体不明の端末";
            }
        }

        /// <summary>フレームの中身を層ごとに。通信観察の詳細に使う。</summary>
        public static List<(string key, string value)> Describe(Frame f)
        {
            var r = new List<(string, string)>();
            if (f == null) return r;
            if (f.Arp != null)
            {
                r.Add(("プロトコル", "ARP（第2層）"));
                r.Add(("内容", f.Summary));
            }
            else
            {
                var p = f.Ip;
                r.Add(("プロトコル", p.Summary));
                r.Add(("IP（L3）", Ip.Text(p.Src) + " → " + Ip.Text(p.Dst)));
                r.Add(("TTL", p.Ttl.ToString()));
                if (p.Proto != Proto.Icmp) r.Add(("ポート（L4）", p.SPort + " → " + p.DPort + (p.Proto == Proto.Tcp ? "　番号 " + p.Seq + ((p.Flags & TcpFlags.Ack) != 0 ? "・確認 " + p.Ack : "") : "")));
                if (p.Data != null) r.Add(("データの中身", p.Data.Visible));
            }
            r.Add(("MAC（L2）", f.Src + " → " + (f.Dst == Frame.BroadcastMac ? "全員" : f.Dst) + (f.Vlan > 0 ? "　VLAN " + f.Vlan : "")));
            return r;
        }

        public static string VerdictClass(Verdict v) => v == Verdict.Drop ? "bad" : v == Verdict.Deliver || v == Verdict.Reply ? "good" : v == Verdict.Discard ? "dim" : "accent";
        public static string VerdictName(Verdict v)
        {
            switch (v)
            {
                case Verdict.Send: return "送信"; case Verdict.Forward: return "転送"; case Verdict.Flood: return "全体へ転送"; case Verdict.Reply: return "応答";
                case Verdict.Deliver: return "受信"; case Verdict.Discard: return "無視"; case Verdict.Drop: return "破棄"; default: return "処理";
            }
        }
        public static string CommName(string kind) => kind == "TCP" ? "データ送信(TCP)" : kind == "UDP" ? "データ送信(UDP)" : kind == "DNS" ? "名前を調べる(DNS)" : kind == "traceroute" ? "経路調査" : kind == "DHCP" ? "アドレスをもらう(DHCP)" : kind;
    }
}
