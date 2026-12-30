using System;
using System.Collections;
using System.Linq;
using Leviathan.Core;
using Leviathan.Net;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace Leviathan.Tests
{
    /// <summary>A real server thread and two real clients over localhost sockets.</summary>
    public class NetSyncTests
    {
        NetServer server; NetClient a, b;
        static Bathymetry Bowl(float depth, float size) => Bathymetry.FromFunction(129, size, (x, z) => Mathf.Max(-depth, (Mathf.Sqrt(x * x + z * z) - size * 0.4f) * 0.25f));

        IEnumerator Until(Func<bool> done, float seconds, Action each = null) { float t = Time.realtimeSinceStartup + seconds; float last = Time.realtimeSinceStartup; while (!done()) { float now = Time.realtimeSinceStartup; Assert.Less(now, t, "timed out"); Assert.IsNull(a.Error); Assert.IsNull(b.Error); a.Update(now - last); b.Update(now - last); last = now; each?.Invoke(); yield return null; } }
        IEnumerator For(float seconds, Action each = null) { float end = Time.realtimeSinceStartup + seconds; return Until(() => Time.realtimeSinceStartup >= end, seconds + 5, each); }

        IEnumerator Boot(SectorId s, int bots = 0)
        {
            var w = new WorldServer(id => Bowl(id == SectorId.NordicFjord ? 120 : 20, id == SectorId.NordicFjord ? 2048 : 512), 77, 7.7f, 0.3f); if (bots > 0) AnglerBot.Populate(w, bots); server = new NetServer(w, 0); server.Start();
            a = new NetClient("127.0.0.1", server.Port, "Ada", Guid.NewGuid().ToString("N"), s); b = new NetClient("127.0.0.1", server.Port, "Bo", Guid.NewGuid().ToString("N"), s); yield return Until(() => a.Ready && b.Ready && a.UsingUdp && b.UsingUdp && a.Players.ContainsKey(b.Id) && b.Players.ContainsKey(a.Id), 10);
        }
        [TearDown] public void Down() { a?.Dispose(); b?.Dispose(); server?.Dispose(); a = b = null; server = null; }

        [UnityTest] public IEnumerator TwoClientsSeeTheSameWorld()
        {
            yield return Boot(SectorId.NordicFjord); yield return For(1.5f);
            Assert.AreEqual(a.SeaSeed, b.SeaSeed); Assert.That(a.SimTime, Is.EqualTo(b.SimTime).Within(0.08)); Assert.That(a.World.ClockSeconds, Is.EqualTo(b.World.ClockSeconds).Within(5)); Assert.AreEqual(a.World.Preset, b.World.Preset); Assert.AreEqual(6, a.Boats.Count, "four crews of AI anglers and a boat for each player"); Assert.AreNotEqual(a.Players[a.Id].B.Boat, b.Players[b.Id].B.Boat);
            // Same seed, wind and time give the same swell on both machines.
            var w = WeatherState.Of(a.World.Preset); var sa = new OceanFft(a.SeaSeed, w.WindSpeed, w.WindDirection); var sb = new OceanFft(b.SeaSeed, w.WindSpeed, w.WindDirection); sa.Evaluate(a.World.SimTime); sb.Evaluate(b.World.SimTime); for (int i = 0; i < 20; i++) Assert.AreEqual(sa.HeightAt(i * 9, i * 4), sb.HeightAt(i * 9, i * 4), 0.25f);
            foreach (var id in a.Boats.Keys) Assert.Less(Vector3.Distance(a.Boats[id].B.Pos, b.Boats[id].B.Pos), 0.6f);
        }

        [UnityTest] public IEnumerator CastAndBobberReachTheOtherClient()
        {
            yield return Boot(SectorId.AlpineLake); Vector3 pos = a.Players[a.Id].B.Pos; bool cast = true; Vector3 aim = Vector3.forward; void Send() => a.SendInput(cast, false, 0, aim, 0.5f, false, pos, 0, 0, 0);
            yield return Until(() => b.Players[a.Id].B.State == AnglerState.ChargingCast, 5, Send); yield return For(0.6f, Send); cast = false; yield return Until(() => b.Players[a.Id].B.State == AnglerState.LureInWater, 8, Send); yield return For(0.3f, Send);
            Assert.AreEqual(AnglerState.LureInWater, a.Self.State); Assert.Less(Vector3.Distance(a.Self.Lure, b.Players[a.Id].B.Lure), 0.4f); Assert.Greater(Vector3.Distance(b.Players[a.Id].B.Lure, pos), 6f);
        }

        [UnityTest] public IEnumerator WalkingWeatherAndTravelAreShared()
        {
            yield return Boot(SectorId.AlpineLake); Vector3 p = a.Players[a.Id].B.Pos, start = p; yield return For(1f, () => { p += Vector3.back * Time.deltaTime * 2f; a.SendInput(false, false, 0, Vector3.back, 0.5f, true, p, 180, 0, 0); }); yield return For(0.3f);
            Vector3 seen = b.Players[a.Id].B.Pos; Assert.Greater(Vector3.Distance(seen, start), 0.5f); Assert.Less(Vector3.Distance(seen, a.Players[a.Id].B.Pos), 0.3f);
            a.Director((int)WeatherPreset.Rain, 18f); yield return Until(() => b.World.Preset == WeatherPreset.Rain && Mathf.Abs((float)(b.World.ClockSeconds % 86400 / 3600) - 18f) < 0.2f, 5);
            a.Travel(SectorId.TimberlineMarina); yield return Until(() => a.World.Sector == SectorId.TimberlineMarina && !b.Players.ContainsKey(a.Id), 5); Assert.AreEqual(SectorId.TimberlineMarina, b.Party.First(x => x.Id == a.Id).Sector);
        }

        [UnityTest] public IEnumerator BroadcastsAndBotsReachBothClients()
        {
            yield return Boot(SectorId.AlpineLake, 16); int heardA = 0, heardB = 0; a.Caught += (_, _) => heardA++; b.Caught += (_, _) => heardB++; yield return For(1.2f); Assert.That(a.World.Online, Is.InRange(17, 18), "two people and 16 AI anglers, one of whom makes room for the second person"); Assert.GreaterOrEqual(a.Party.Count, 4); Assert.AreEqual(a.Market.PricePerKg(SpeciesId.LakeChar), b.Market.PricePerKg(SpeciesId.LakeChar), 1f);
            a.SetGear(new Loadout(1, 0, 0, 2)); yield return Until(() => a.Profile.Gear.Lure == 2 && b.Players[a.Id].B.Gear.Lure == 2, 5); a.SetGear(Loadout.Offshore); yield return For(0.4f); Assert.AreEqual(2, a.Profile.Gear.Lure, "gear that is not owned must be refused");
        }
    }
}
