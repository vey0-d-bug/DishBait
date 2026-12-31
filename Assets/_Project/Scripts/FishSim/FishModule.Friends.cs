using System;
using System.Runtime.InteropServices;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.FishSim
{
    /// <summary>What a friend's PC has to know about a fish to show it: where it is, how it moves and what it looks like doing it. Nothing of what it wants or remembers.</summary>
    public struct SeenFish
    {
        public uint Id, AnglerId; public ushort Species; public FishActivity Activity; public HookContact Contact; public byte LastRuns; public bool HasBones, HasGaze; public float Kg; public float3 Pos, Vel, Forward, Up, Gaze; public float TailHz, TailPhase, Swing, Bend, Bury, Jaw, White;
    }

    /// <summary>
    /// Fish that several PCs share. One PC runs all free fish. It hands a fish over whole when it takes a friend's bait (Pack, Adopt) and gets it back the same way.
    /// In between, and for every free fish near a friend, the other PCs are shown the fish: Mirror takes what they are told, and Follow moves it on until the next word.
    /// A mirrored fish thinks nothing and feels nothing, but it is drawn, bumped into and found by the sonar like any other.
    /// </summary>
    public sealed partial class FishModule
    {
        /// <summary>A free fish that nobody has told about for this long is out of sight, seconds.</summary>
        public const double Forget = 2.0;
        const double Coast = 0.7; // a fish swims on this long without news
        const float Settle = 0.12f, Jump = 1.5f; // seconds in which a wrong guess is put right; m beyond which the fish is simply put there

        /// <summary>The PC with the free fish was heard just now. While it says nothing at all, the fish it told about stay in place, so that they are still there for whoever takes over.</summary>
        public void KeeperSpoke(double now) => word = now; double word;
        /// <summary>Ids of new fish count up from here. Each PC that takes over the free fish begins a range of its own, so no number is ever given twice.</summary>
        public void StartIds(uint from) => nextId = Math.Max(1, from);
        /// <summary>This PC has another player number now, so its fish carry that one.</summary>
        public void Renumber(uint was, uint now) { foreach (var a in fish) if (a.F.RunByPlayer == was) a.F.RunByPlayer = now; else if (a.F.RunByPlayer == now) { a.Thought = 0; a.HeardTo = soundSeen; a.F.BaitToken = 0; a.Want = new Intent { Activity = a.F.Activity, HugBottom = true }; } }
        /// <summary>How many fish this PC runs, and how many it is only shown.</summary>
        public void CountRun(out int mine, out int shown) { mine = shown = 0; foreach (var a in fish) if (Mine(a)) mine++; else shown++; }
        public bool Knows(uint id) => byId.ContainsKey(id);
        public bool Runs(uint id) => byId.TryGetValue(id, out var a) && Mine(a);

        /// <summary>
        /// A fish comes from another PC, and from now on this one runs it. shift is what to add to that PC's clock to get this one's, and move how far to put the fish aside, so that the bait in its mouth is where this PC has it.
        /// </summary>
        public bool Adopt(ReadOnlySpan<byte> packed, double shift, float3 move)
        {
            if (!math.isfinite(math.csum(move)) || !Unpack(packed)) return false; var a = byId[Peek(packed).Id]; ref var f = ref a.F; f.RunByPlayer = world.Session.LocalPlayer; f.Clock += shift; f.HookedAt += shift; foreach (ref var m in f.Memories) m.When += shift;
            f.Pos += move; a.Bones.Pos += (double3)move; a.Last.Centre += move; a.Last.Mouth += move; a.Thought = 0; a.HeardTo = soundSeen; a.Sawed = a.Bitten = a.Knocked = 0; a.Curl = null; a.Pose = a.PosePrev = PoseOf(a); return true;
        }
        /// <summary>Packs a fish and stops running it. From here on this PC only shows it.</summary>
        public int HandOver(uint id, uint toPlayer, double now, Span<byte> into) { int n = Pack(id, toPlayer, into); if (n > 0) Watch(byId[id], now); return n; }
        void Watch(Agent a, double now) { a.SeenAt = now; a.SaidAt = double.MinValue; a.Truth = a.F.Pos; a.Slip = default; a.Ahead = a.F.Forward; a.Above = a.F.Up; a.Curl = null; }
        /// <summary>The next fish of this PC that is on nobody's hook, for a PC that only runs its own angler's fish and has to give it back. at goes from call to call, starting at 0.</summary>
        public bool NextFree(ref int at, out uint id) { while (at < fish.Count) { var a = fish[at++]; if (Mine(a) && !a.HasBones) { id = a.F.Id; return true; } } id = 0; return false; }
        /// <summary>The player who ran these fish is gone. They come off the hook where they were last seen.</summary>
        public int TakeBack(uint player, double now) { int n = 0; foreach (var a in fish) if (a.F.RunByPlayer == player) { a.F.RunByPlayer = world.Session.LocalPlayer; a.Thought = 0; a.HeardTo = soundSeen; if (a.HasBones) LetGo(a, now); n++; } return n; }
        /// <summary>It took the bait, but by the time this PC heard of it the bait was somewhere else. It has nothing in its mouth.</summary>
        public void Spit(uint id, double now) { if (byId.TryGetValue(id, out var a) && Mine(a) && a.HasBones) LetGo(a, now); }
        /// <summary>Forgets every fish that is only shown, except those on a friend's hook.</summary>
        public void ForgetShown() { for (int i = fish.Count - 1; i >= 0; i--) if (!Mine(fish[i]) && !fish[i].HasBones) { byId.Remove(fish[i].F.Id); fish.RemoveAt(i); } }

        // ---- all free fish at once, when another PC takes over -----------------------------------------------------------

        static readonly unsafe int Free = sizeof(Packet) - sizeof(SpineState) - sizeof(SpineOutput);
        /// <summary>Bytes of a free fish: the packet without the skeleton that it has only on a hook.</summary>
        public static int FreeBytes => Free;
        /// <summary>Packs up to as many free fish as fit, starting with number at, and returns how many. Afterwards at is the number to go on with. These fish stay here as well.</summary>
        public unsafe int PackFree(ref int at, Span<byte> into)
        {
            int n = 0; for (; at < fish.Count && (n + 1) * Free <= into.Length; at++) { var a = fish[at]; if (!Mine(a) || a.HasBones) continue; var p = new Packet { Mark = Mark, Core = a.F }; p.Core.RunByPlayer = 0; MemoryMarshal.AsBytes(MemoryMarshal.CreateReadOnlySpan(ref p, 1))[..Free].CopyTo(into[(n * Free)..]); n++; } return n;
        }
        public unsafe int AdoptFree(ReadOnlySpan<byte> from, double shift)
        {
            int n = 0; Span<byte> whole = stackalloc byte[sizeof(Packet)]; for (int at = 0; at + Free <= from.Length; at += Free) { whole.Clear(); from.Slice(at, Free).CopyTo(whole); if (Adopt(whole, shift, default)) n++; } return n;
        }

        // ---- showing -----------------------------------------------------------------------------------------------------

        /// <summary>Every fish that this PC runs, as others may see it.</summary>
        public int CopyRun(Span<SeenFish> into)
        {
            int n = 0; foreach (var a in fish)
            {
                if (!Mine(a)) continue; if (n == into.Length) break; ref var f = ref a.F;
                into[n++] = new SeenFish { Id = f.Id, AnglerId = a.HasBones ? f.AnglerId : 0, Species = f.Species, Activity = f.Activity, Contact = a.HasBones ? f.Contact : HookContact.None, LastRuns = f.LastRuns, HasBones = a.HasBones, HasGaze = f.BaitToken != 0 && !a.HasBones, Kg = f.Kg, Pos = f.Pos, Vel = f.Vel, Forward = f.Forward, Up = f.Up, Gaze = f.BaitAt, TailHz = f.TailHz, TailPhase = f.TailPhase, Swing = a.HasBones ? (float)a.Bones.Swing : f.Swing, Bend = a.HasBones ? (float)a.Bones.Bend : f.Bend, Bury = f.Bury, Jaw = f.Jaw, White = f.White };
            }
            return n;
        }

        /// <summary>
        /// Another PC says how one of its fish is doing. player is whose PC runs it, said that PC's clock, so that news which was overtaken on the way is dropped. joints is empty for a free fish.
        /// False when it means nothing here: an unknown kind, an old message, or a fish that this PC runs itself.
        /// </summary>
        public unsafe bool Mirror(in SeenFish s, ReadOnlySpan<float> joints, uint player, double said, double now)
        {
            var kind = FishSpecies.Get(s.Species); if (kind == null || player == world.Session.LocalPlayer || !math.isfinite(math.csum(s.Pos + s.Vel + s.Forward + s.Up) + s.Kg) || s.Kg <= 0f || math.lengthsq(s.Vel) > 900f) return false;
            bool fresh = !byId.TryGetValue(s.Id, out var a); if (!fresh && (Mine(a) || a.F.RunByPlayer == player && said <= a.SaidAt)) return false;
            if (fresh) { Add(kind, s.Kg, s.Pos, s.Id * 2654435761u + 77u, s.Id); a = byId[s.Id]; a.Want = new Intent { Activity = s.Activity, HugBottom = true }; }
            ref var f = ref a.F; bool bones = s.HasBones && joints.Length >= SpineShape.N; f.RunByPlayer = player; f.AnglerId = s.AnglerId; f.Contact = s.Contact; f.LastRuns = s.LastRuns; f.Activity = s.Activity; f.Vel = s.Vel; f.TailHz = s.TailHz; f.TailPhase = s.TailPhase; f.Swing = s.Swing; f.Bend = s.Bend; f.Bury = s.Bury; f.Jaw = s.Jaw; f.White = s.White; f.BaitAt = s.Gaze; f.BaitToken = s.HasGaze ? 1u : 0u;
            a.SeenAt = now; a.SaidAt = said; a.Truth = s.Pos; a.Slip = fresh ? default : f.Pos - s.Pos; if (math.lengthsq(a.Slip) > Jump * Jump) { a.Slip = default; fresh = true; } a.Ahead = math.normalizesafe(s.Forward, f.Forward); a.Above = math.normalizesafe(s.Up, f.Up); if (fresh) { f.Forward = a.Ahead; f.Up = a.Above; f.Pos = s.Pos; }
            if (bones) { a.Bones.Swing = s.Swing; a.Bones.Bend = s.Bend; if (!a.HasBones || a.Curl == null) { a.Curl = new float[SpineShape.N]; for (int i = 0; i < SpineShape.N; i++) a.Bones.Q[i] = joints[i]; } joints[..SpineShape.N].CopyTo(a.Curl); } a.HasBones = bones; Carry(a); if (fresh) a.Pose = a.PosePrev = PoseOf(a); return true;
        }

        /// <summary>Moves the fish that other PCs run on to now.</summary>
        unsafe void Follow(double time, float dt)
        {
            float keep = math.exp(-dt / Settle); bool host = world.Session.LocalPlayer == 0;
            for (int i = fish.Count - 1; i >= 0; i--)
            {
                var a = fish[i]; if (Mine(a)) continue; double old = time - a.SeenAt; ref var f = ref a.F; a.Near = false;
                if ((f.RunByPlayer == 0 ? word - a.SeenAt : old) > Forget && !(host && a.HasBones)) { byId.Remove(f.Id); fish.RemoveAt(i); continue; } // the PC with the free fish never loses one that a friend is fighting: it comes back when the friend leaves
                if (old < Coast) a.Truth += f.Vel * dt; else f.Vel = default; a.Slip *= keep; f.Pos = a.Truth + a.Slip; f.Forward = math.normalizesafe(math.lerp(a.Ahead, f.Forward, keep), a.Ahead); f.Up = math.normalizesafe(math.lerp(a.Above, f.Up, keep), a.Above); f.TailPhase = math.fmod(f.TailPhase + dt * f.TailHz * 2f * math.PI, 2f * math.PI);
                if (a.HasBones && a.Curl != null) for (int j = 0; j < SpineShape.N; j++) a.Bones.Q[j] = math.lerp(a.Curl[j], (float)a.Bones.Q[j], keep); Carry(a);
            }
        }
        /// <summary>A shown fish has no forces on it, but where its mouth and middle are is still asked for.</summary>
        static void Carry(Agent a) { ref var f = ref a.F; a.Last.Centre = f.Pos; a.Last.Velocity = a.Last.MouthVelocity = f.Vel; a.Last.Forward = f.Forward; a.Last.Up = f.Up; a.Last.Mouth = f.Pos + f.Forward * (a.Kind.MouthAt * f.Length); }

        /// <summary>The fish on a friend's hook, for drawing it in that friend's net. inside: it lies in the bag.</summary>
        public bool TryGetShown(uint anglerId, bool inside, out HookedView v)
        {
            foreach (var a in fish) if (a.HasBones && !Mine(a) && a.F.AnglerId == anglerId && OnHook(a.F.Contact)) { View(a, out v); if (inside) v.Hold = new NetHold { Head = true, Middle = true, Tail = true }; return true; } v = default; return false;
        }
    }
}
