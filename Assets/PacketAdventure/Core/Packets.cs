using System;
using System.Collections.Generic;

namespace PacketAdventure.Net
{
    public enum Proto { Icmp = 1, Tcp = 6, Udp = 17 }
    public enum IcmpType { EchoReply, EchoRequest, NetUnreachable, HostUnreachable, PortUnreachable, TimeExceeded }
    [Flags] public enum TcpFlags { None = 0, Syn = 1, Ack = 2, Fin = 4, Rst = 8, Psh = 16 }

    /// <summary>アプリケーション層のデータ（L7）。</summary>
    public sealed class Msg
    {
        public string Kind = "";      // DNS / DHCP / HTTP / TLS / DATA
        public string Text = "";
        public string Name = "", Value = "";
        public bool Encrypted;
        public int Part = 1, Parts = 1;
        public DhcpOffer Dhcp;
        public string Visible => Encrypted ? "（暗号化されていて読めない）" : Text;
    }
    public sealed class DhcpOffer { public string Type = "", ClientMac = ""; public uint Address, Gateway, Dns, Server; public int Prefix; }

    /// <summary>IP パケット（L3）と、その中の TCP/UDP/ICMP（L4）。</summary>
    public sealed class Packet
    {
        public uint Src, Dst;
        public int Ttl = 64;
        public Proto Proto;
        public IcmpType Icmp;
        public int IcmpId, IcmpSeq;
        public int SPort, DPort;
        public TcpFlags Flags;
        public int Seq, Ack;
        public int DataLen;
        public Msg Data;
        /// <summary>ICMP のエラー通知に入っている「元のパケット」。</summary>
        public Packet Original;
        public Packet Copy() { var p = (Packet)MemberwiseClone(); if (Original != null) p.Original = Original.Copy(); return p; }
        public int Size => 20 + (Proto == Proto.Tcp ? 20 : 8) + DataLen;
        public bool IsIcmpError => Proto == Proto.Icmp && Icmp != IcmpType.EchoReply && Icmp != IcmpType.EchoRequest;

        public string FlagText
        {
            get
            {
                var s = new List<string>();
                if ((Flags & TcpFlags.Syn) != 0) s.Add("SYN");
                if ((Flags & TcpFlags.Fin) != 0) s.Add("FIN");
                if ((Flags & TcpFlags.Rst) != 0) s.Add("RST");
                if ((Flags & TcpFlags.Psh) != 0) s.Add("PSH");
                if ((Flags & TcpFlags.Ack) != 0) s.Add("ACK");
                return string.Join("+", s);
            }
        }

        public string Summary
        {
            get
            {
                if (Proto == Proto.Icmp)
                    return "ICMP " + (Icmp == IcmpType.EchoRequest ? "エコー要求" : Icmp == IcmpType.EchoReply ? "エコー応答" : Icmp == IcmpType.TimeExceeded ? "時間超過(TTL切れ)" :
                        Icmp == IcmpType.NetUnreachable ? "到達不能(経路なし)" : Icmp == IcmpType.HostUnreachable ? "到達不能(ホスト)" : "到達不能(ポート)");
                var app = Data == null ? "" : Data.Encrypted ? " 暗号化データ" : " " + Data.Kind + (Data.Name != "" ? " " + Data.Name : "");
                return Proto == Proto.Tcp ? "TCP " + FlagText + app : "UDP" + app;
            }
        }
    }

    public sealed class Arp { public bool Reply; public uint SenderIp, TargetIp; public string SenderMac = "", TargetMac = ""; }

    /// <summary>イーサネットフレーム（L2）。中身は ARP か IP パケット。</summary>
    public sealed class Frame
    {
        public const string BroadcastMac = "FF:FF:FF:FF:FF:FF";
        public string Src = "", Dst = "";
        public int Vlan;              // 0 = タグなし
        public Arp Arp;
        public Packet Ip;
        public int CommId;
        public List<string> Path = new List<string>();
        public int Size => Math.Max(64, 18 + (Ip != null ? Ip.Size : 28));

        public Frame Copy()
        {
            var f = (Frame)MemberwiseClone();
            f.Path = new List<string>(Path);
            if (Ip != null) f.Ip = Ip.Copy();
            return f;
        }

        public string Summary => Arp != null
            ? (Arp.Reply ? "ARP応答 " + Net.Ip.Text(Arp.SenderIp) + " は " + Arp.SenderMac : "ARP要求 " + Net.Ip.Text(Arp.TargetIp) + " は誰？")
            : Ip.Summary;

        /// <summary>図鑑・色分け用のプロトコル名。</summary>
        public string Protocol
        {
            get
            {
                if (Arp != null) return "ARP";
                if (Ip.Proto == Proto.Icmp) return "ICMP";
                if (Ip.Data != null && Ip.Data.Kind != "DATA") return Ip.Data.Kind == "TLS" || Ip.Data.Encrypted ? "HTTPS" : Ip.Data.Kind;
                return Ip.Proto == Proto.Tcp ? "TCP" : "UDP";
            }
        }
    }
}
