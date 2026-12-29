using System;
using System.Collections.Generic;
using Leviathan.Net;
using Steamworks;
using UnityEngine;

namespace Leviathan.Steam
{
    /// <summary>
    /// Everything the game asks of Steam: which friends are playing and where, letting them in, and connecting to them.
    /// Call it from the main thread. Links it hands out may be used from any one thread.
    /// </summary>
    public sealed class SteamFriendsNet : IFriendsNet
    {
        /// <summary>Valve's public test game. The game shows up as "Spacewar" on Steam until it has a number of its own.</summary>
        public const uint TestAppId = 480; const string Key = "lvn"; const int Port = 7;
        public ulong Id { get; private set; } public string Name { get; private set; }
        /// <summary>Asked for every caller who is a friend. The game says no while it is full or on its way to another world.</summary>
        public Func<ulong, bool> MayJoin { get; set; } public event Action<Link> Joined;
        readonly Dictionary<uint, SteamLink> links = new(); readonly Dictionary<uint, ulong> dialing = new(); readonly Callback<SteamNetConnectionStatusChangedCallback_t> onStatus; HSteamListenSocket listen; string published; float askTimer; Action<Link, string> dialled; bool disposed;
        readonly SteamNetworkingConfigValue_t[] options =
        {
            Int(ESteamNetworkingConfigValue.k_ESteamNetworkingConfig_TimeoutConnected, 6000), Int(ESteamNetworkingConfigValue.k_ESteamNetworkingConfig_TimeoutInitial, 8000), Int(ESteamNetworkingConfigValue.k_ESteamNetworkingConfig_SendBufferSize, 2 << 20),
        };
        static SteamNetworkingConfigValue_t Int(ESteamNetworkingConfigValue k, int v) => new() { m_eValue = k, m_eDataType = ESteamNetworkingConfigDataType.k_ESteamNetworkingConfig_Int32, m_val = new SteamNetworkingConfigValue_t.OptionValue { m_int32 = v } };

        /// <summary>Null when Steam is not running. The game then plays alone, and why says what is missing.</summary>
        public static SteamFriendsNet Start(out string why)
        {
            why = null;
            try
            {
                if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("SteamAppId")) && !System.IO.File.Exists("steam_appid.txt")) Environment.SetEnvironmentVariable("SteamAppId", TestAppId.ToString());
                if (!Packsize.Test() || !DllCheck.Test()) { why = "The Steam files do not match this build."; return null; }
                var r = SteamAPI.InitEx(out string msg); if (r != ESteamAPIInitResult.k_ESteamAPIInitResult_OK) { why = r == ESteamAPIInitResult.k_ESteamAPIInitResult_NoSteamClient ? "Start Steam to fish with friends." : "Steam did not start: " + msg; return null; }
                return new SteamFriendsNet();
            }
            catch (Exception e) when (e is DllNotFoundException or BadImageFormatException or EntryPointNotFoundException) { why = "The Steam files are missing from this build."; return null; }
        }

        SteamFriendsNet()
        {
            Id = SteamUser.GetSteamID().m_SteamID; Name = SteamFriends.GetPersonaName(); SteamNetworkingUtils.InitRelayNetworkAccess();
            onStatus = Callback<SteamNetConnectionStatusChangedCallback_t>.Create(OnStatus); listen = SteamNetworkingSockets.CreateListenSocketP2P(Port, options.Length, options);
        }

        public void Update(float dt)
        {
            SteamAPI.RunCallbacks(); askTimer -= dt; if (askTimer > 0) return; askTimer = 5;
            foreach (var f in Playing()) SteamFriends.RequestFriendRichPresence(new CSteamID(f));
        }

        IEnumerable<ulong> Playing()
        {
            var me = SteamUtils.GetAppID(); int n = SteamFriends.GetFriendCount(EFriendFlags.k_EFriendFlagImmediate);
            for (int i = 0; i < n; i++) { var f = SteamFriends.GetFriendByIndex(i, EFriendFlags.k_EFriendFlagImmediate); if (SteamFriends.GetFriendGamePlayed(f, out var g) && g.m_gameID.AppID() == me) yield return f.m_SteamID; }
        }
        /// <summary>Tells friends where the player is. Steam limits how often this may change, so it is only sent when it does.</summary>
        public void Publish(in Beacon b) { string s = b.ToString(); if (s != published && SteamFriends.SetRichPresence(Key, s)) published = s; }
        public List<Beacon> Friends() { var l = new List<Beacon>(); foreach (var f in Playing()) if (Beacon.TryParse(f, SteamFriends.GetFriendRichPresence(new CSteamID(f), Key), out var b)) l.Add(b); return l; }
        public string NameOf(ulong id) => SteamFriends.GetFriendPersonaName(new CSteamID(id));

        /// <summary>Calls back once: with a working connection, or with null and the reason. Only one call can be under way.</summary>
        public void Connect(ulong host, Action<Link, string> done)
        {
            if (dialled != null) { done(null, "Already connecting."); return; }
            var who = new SteamNetworkingIdentity(); who.SetSteamID(new CSteamID(host)); dialled = done; var c = SteamNetworkingSockets.ConnectP2P(ref who, Port, options.Length, options);
            if (c == HSteamNetConnection.Invalid) { dialled = null; done(null, "Steam could not start the connection."); return; } dialing[c.m_HSteamNetConnection] = host;
        }

        void OnStatus(SteamNetConnectionStatusChangedCallback_t e)
        {
            var c = e.m_hConn; uint k = c.m_HSteamNetConnection; ulong who = e.m_info.m_identityRemote.GetSteamID().m_SteamID; bool incoming = e.m_info.m_hListenSocket != HSteamListenSocket.Invalid;
            switch (e.m_info.m_eState)
            {
                case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connecting:
                    if (!incoming) break;
                    bool friend = SteamFriends.HasFriend(new CSteamID(who), EFriendFlags.k_EFriendFlagImmediate);
                    if (!friend || MayJoin == null || !MayJoin(who) || SteamNetworkingSockets.AcceptConnection(c) != EResult.k_EResultOK) SteamNetworkingSockets.CloseConnection(c, 0, "not now", false); break;
                case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_Connected:
                    {
                        if (links.ContainsKey(k)) break; if (!incoming && !dialing.TryGetValue(k, out who)) break; var l = links[k] = new SteamLink(c, who);
                        if (incoming) Joined?.Invoke(l); else { dialing.Remove(k); var d = dialled; dialled = null; d?.Invoke(l, null); } break;
                    }
                case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ClosedByPeer:
                case ESteamNetworkingConnectionState.k_ESteamNetworkingConnectionState_ProblemDetectedLocally:
                    if (links.Remove(k, out var old)) old.Close(); else SteamNetworkingSockets.CloseConnection(c, 0, null, false);
                    if (dialing.Remove(k)) { var d = dialled; dialled = null; d?.Invoke(null, e.m_info.m_szEndDebug); } break;
            }
        }

        /// <summary>Sends messages through Steam's own code from this PC to itself: 200 events, a big one, and 200 positions. Checks everything but the road between two homes.</summary>
        public string SelfTest()
        {
            var me = new SteamNetworkingIdentity(); me.SetSteamID(new CSteamID(Id)); if (!SteamNetworkingSockets.CreateSocketPair(out var x, out var y, true, ref me, ref me)) return "FAILED: Steam gave no test connection";
            using var a = new SteamLink(x, Id); using var b = new SteamLink(y, Id); int events = 0, fast = 0, big = 0; bool order = true; var clock = System.Diagnostics.Stopwatch.StartNew(); var blob = new string('x', 100000);
            for (int i = 0; i < 200; i++) { int k = i; a.Send(Msg.Event, w => w.Write(k)); a.SendFast(Msg.World, w => w.Write(k)); } a.Send(Msg.Profile, w => w.Write(blob));
            while (clock.ElapsedMilliseconds < 5000 && big == 0 && !b.Closed) { SteamAPI.RunCallbacks(); b.Poll((m, r) => { if (m == Msg.Event) order &= r.ReadInt32() == events++; else if (m == Msg.Profile) big = r.ReadString().Length; else fast++; }); System.Threading.Thread.Sleep(2); }
            return $"{(order && events == 200 && big == blob.Length && fast > 0 ? "OK" : "FAILED")}: {events} of 200 events in order {order}, {fast} of 200 positions, big message {big} of {blob.Length}, {clock.ElapsedMilliseconds} ms";
        }

        public void Dispose()
        {
            if (disposed) return; disposed = true; bool talking = links.Count > 0; foreach (var l in links.Values) l.Close(); links.Clear(); if (talking) System.Threading.Thread.Sleep(150); /* friends learn at once that this game is closing */ foreach (var k in dialing.Keys) SteamNetworkingSockets.CloseConnection(new HSteamNetConnection(k), 0, null, false); dialing.Clear();
            SteamNetworkingSockets.CloseListenSocket(listen); SteamFriends.ClearRichPresence(); onStatus.Dispose(); SteamAPI.Shutdown();
        }
    }
}
