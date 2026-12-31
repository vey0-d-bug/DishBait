using System;
using System.Collections.Generic;
using System.IO;
using Leviathan.Core;
using UnityEngine;

namespace Leviathan.Net
{
    /// <summary>Who fishes the Jersey reef with the reef simulation on their own PC, and which of them, the keeper, runs the free fish and the AI anglers.</summary>
    public sealed class ReefRoster { public uint Keeper, Reign; public readonly List<uint> People = new(); public readonly HashSet<uint> Bots = new(); }

    /// <summary>One thing the server passed on: a message from another player's PC, or a new roster. They stay in one queue, because their order counts.</summary>
    public struct ReefNote { public uint From; public byte[] Data; public ReefRoster Roster; }

    /// <summary>
    /// The server's side of a shared reef. It keeps the roster, books catches, and passes messages from one player's PC to another without reading them. It simulates none of the new fish itself.
    /// The first who comes is the keeper. When the keeper goes, the next in line takes over.
    /// </summary>
    public sealed class ReefRoom
    {
        /// <summary>Addresses for a message, the same as in ReefShare: all others, or whoever is the keeper now.</summary>
        public const uint Everyone = 0, Keeper = 0xFFFFFFFE; public const int MostMail = 40000, MostFast = 1150;
        /// <summary>A keeper that says nothing for this long, in seconds, while others wait, has to make room for the next.</summary>
        public const double Patience = 6;
        readonly WorldServer world; readonly ReefRoster now = new(); uint last; double heard; readonly HashSet<uint> bots = new(); readonly Dictionary<uint, double> said = new(); bool changed;
        public ReefRoster Now => now;
        public ReefRoom(WorldServer w) { world = w; now.Reign = (uint)new System.Random().Next(1, 3000); /* so that a fish carried over from another world hardly ever meets its own number */ }
        public bool Has(uint id) => now.People.Contains(id);

        /// <summary>A player's PC takes over a rod, or gives it back: the player's own, or as the keeper that of an AI angler.</summary>
        public void Run(ServerPlayer by, uint angler, bool on, double time)
        {
            if (angler != by.Id) { if (by.Id == now.Keeper && world.Players.TryGetValue(angler, out var bot) && bot.IsBot && bot.Sector == SectorId.JerseyReef) bot.Session.RunElsewhere(on); return; }
            if (on == Has(angler) || on && by.Sector != SectorId.JerseyReef) return; by.Session.RunElsewhere(on); said.Remove(angler); if (on) now.People.Add(angler); else now.People.Remove(angler); changed = true; if (on && now.People.Count <= 2) heard = time; /* alone it had nobody to talk to */ Choose(time);
        }
        /// <summary>True when everybody has to be told about the roster.</summary>
        public bool Step(double time)
        {
            for (int i = now.People.Count - 1; i >= 0; i--) { uint id = now.People[i]; bool here = world.Players.TryGetValue(id, out var p) && p.Sector == SectorId.JerseyReef; if (here) continue; p?.Session.RunElsewhere(false); said.Remove(id); now.People.RemoveAt(i); changed = true; }
            if (now.People.Count > 1 && now.Keeper != 0 && time - heard > Patience) { Debug.LogWarning($"[server] the reef keeper {now.Keeper} is silent, the next one takes over"); now.People.Remove(now.Keeper); now.People.Add(now.Keeper); changed = true; }
            Choose(time); if (now.People.Count == 0) { changed = false; return false; }
            bots.Clear(); foreach (var p in world.Players.Values) if (p.IsBot && p.Sector == SectorId.JerseyReef && p.BoatId >= 0) bots.Add(p.Id); if (!bots.SetEquals(now.Bots)) { now.Bots.Clear(); now.Bots.UnionWith(bots); changed = true; } bool tell = changed; changed = false; return tell;
        }
        void Choose(double time)
        {
            uint k = now.People.Count > 0 ? now.People[0] : 0; if (k == now.Keeper) return; now.Keeper = k; heard = time; changed = true; foreach (var p in world.Players.Values) if (p.IsBot && p.Session.Elsewhere) p.Session.RunElsewhere(false); // the next keeper asks for them again
            if (k != 0 && k != last) { last = k; now.Reign++; } // somebody who comes back to an empty reef finds their own fish again
        }
        public void Heard(uint from, double time) { if (from == now.Keeper) heard = time; }
        bool Speaks(ServerPlayer by, uint angler, out ServerPlayer p) => world.Players.TryGetValue(angler, out p) && p.Session.Elsewhere && (angler == by.Id ? Has(angler) : p.IsBot && by.Id == now.Keeper);

        /// <summary>What a rod looks like, for everybody who only sees it.</summary>
        public void Rod(ServerPlayer by, BinaryReader r)
        {
            uint angler = r.ReadUInt32(); double at = r.ReadDouble(); var rod = RodOf(r); if (!Speaks(by, angler, out var p) || !double.IsFinite(at) || said.TryGetValue(angler, out double was) && at <= was && was - at < 5 || !Wire.Finite(rod.Lure) || !Wire.Finite(rod.LureVel) || !Wire.Finite(rod.Tip) || !Wire.Finite(rod.Butt) || !Wire.Finite(rod.RodDir) || !float.IsFinite(rod.LineOut + rod.TensionN + rod.DragSlip) || rod.State is not (AnglerState.Idle or AnglerState.Flight or AnglerState.LureInWater or AnglerState.Fighting)) return; said[angler] = at; p.Session.Repeat(rod);
        }
        /// <summary>A fish came aboard. The PC that ran the fight is believed about it, within what the kind can weigh.</summary>
        public bool Catch(ServerPlayer by, uint angler, SpeciesId species, float kg)
        {
            if (!Speaks(by, angler, out var p) || !float.IsFinite(kg) || (int)species >= Species.All.Length) return false; var d = Species.Get(species); if (d.IsBoss || Array.IndexOf(d.Sectors, SectorId.JerseyReef) < 0) return false; p.Session.LandElsewhere(Ecosystem.Guest(d, Mathf.Clamp(kg, d.MinKg, d.MaxKg))); return true;
        }
        /// <summary>Who gets a message with this address.</summary>
        public bool Goes(uint from, uint to, uint player) => player != from && Has(player) && (to == Everyone || to == player || to == Keeper && player == now.Keeper);

        // ---- how it is written -------------------------------------------------------------------------------------------

        public void Write(BinaryWriter w) { w.Write(now.Keeper); w.Write(now.Reign); w.Write((byte)now.People.Count); foreach (uint id in now.People) w.Write(id); w.Write((byte)Math.Min(255, now.Bots.Count)); int n = 0; foreach (uint id in now.Bots) if (n++ < 255) w.Write(id); }
        public static ReefRoster Read(BinaryReader r) { var o = new ReefRoster { Keeper = r.ReadUInt32(), Reign = r.ReadUInt32() }; for (int n = r.ReadByte(); n > 0; n--) o.People.Add(r.ReadUInt32()); for (int n = r.ReadByte(); n > 0; n--) o.Bots.Add(r.ReadUInt32()); return o; }
        public static void Put(BinaryWriter w, in RodReport r) { w.Write((byte)r.State); w.Put(r.Lure); w.PutHalf(r.LureVel.x); w.PutHalf(r.LureVel.y); w.PutHalf(r.LureVel.z); w.Put(r.Tip); w.Put(r.Butt); w.PutHalf(r.RodDir.x); w.PutHalf(r.RodDir.y); w.PutHalf(r.RodDir.z); w.Write(r.LineOut); w.Write(r.TensionN); w.Write(r.DragSlip); w.Write((byte)((r.Wet ? 1 : 0) | (r.OnBottom ? 2 : 0))); }
        static RodReport RodOf(BinaryReader r) { var o = new RodReport { State = (AnglerState)r.ReadByte(), Lure = r.V3(), LureVel = new Vector3(r.Half(), r.Half(), r.Half()), Tip = r.V3(), Butt = r.V3(), RodDir = new Vector3(r.Half(), r.Half(), r.Half()), LineOut = r.ReadSingle(), TensionN = r.ReadSingle(), DragSlip = r.ReadSingle() }; byte f = r.ReadByte(); o.Wet = (f & 1) != 0; o.OnBottom = (f & 2) != 0; return o; }
    }
}
