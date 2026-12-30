using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Leviathan.Core
{
    /// <summary>The songs in the player's own music folder. Files are only ever read, never copied, and never sent to anybody.</summary>
    public static class SongFiles
    {
        /// <summary>What Unity can decode on Windows.</summary>
        static readonly string[] Playable = { ".mp3", ".ogg", ".wav" }, Other = { ".m4a", ".aac", ".flac", ".wma", ".opus", ".aif", ".aiff", ".alac" };
        public const int Most = 20000;

        /// <summary>Every playable song under a folder, in folder and name order. skipped counts music in formats the game cannot play.</summary>
        public static List<string> Find(string root, out int skipped)
        {
            skipped = 0; var songs = new List<string>(); if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) return songs;
            // Links are not followed, so a folder that links to its own parent cannot trap the search.
            var how = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint };
            foreach (var f in Directory.EnumerateFiles(root, "*", how)) { string e = Path.GetExtension(f).ToLowerInvariant(); if (Array.IndexOf(Playable, e) >= 0) { songs.Add(f); if (songs.Count >= Most) break; } else if (Array.IndexOf(Other, e) >= 0) skipped++; }
            songs.Sort(ByName); return songs;
        }

        /// <summary>Name order that counts: "2 Song" comes before "10 Song".</summary>
        public static int ByName(string a, string b)
        {
            int i = 0, j = 0;
            while (i < a.Length && j < b.Length)
            {
                if (Digit(a[i]) && Digit(b[j])) { int p = i, q = j; while (i < a.Length && Digit(a[i])) i++; while (j < b.Length && Digit(b[j])) j++; string x = a[p..i].TrimStart('0'), y = b[q..j].TrimStart('0'); if (x.Length != y.Length) return x.Length - y.Length; int c = string.CompareOrdinal(x, y); if (c != 0) return c; }
                else { char x = char.ToUpperInvariant(a[i++]), y = char.ToUpperInvariant(b[j++]); if (x == y) continue; if (x is '/' or '\\') return -1; if (y is '/' or '\\') return 1; return x - y; }
            }
            int left = (a.Length - i) - (b.Length - j); return left != 0 ? left : string.CompareOrdinal(a, b);
        }
        static bool Digit(char c) => c is >= '0' and <= '9';

        /// <summary>A path the way people paste it: Windows Explorer puts quotes round a copied path.</summary>
        public static string CleanPath(string s) => (s ?? "").Trim().Trim('"').Trim();
    }

    /// <summary>What a song is called: "Artist - Title" from the MP3's own label, or else the file name.</summary>
    public static class SongName
    {
        const int MaxTag = 64 << 20, MaxText = 4096;
        public static string Of(string path)
        {
            try { using var f = File.OpenRead(path); if (FromTag(f) is { } n) return n; } catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException) { }
            return Path.GetFileNameWithoutExtension(path);
        }

        /// <summary>Reads artist and title of an ID3v2 label, versions 2.2 to 2.4. Null when there is no usable title. The file may be damaged, so every length is checked.</summary>
        public static string FromTag(Stream f)
        {
            var h = new byte[10]; if (!Fill(f, h, 10) || h[0] != 'I' || h[1] != 'D' || h[2] != '3') return null; int ver = h[3]; if (ver is < 2 or > 4) return null; long end = 10 + Sync(h, 6); if (end > MaxTag) return null; end = Math.Min(end, f.Length);
            if ((h[5] & 0x40) != 0 && ver > 2) { var x = new byte[4]; if (!Fill(f, x, 4)) return null; long past = f.Position + (ver == 4 ? Math.Max(0, Sync(x, 0) - 4) : Big(x, 0, 4)); if (past > end) return null; f.Position = past; }
            string title = null, artist = null; int head = ver == 2 ? 6 : 10;
            while (f.Position + head <= end && (title == null || artist == null))
            {
                if (!Fill(f, h, head) || h[0] == 0) break; string id = Encoding.ASCII.GetString(h, 0, ver == 2 ? 3 : 4); long size = ver == 2 ? Big(h, 3, 3) : ver == 3 ? Big(h, 4, 4) : Sync(h, 4), next = f.Position + size; if (size <= 0 || next > end) break;
                bool t = id is "TIT2" or "TT2", a = id is "TPE1" or "TP1"; bool plain = ver == 2 || (h[9] & (ver == 3 ? 0xE0 : 0x0F)) == 0; /* not packed, locked or grouped */
                if ((t || a) && plain && size <= MaxText) { var b = new byte[size]; if (!Fill(f, b, b.Length)) break; string s = Text(b); if (s.Length > 0) { if (t) title ??= s; else artist ??= s; } }
                f.Position = next;
            }
            return title == null ? null : artist == null ? title : artist + " - " + title;
        }
        static bool Fill(Stream f, byte[] b, int n) { int at = 0; while (at < n) { int k = f.Read(b, at, n - at); if (k <= 0) return false; at += k; } return true; }
        static long Big(byte[] b, int at, int n) { long v = 0; for (int i = 0; i < n; i++) v = v << 8 | b[at + i]; return v; }
        static long Sync(byte[] b, int at) => (long)(b[at] & 127) << 21 | (long)(b[at + 1] & 127) << 14 | (long)(b[at + 2] & 127) << 7 | (long)(b[at + 3] & 127);
        static string Text(byte[] b)
        {
            int n = b.Length - 1; string s = b[0] switch { 1 => n < 2 ? "" : b[1] == 0xFE && b[2] == 0xFF ? Encoding.BigEndianUnicode.GetString(b, 3, n - 2) : b[1] == 0xFF && b[2] == 0xFE ? Encoding.Unicode.GetString(b, 3, n - 2) : Encoding.Unicode.GetString(b, 1, n), 2 => Encoding.BigEndianUnicode.GetString(b, 1, n), 3 => Encoding.UTF8.GetString(b, 1, n), _ => Latin(b) };
            int z = s.IndexOf('\0'); if (z >= 0) s = s[..z]; var o = new StringBuilder(); foreach (char c in s) if (!char.IsControl(c)) o.Append(c); s = o.ToString().Trim(); return s.Length > 80 ? s[..80] : s;
        }
        static string Latin(byte[] b) { var c = new char[b.Length - 1]; for (int i = 0; i < c.Length; i++) c[i] = (char)b[i + 1]; return new string(c); }
    }

    /// <summary>Which song is on, and which one comes next, in order or shuffled. It goes round for ever.</summary>
    public sealed class Playlist
    {
        readonly List<string> songs = new(); readonly List<int> order = new(); int at; readonly Random dice; public bool Shuffled { get; private set; }
        public Playlist(int seed) => dice = new Random(seed);
        public int Count => songs.Count; public string Now => songs.Count == 0 ? null : songs[order[at]];
        /// <summary>A new list of songs. The song that is on stays on if it is still there.</summary>
        public void Fill(IReadOnlyList<string> list) { string was = Now; songs.Clear(); songs.AddRange(list); Order(was == null ? -1 : songs.IndexOf(was)); }
        public void Shuffle(bool on) { if (on == Shuffled) return; int was = songs.Count == 0 ? -1 : order[at]; Shuffled = on; Order(was); }
        void Order(int keep)
        {
            order.Clear(); for (int i = 0; i < songs.Count; i++) order.Add(i); at = Math.Max(0, keep); if (!Shuffled) return; Mix(); if (keep < 0) return; int k = order.IndexOf(keep); (order[0], order[k]) = (order[k], order[0]); at = 0;
        }
        void Mix() { for (int i = order.Count - 1; i > 0; i--) { int j = dice.Next(i + 1); (order[i], order[j]) = (order[j], order[i]); } }
        /// <summary>Moves on. A shuffled list is mixed again after its last song, and never plays one song twice in a row.</summary>
        public string Next() { if (songs.Count == 0) return null; if (++at < order.Count) return Now; at = 0; if (Shuffled) { int last = order[^1]; Mix(); if (order.Count > 1 && order[0] == last) (order[0], order[^1]) = (order[^1], order[0]); } return Now; }
        public string Back() { if (songs.Count == 0) return null; at = (at + order.Count - 1) % order.Count; return Now; }
    }

    /// <summary>Where the stereo sits on the player's boat, and how much of it gets through.</summary>
    public static class StereoSound
    {
        /// <summary>Between the two speakers on the back legs of the T-top, in boat space.</summary>
        public static readonly UnityEngine.Vector3 Speakers = new(0, 2.55f, -.86f);
        /// <summary>Full loudness within this many metres. Beyond it, twice as far is half as loud.</summary>
        public const float Near = 2.5f, Far = 400;
        /// <summary>Loudness under water, 0 to 1 of the way in. Very little sound gets from air into water.</summary>
        public static float Gain(float under) => 1 - .85f * under;
        /// <summary>The highest pitch that still gets through, in Hz.</summary>
        public static float Cutoff(float under) => 22000 * (float)Math.Pow(380 / 22000.0, Math.Min(1, Math.Max(0, under)));
    }
}
