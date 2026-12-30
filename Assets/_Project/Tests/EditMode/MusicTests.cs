using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Leviathan.Core;
using NUnit.Framework;

namespace Leviathan.Tests
{
    public class MusicTests
    {
        static byte[] Frame(string id, byte[] body, int ver) { var b = new List<byte>(Encoding.ASCII.GetBytes(id)); int n = body.Length; if (ver == 2) b.AddRange(new[] { (byte)(n >> 16), (byte)(n >> 8), (byte)n }); else if (ver == 3) b.AddRange(new[] { (byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n, (byte)0, (byte)0 }); else b.AddRange(new[] { (byte)(n >> 21 & 127), (byte)(n >> 14 & 127), (byte)(n >> 7 & 127), (byte)(n & 127), (byte)0, (byte)0 }); b.AddRange(body); return b.ToArray(); }
        static byte[] Tag(int ver, params byte[][] frames) { int n = frames.Sum(f => f.Length); var b = new List<byte> { (byte)'I', (byte)'D', (byte)'3', (byte)ver, 0, 0, (byte)(n >> 21 & 127), (byte)(n >> 14 & 127), (byte)(n >> 7 & 127), (byte)(n & 127) }; foreach (var f in frames) b.AddRange(f); return b.ToArray(); }
        static byte[] Say(byte code, Encoding e, string s, params byte[] mark) => new[] { code }.Concat(mark).Concat(e.GetBytes(s)).ToArray();
        static string Read(byte[] b) => SongName.FromTag(new MemoryStream(b));

        [Test] public void TheNameComesFromTheSongsOwnLabel()
        {
            Assert.AreEqual("Artist - Song", Read(Tag(3, Frame("APIC", new byte[9000], 3), Frame("TIT2", Say(0, Encoding.ASCII, "Song"), 3), Frame("TPE1", Say(0, Encoding.ASCII, "Artist"), 3)))); Assert.AreEqual("B\u00f6 - \u00dcber", Read(Tag(4, Frame("TPE1", Say(3, Encoding.UTF8, "B\u00f6"), 4), Frame("TIT2", Say(3, Encoding.UTF8, "\u00dcber\0more"), 4))));
            Assert.AreEqual("\u6b4c", Read(Tag(3, Frame("TIT2", Say(1, Encoding.Unicode, "\u6b4c", 0xFF, 0xFE), 3)))); Assert.AreEqual("\u6b4c", Read(Tag(3, Frame("TIT2", Say(1, Encoding.BigEndianUnicode, "\u6b4c", 0xFE, 0xFF), 3)))); Assert.AreEqual("Old", Read(Tag(2, Frame("TT2", Say(0, Encoding.ASCII, "Old"), 2)))); Assert.IsNull(Read(Tag(3, Frame("TPE1", Say(0, Encoding.ASCII, "Only artist"), 3))));
        }
        [Test] public void ADamagedLabelNeverBreaksTheStereo()
        {
            var good = Tag(3, Frame("TPE1", Say(1, Encoding.Unicode, "Somebody", 0xFF, 0xFE), 3), Frame("TIT2", Say(1, Encoding.Unicode, "Something", 0xFF, 0xFE), 3)); for (int n = 0; n < good.Length; n++) Assert.DoesNotThrow(() => Read(good.Take(n).ToArray()));
            var dice = new System.Random(7); for (int k = 0; k < 20000; k++) { var b = (byte[])good.Clone(); for (int i = 0; i < 4; i++) b[3 + dice.Next(b.Length - 3)] = (byte)dice.Next(256); Assert.DoesNotThrow(() => Read(b)); }
        }
        [Test] public void OnlyPlayableSongsAreFoundInNameOrder()
        {
            string d = Path.Combine(Path.GetTempPath(), "lvn-music-" + System.Guid.NewGuid().ToString("N")); Directory.CreateDirectory(Path.Combine(d, "Album"));
            try { foreach (var f in new[] { "10 ten.mp3", "2 two.MP3", "1 one.wav", "cover.jpg", "no.flac", "no.m4a", Path.Combine("Album", "a.ogg") }) File.WriteAllText(Path.Combine(d, f), ""); CollectionAssert.AreEqual(new[] { "1 one.wav", "2 two.MP3", "10 ten.mp3", "a.ogg" }, SongFiles.Find(d, out int no).Select(Path.GetFileName)); Assert.AreEqual(2, no); } finally { Directory.Delete(d, true); }
            Assert.IsEmpty(SongFiles.Find(d, out _)); Assert.IsEmpty(SongFiles.Find("", out _)); Assert.AreEqual(@"C:\My Music", SongFiles.CleanPath(" \"C:\\My Music\"\r\n"));
        }
        [Test] public void NameOrderIsAlwaysAnOrder()
        {
            var dice = new System.Random(3); string Make() => string.Concat(Enumerable.Range(0, dice.Next(6)).Select(_ => "aB01/ "[dice.Next(6)])); for (int i = 0; i < 100000; i++) { string a = Make(), b = Make(), c = Make(); int ab = System.Math.Sign(SongFiles.ByName(a, b)); Assert.AreEqual(-ab, System.Math.Sign(SongFiles.ByName(b, a)), $"[{a}] [{b}]"); if (ab <= 0 && SongFiles.ByName(b, c) <= 0) Assert.LessOrEqual(SongFiles.ByName(a, c), 0, $"[{a}] [{b}] [{c}]"); }
        }
        [Test] public void ThePlaylistGoesRound()
        {
            var p = new Playlist(1); Assert.IsNull(p.Now); Assert.IsNull(p.Next()); Assert.IsNull(p.Back()); p.Fill(new[] { "a", "b", "c" }); Assert.AreEqual("a", p.Now); Assert.AreEqual("b", p.Next()); Assert.AreEqual("c", p.Next()); Assert.AreEqual("a", p.Next()); Assert.AreEqual("c", p.Back()); p.Fill(new[] { "x", "c", "y" }); Assert.AreEqual("c", p.Now); Assert.AreEqual("y", p.Next()); p.Fill(new[] { "q" }); Assert.AreEqual("q", p.Next());
        }
        [Test] public void ShufflePlaysEverySongOnceARoundAndNoneTwiceInARow()
        {
            for (int seed = 0; seed < 200; seed++) { var p = new Playlist(seed); p.Fill(new[] { "a", "b", "c", "d", "e" }); p.Next(); p.Shuffle(true); Assert.AreEqual("b", p.Now, "the song that is on stays on"); var heard = new List<string> { p.Now }; for (int i = 0; i < 24; i++) heard.Add(p.Next()); for (int r = 0; r < 5; r++) Assert.AreEqual(5, heard.Skip(r * 5).Take(5).Distinct().Count()); for (int i = 1; i < heard.Count; i++) Assert.AreNotEqual(heard[i - 1], heard[i]); string now = p.Now; p.Shuffle(false); Assert.AreEqual(now, p.Now); }
        }
        [Test] public void WaterSwallowsTheMusic() { Assert.AreEqual(1, StereoSound.Gain(0)); Assert.Less(StereoSound.Gain(1), .2f); Assert.AreEqual(22000, StereoSound.Cutoff(0), 1); Assert.AreEqual(380, StereoSound.Cutoff(1), 1); }
    }
}
