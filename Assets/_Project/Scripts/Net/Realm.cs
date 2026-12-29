using System;
using System.Collections.Generic;
using System.IO;
using Leviathan.Core;
using UnityEngine;

namespace Leviathan.Net
{
    /// <summary>What the game needs from a friends service. Steam is one, tests bring their own.</summary>
    public interface IFriendsNet : IDisposable
    {
        ulong Id { get; } Func<ulong, bool> MayJoin { get; set; } event Action<Link> Joined;
        void Update(float dt); void Publish(in Beacon b); List<Beacon> Friends(); string NameOf(ulong id); void Connect(ulong host, Action<Link, string> done);
    }

    /// <summary>
    /// Whose world the player is in. Everyone has their own. When a friend is on the same map, one of the two worlds takes both players in,
    /// and when its owner leaves, everyone goes on in their own from where they stood.
    /// </summary>
    public sealed class Realm : IDisposable
    {
        public readonly NetServer Own; public NetClient Client { get; private set; } public ulong Host { get; private set; } public bool Guest => Host != 0;
        /// <summary>The player is in another world now: its clock, weather, fish and people are new, so views must forget the old ones.</summary>
        public event Action<NetClient> Switched; public event Action<string> Says;
        /// <summary>Counts the worlds the player has been in, for anything that keeps a memory of the water.</summary>
        public uint WorldNumber { get; private set; } = 1;
        IFriendsNet friends; string name; readonly string token, save; readonly long since; readonly System.Random dice; NetClient next; ulong nextHost; bool dialing, disposed; float think = 1, wait, saveIn, hint; string unsaved;

        /// <param name="own">The player's own world, already running.</param>
        /// <param name="friends">Null plays alone.</param>
        public Realm(NetServer own, IFriendsNet friends, string name, string token, SectorId sector, long since)
        {
            Own = own; this.name = name; this.token = token; this.since = since; save = own.SaveDir != null ? NetServer.SavePathFor(own.SaveDir, token) : null; dice = new System.Random((friends?.Id ?? 1).GetHashCode() ^ Environment.TickCount);
            if (friends != null) Listen(friends);
            Client = new NetClient("127.0.0.1", own.Port, new Arrival { Name = name, Token = token, Sector = sector });
        }
        public bool Open => friends != null;
        void Listen(IFriendsNet f) { friends = f; f.MayJoin = _ => !Guest && !Busy && !Own.Full; f.Joined += OnJoined; }
        /// <summary>Opens a game that is already running to friends. The new name is the one they will see.</summary>
        public void OpenTo(IFriendsNet f, string newName) { if (Open || disposed) { f.Dispose(); return; } Listen(f); name = newName; uint me = Client.Id; Own.Run(w => w.Rename(me, newName)); }
        /// <summary>Plays alone from here on. Guests go home, and so does the player.</summary>
        public void Shut()
        {
            if (!Open) return; next?.Dispose(); next = null; dialing = false; if (Guest) GoHome(); else Own.Dismiss("Your friend is playing alone now."); friends.Joined -= OnJoined; friends.MayJoin = null; var f = friends; friends = null; f.Dispose();
        }
        bool Busy => dialing || next != null;
        void OnJoined(Link l) { if (Guest || Busy || Own.Full) { l.Close(); return; } Own.Attach(l); Says?.Invoke($"{friends.NameOf(l.Peer)} is fishing with you."); }

        /// <param name="free">False while a menu, the tackle bench or a loading screen would be torn away.</param>
        public void Update(float dt, bool free)
        {
            Client.Update(dt); if (friends == null) return; friends.Update(dt); hint -= dt; wait -= dt; think -= dt; saveIn -= dt; if (unsaved != null && saveIn <= 0) Keep();
            if (Guest && Client.Error != null) { GoHome(); return; }
            if (!Client.Ready) return; var me = new Beacon { Id = friends.Id, Host = Guest ? Host : friends.Id, Map = Client.World.Sector, People = Mathf.Max(1, Own.People), Since = since, Version = Wire.Version };
            if (next != null) { Arrive(dt, free); return; }
            if (think > 0) return; think = .5f; friends.Publish(me); if (Guest || dialing || wait > 0) return;
            ulong host = MergeRule.Pick(me, friends.Friends(), NetServer.MaxPeople); if (host == 0) return;
            if (!free || Client.Self.State != AnglerState.Idle) { if (hint <= 0) { hint = 45; Says?.Invoke($"{friends.NameOf(host)} is on this water. Reel in to join up."); } return; }
            dialing = true; var by = friends; friends.Connect(host, (l, why) => { if (by != friends) { l?.Close(); return; } dialing = false; if (l == null || disposed) { l?.Close(); Later(); return; } var a = Client.Here(); a.Name = name; a.Token = ""; a.Profile = JsonUtility.ToJson(Client.Profile); nextHost = host; next = new NetClient(l, a); wait = 10; });
        }
        /// <summary>Both games may have called each other at once. A random pause lets one of them go first.</summary>
        void Later() => wait = 2 + (float)dice.NextDouble() * 4;

        /// <summary>The old world keeps running until the new one is ready, so nobody waits at a black screen.</summary>
        void Arrive(float dt, bool free)
        {
            next.Update(dt); bool idle = free && Client.Self.State == AnglerState.Idle;
            if (next.Error != null || !idle || wait <= 0 || next.Ready && next.World.Sector != Client.World.Sector) { next.Dispose(); next = null; Later(); return; }
            if (!next.Ready || !next.Players.ContainsKey(next.Id)) return;
            Own.Sleep = true; Own.Dismiss("Moved to another friend's world."); var c = next; next = null; Host = nextHost; saveIn = 3; c.ProfileReceived += j => unsaved = j; unsaved = JsonUtility.ToJson(c.Profile); Swap(c); Says?.Invoke($"You're fishing with {friends.NameOf(Host)}.");
        }

        void GoHome()
        {
            string who = friends.NameOf(Host); Keep(); var a = Client.Here(); a.Name = name; a.Token = token; Host = 0; Own.Sleep = false; Later(); Swap(new NetClient("127.0.0.1", Own.Port, a)); Says?.Invoke($"{who} left. You're back in your own water.");
        }
        void Swap(NetClient c) { var old = Client; Client = c; WorldNumber++; old.Dispose(); Switched?.Invoke(c); }

        /// <summary>A guest's progress is saved here, on their own PC, in the same file their own world reads.</summary>
        void Keep()
        {
            string j = unsaved; unsaved = null; saveIn = 3; if (j == null || save == null || !Guest) return;
            try { PlayerProfile.FromGuest(j).Save(save); } catch (IOException e) { Debug.LogWarning("[LVN] could not save progress: " + e.Message); }
        }

        public void Dispose() { if (disposed) return; Keep(); disposed = true; next?.Dispose(); Client.Dispose(); if (friends != null) friends.Joined -= OnJoined; Own.Dispose(); friends?.Dispose(); }
    }
}
