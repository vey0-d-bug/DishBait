using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Leviathan.Core;
using Leviathan.Net;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Leviathan.Tests
{
    /// <summary>Two whole games, each with its own running world, merging and splitting. A stand-in takes the place of Steam.</summary>
    public class MergeTests
    {
        sealed class Friends : IFriendsNet
        {
            readonly List<Friends> all; Beacon said; bool on; readonly List<Link> links = new(); public ulong Id { get; } public Func<ulong, bool> MayJoin { get; set; } public event Action<Link> Joined;
            public Friends(List<Friends> all, ulong id) { this.all = all; Id = id; all.Add(this); }
            public void Update(float dt) { } public void Publish(in Beacon b) { said = b; on = true; } public string NameOf(ulong id) => "P" + id; public List<Beacon> Friends_() => all.Where(f => f != this && f.on).Select(f => f.said).ToList(); List<Beacon> IFriendsNet.Friends() => Friends_();
            public void Connect(ulong host, Action<Link, string> done) { var h = all.Find(f => f.Id == host); if (h?.MayJoin == null || !h.MayJoin(Id)) { done(null, "no"); return; } var (a, b) = MemoryLink.Pair(Id, host, .03); links.Add(a); h.links.Add(b); h.Joined?.Invoke(b); done(a, null); }
            public void Dispose() { on = false; all.Remove(this); foreach (var l in links) l.Close(); }
        }
        static Bathymetry Bowl(float depth, float size) => Bathymetry.FromFunction(129, size, (x, z) => Mathf.Max(-depth, (Mathf.Sqrt(x * x + z * z) - size * .4f) * .25f));
        readonly List<Realm> realms = new(); readonly List<Friends> people = new();
        Realm Game(ulong id) { var w = new WorldServer(s => Bowl(SectorInfo.IsSea(s) ? 25 : 20, SectorInfo.IsSea(s) ? 2048 : 512), 70 + id, 7.7f, .2f); AnglerBot.Populate(w, 3); var n = new NetServer(w, 0); n.Start(); var r = new Realm(n, new Friends(people, id), "P" + id, Guid.NewGuid().ToString("N"), SectorId.JerseyReef, (long)id); realms.Add(r); return r; }
        IEnumerator Until(Func<bool> done, float seconds, string what) { float end = Time.realtimeSinceStartup + seconds, last = Time.realtimeSinceStartup; while (!done()) { float now = Time.realtimeSinceStartup; Assert.Less(now, end, "timed out: " + what); foreach (var r in realms.ToArray()) r.Update(now - last, true); last = now; yield return null; } }
        [TearDown] public void Down() { foreach (var r in realms) r.Dispose(); realms.Clear(); people.Clear(); }

        [UnityTest] public IEnumerator TwoGamesBecomeOneAndPartAgain()
        {
            var a = Game(1); var b = Game(2); yield return Until(() => b.Guest, 20, "merge"); Assert.IsFalse(a.Guest); yield return Until(() => a.Client.Players.ContainsKey(b.Client.Id) && b.Client.Players.ContainsKey(a.Client.Id) && b.Client.Boats.Count(x => x.Value.B.Owner != 0) == 2, 5, "see each other");
            var place = b.Client.Here(); Assert.AreNotEqual(a.Client.Players[a.Client.Id].B.Boat, b.Client.Players[b.Client.Id].B.Boat); Assert.AreEqual(a.Client.World.Preset, b.Client.World.Preset);
            realms.Remove(a); a.Dispose(); yield return Until(() => !b.Guest && b.Client.Ready && b.Client.Boats.Count > 0 && b.Client.Players.ContainsKey(b.Client.Id), 10, "home again"); Assert.Less(Vector3.Distance(b.Client.Here().BoatPos, place.BoatPos), 6f); Assert.AreEqual(3u, b.WorldNumber);
        }
    }
}
