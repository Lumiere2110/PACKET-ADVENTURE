using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using PacketAdventure.Content;

namespace PacketAdventure.Tests
{
    /// <summary>ミッションの説明が、目的と宛先をはっきり書いているかを確かめる。</summary>
    public class TextTests
    {
        [Test]
        public void EveryMissionStatesItsGoal()
        {
            foreach (var m in Missions.All)
            {
                Assert.That(m.Goal, Is.Not.Empty, m.Id);
                foreach (var s in m.Steps) { Assert.That(s.Hint, Is.Not.Empty, m.Id + "「" + s.Text + "」に手順が無い"); Assert.That(s.Why, Is.Not.Empty, m.Id + "「" + s.Text + "」に目的が無い"); }
            }
        }

        [Test]
        public void AddressesInStepsNameTheDevice()
        {
            var city = City.Healthy();
            foreach (var m in Missions.All) foreach (var s in m.Steps)
                foreach (Match x in Regex.Matches(s.Text, @"\d+\.\d+\.\d+\.\d+(?!/\d|\d|\.)"))
                {
                    var d = Destination.Find(city, x.Value, true); Assert.That(d, Is.Not.Null, m.Id + " " + x.Value);
                    // 「管理部 ADM-1」は「ADM-1」とだけ書いてもよい
                    Assert.That(d.name.Split(' ').Append(d.name).Any(n => s.Text.Contains(n)) || d.id == "attacker", m.Id + "「" + s.Text + "」に " + x.Value + " の機器名「" + d.name + "」が無い");
                }
        }

        [TestCase("192.168.1.11", "pc-b", "中央広場の西")]
        [TestCase("192.168.10.5", "data", "中央広場の北東")]
        [TestCase("http://www.city.net/map", "web", "サーバー地区の西")]
        [TestCase("http://203.0.113.17/", "portal", "防衛地区の西")]
        [TestCase("192.168.1.200", null, "")]
        public void DestinationIsFound(string target, string id, string place)
        {
            var d = Destination.Find(City.Healthy(), target, true);
            Assert.That(d?.id, Is.EqualTo(id)); Assert.That(Destination.Place(d), Is.EqualTo(place));
        }
    }
}
