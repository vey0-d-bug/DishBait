using System.Collections.Generic;
using System.Globalization;
using Leviathan.Core;

namespace Leviathan.Net
{
    /// <summary>
    /// What each game tells the player's friends about itself: which map the player is on, and whose world they are in.
    /// Everyone runs a world of their own. Host equals Id while the player is in it.
    /// </summary>
    public struct Beacon
    {
        public ulong Id, Host; public SectorId Map; public int People; /** When the world opened, in Unix seconds. */ public long Since; public int Version;
        public override string ToString() => string.Format(CultureInfo.InvariantCulture, "{0};{1};{2};{3};{4}", Version, Host, (int)Map, People, Since);
        /// <summary>Reads what a friend's game published. Friends can run any version, so nothing in it is trusted to make sense.</summary>
        public static bool TryParse(ulong id, string s, out Beacon b)
        {
            b = default; var p = (s ?? "").Split(';'); const NumberStyles N = NumberStyles.None; var c = CultureInfo.InvariantCulture;
            if (p.Length != 5 || !int.TryParse(p[0], N, c, out int v) || !ulong.TryParse(p[1], N, c, out ulong h) || !int.TryParse(p[2], N, c, out int m) || !int.TryParse(p[3], N, c, out int n) || !long.TryParse(p[4], N, c, out long t)) return false;
            if (id == 0 || h == 0 || m >= SectorInfo.Count || n < 1 || n > 64) return false;
            b = new Beacon { Id = id, Host = h, Map = (SectorId)m, People = n, Since = t, Version = v }; return true;
        }
    }

    /// <summary>
    /// Decides whose world two friends on the same map end up in. Both games run the same rule on the same facts and reach the same answer,
    /// so there is no lobby and nobody has to ask.
    /// </summary>
    public static class MergeRule
    {
        public const int MaxPeople = 8;

        /// <summary>The world with more people stays, then the one that opened first, then the lower id.</summary>
        public static bool Beats(in Beacon a, in Beacon b) => a.People != b.People ? a.People > b.People : a.Since != b.Since ? a.Since < b.Since : a.Host < b.Host;

        /// <summary>The host to move to, or 0 to stay. Only someone in their own world moves: guests are where they should be already.</summary>
        public static ulong Pick(in Beacon me, IEnumerable<Beacon> friends, int max = MaxPeople)
        {
            if (me.Host != me.Id) return 0; Beacon best = me; bool found = false;
            // A friend on this map may be a guest somewhere. The world's owner has to be a friend too: they are the one who opens the door.
            var all = new List<Beacon>(friends); var hosts = new Dictionary<ulong, Beacon>(); foreach (var f in all) if (f.Host == f.Id) hosts[f.Id] = f;
            foreach (var f in all) if (f.Version == me.Version && f.Map == me.Map && f.Host != me.Id && f.Id != me.Id && hosts.TryGetValue(f.Host, out var w) && w.Version == me.Version && w.People < max && Beats(w, best)) { best = w; found = true; }
            return found ? best.Host : 0;
        }
    }
}
