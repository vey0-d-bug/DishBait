using System.IO;
using Leviathan.Core;
using UnityEngine;

namespace Leviathan.Net
{
    /// <summary>What a player brings into a world: who they are, and, when they come from another world, their progress, their place, their boat and the fish they are fighting.</summary>
    public sealed class Arrival
    {
        public string Name = "Angler", Token = "", Profile; public SectorId Sector;
        public bool HasPlace, OnBoat, Anchored, HasFight; public Vector3 Pos, Deck, BoatPos, AnchorAt, FishPos; public float Yaw, BoatYaw, Kg, Hue, Stamina, LineOut; public SpeciesId Species;

        public void Write(BinaryWriter w)
        {
            w.Write(Name ?? ""); w.Write(Token ?? ""); w.Write((byte)Sector); w.Write((byte)((Profile != null ? 1 : 0) | (HasPlace ? 2 : 0) | (OnBoat ? 4 : 0) | (Anchored ? 8 : 0) | (HasFight ? 16 : 0)));
            if (Profile != null) w.Write(Profile); if (HasPlace) { w.Put(Pos); w.Write(Yaw); } if (OnBoat) { w.Put(Deck); w.Put(BoatPos); w.Write(BoatYaw); } if (Anchored) w.Put(AnchorAt);
            if (HasFight) { w.Write((byte)Species); w.Write(Kg); w.Write(Hue); w.Write(Stamina); w.Write(LineOut); w.Put(FishPos); }
        }

        /// <summary>Anything that is not a sane number drops that part, and the player arrives at the usual place.</summary>
        public static Arrival Read(BinaryReader r)
        {
            var a = new Arrival { Name = r.ReadString(), Token = r.ReadString() }; int s = r.ReadByte(), f = r.ReadByte(); a.Sector = s < SectorInfo.Count ? (SectorId)s : SectorId.AlpineLake; if ((f & 1) != 0) a.Profile = r.ReadString();
            if ((f & 2) != 0) { a.Pos = r.V3(); a.Yaw = r.ReadSingle(); a.HasPlace = s < SectorInfo.Count && Wire.Finite(a.Pos) && Near(a.Yaw, 1e5f); }
            if ((f & 4) != 0) { a.Deck = r.V3(); a.BoatPos = r.V3(); a.BoatYaw = r.ReadSingle(); a.OnBoat = a.HasPlace && Wire.Finite(a.Deck) && Wire.Finite(a.BoatPos) && Near(a.BoatYaw, 1e5f); }
            if ((f & 8) != 0) { a.AnchorAt = r.V3(); a.Anchored = a.OnBoat && Wire.Finite(a.AnchorAt); }
            if ((f & 16) != 0) { int k = r.ReadByte(); a.Species = (SpeciesId)k; a.Kg = r.ReadSingle(); a.Hue = r.ReadSingle(); a.Stamina = r.ReadSingle(); a.LineOut = r.ReadSingle(); a.FishPos = r.V3(); a.HasFight = a.HasPlace && k < Core.Species.All.Length && Near(a.Kg, 1e4f) && Near(a.Hue, 2) && Near(a.Stamina, 2) && Near(a.LineOut, 1e3f) && Wire.Finite(a.FishPos); }
            return a;
        }
        static bool Near(float v, float limit) => Mathf.Abs(v) <= limit; // false for NaN too
    }
}
