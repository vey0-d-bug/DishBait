using System;
using Leviathan.Core;
using Leviathan.Net;
using Leviathan.Steam;
using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>Friends: which world the player is in, and what the views do when that changes.</summary>
    public sealed partial class App
    {
        public Realm Realm { get; private set; }

        const string SteamKey = "steam.friends"; string playerName;
        /// <summary>Open to Steam friends right now.</summary>
        public bool SteamOn => Realm != null && Realm.Open;
        /// <summary>-nosteam is a hard off, and a test run never lets a friend walk in.</summary>
        public bool SteamAllowed => !Testing && !Has("-nosteam") && Server != null && !Dedicated;

        /// <summary>
        /// The player's own world. Steam is left alone unless the player switched it on in the menu, now or last time, or came in through a friend's
        /// invitation: while the game borrows Valve's test number, friends see "Spacewar" as soon as Steam is touched.
        /// </summary>
        void OpenRealm(string name, SectorId sector)
        {
            playerName = name; bool invited = Has("+connect") || Has("+connect_lobby"); if (invited && SteamAllowed) PlayerPrefs.SetInt(SteamKey, 1); var steam = SteamAllowed && (PlayerPrefs.GetInt(SteamKey, 0) == 1 || Has("-steamtest")) ? StartSteam() : null;
            Realm = new Realm(Server, steam, SeenAs(steam), Token(name), sector, DateTimeOffset.UtcNow.ToUnixTimeSeconds()); Realm.Says += s => Hud.Note(s, 5); Realm.Switched += OnWorld; Follow(Realm.Client);
        }
        string SeenAs(SteamFriendsNet steam) => steam != null && playerName == "Angler" ? steam.Name : playerName;
        SteamFriendsNet StartSteam()
        {
            var steam = SteamFriendsNet.Start(out string why); if (steam == null) { Hud.Note(why, 6); Debug.Log("[LVN] playing alone: " + why); return null; }
            Debug.Log("[LVN] Steam is on, open to friends"); if (Has("-steamtest")) Debug.Log("[LVN] Steam self-test " + steam.SelfTest()); return steam;
        }

        /// <summary>The menu switch. The choice is kept for the next launch.</summary>
        public void SetSteam(bool on)
        {
            if (!SteamAllowed || Realm == null || on == SteamOn || on && !Net.Ready) return; if (on) { var steam = StartSteam(); if (steam == null) return; Realm.OpenTo(steam, SeenAs(steam)); } else Realm.Shut();
            PlayerPrefs.SetInt(SteamKey, on ? 1 : 0); PlayerPrefs.Save();
        }

        void Follow(NetClient n)
        {
            Net = n; n.SectorChanged += OnSector; n.Announced += Hud.Banner; n.Noted += s => Hud.Note(s, 3.5f); n.Event += OnEvent; n.Event += (id, e) => Talk?.OnEvent(id, e);
            n.Lightning += (p, seed) => { if (Rig == null || Shots != null && Shots.HoldWeather) return; Rig.Lightning(p, Mathf.Clamp01(1500f / p.magnitude)); Fx.Bolt(Cam.transform.position + p, seed); Audio.Thunder(p.magnitude); };
        }

        /// <summary>Another world, usually the same map. Weather and clock can jump, so the picture dips to black while the views start over.</summary>
        void OnWorld(NetClient n) { Follow(n); error = null; Fade = 0; if (n.Ready) OnSector(n.World.Sector); }

        /// <summary>Takes away boats that left, draws the ropes, and marks a friend's boat that is near enough to tie up to.</summary>
        void TickRopes()
        {
            System.Collections.Generic.List<ushort> gone = null; foreach (var id in Boats.Keys) if (!Net.Boats.ContainsKey(id)) (gone ??= new()).Add(id); if (gone != null) foreach (var id in gone) { Destroy(Boats[id].gameObject); Boats.Remove(id); }
            foreach (var v in Boats.Values) v.Tied = v.FriendNear = false;
            foreach (var (id, t) in Net.Boats) { if (!Boats.TryGetValue(id, out var v)) continue; BoatView to = null; if (t.B.TiedTo != Wire.NoBoat && Boats.TryGetValue(t.B.TiedTo, out to)) v.Tied = to.Tied = true; v.ShowRopes(Assets, to); }
            var mine = Player.Boat; if (mine != null) foreach (var (id, t) in Net.Boats) if (id != mine.Id && t.B.Owner != 0 && Vector3.Distance(t.B.Pos, mine.transform.position) < 9) mine.FriendNear = true;
        }
    }
}
