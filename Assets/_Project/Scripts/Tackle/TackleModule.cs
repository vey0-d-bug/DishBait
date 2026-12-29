using System;
using System.Collections.Generic;
using Leviathan.Contracts;
using Unity.Mathematics;

namespace Leviathan.Tackle
{
    /// <summary>
    /// Workstream 02 of ADR-001: every rod this PC runs. That is the local player's own, in full, and on the host also the AI anglers', in Light detail.
    /// Rods of other players run on their PCs; their lure and rig arrive through the network layer.
    /// </summary>
    public sealed class TackleModule : ISimModule, ITackleReadout, ILineCurveSource, IRenderInstanceSource, IAcousticProxySource, IDisposable
    {
        readonly ITackleContext ctx; readonly ISolidField solids; readonly List<TackleSim> rods = new List<TackleSim>(); readonly AnglerSeat[] seats = new AnglerSeat[64]; uint world; bool started; int micro;
        public TackleModule(ITackleContext context, ISolidField solidThings = null) { ctx = context; solids = solidThings; }
        public SimLoops Loops => SimLoops.Micro | SimLoops.Meso | SimLoops.Odor | SimLoops.Frame;

        /// <summary>Gives an angler tackle. Nothing is simulated for an angler without it. Light is for AI anglers. False while the rig is out.</summary>
        public bool Equip(uint anglerId, TackleSetup setup, bool light = false)
        {
            var had = Find(anglerId); if (had != null && had.Light == light) return had.Equip(setup); if (had != null) Remove(anglerId); rods.Add(new TackleSim(anglerId, setup, light)); return true;
        }
        public void Remove(uint anglerId) { int i = rods.FindIndex(r => r.AnglerId == anglerId); if (i < 0) return; rods[i].Dispose(); rods.RemoveAt(i); }
        public TackleSim Find(uint anglerId) { foreach (var r in rods) if (r.AnglerId == anglerId) return r; return null; }
        public void Dispose() { foreach (var r in rods) r.Dispose(); rods.Clear(); }

        /// <summary>True for an angler whose rod belongs to this PC. Without seats, such as in a bare test, everything here is ours.</summary>
        bool Ours(uint anglerId, int count, uint me) { if (count == 0) return true; for (int i = 0; i < count; i++) if (seats[i].AnglerId == anglerId) return seats[i].Player == me; return false; }

        public void Step(SimLoops loop, double time, float dt)
        {
            var session = ctx.Session; if (!started || session.WorldNumber != world) { if (started) foreach (var r in rods) r.ForgetWorld(); world = session.WorldNumber; started = true; micro = 0; }
            if (loop == SimLoops.Frame) { foreach (var r in rods) r.Show(); return; }
            int count = ctx.Anglers?.CopySeats(seats) ?? 0;
            foreach (var rod in rods)
            {
                if (!Ours(rod.AnglerId, count, session.LocalPlayer)) continue;
                if (loop == SimLoops.Odor) { rod.Smell(time, dt, ctx.Odors); continue; }
                if (loop == SimLoops.Meso) { rod.Publish(time); rod.Sense(ctx, solids, time); continue; }
                if (loop != SimLoops.Micro || !ctx.TryGetInput(rod.AnglerId, out var input)) continue;
                IHookedFishBody fish = ctx.TryGetHookedFish(rod.AnglerId, out var body) ? body : null;
                // An AI rod with no fish on it moves slowly enough for 60 steps a second. With a fish it gets all 240, because the fish needs them.
                if (rod.Light && fish == null) { if (micro % SimRates.MicroPerMeso == 0) rod.Step(time, dt * SimRates.MicroPerMeso, input, null, ctx.Sounds, null); continue; }
                rod.Step(time, dt, input, fish, ctx.Sounds, rod.Light ? null : ctx.Touch);
            }
            if (loop == SimLoops.Micro) micro++;
        }

        // ---- readouts ------------------------------------------------------------------------------------------------

        public bool TryGetLure(uint anglerId, out LureTelemetryState state) { var r = Find(anglerId); state = r?.Lure ?? default; return r != null; }
        public bool TryGetRig(uint rigId, out RigDescriptor rig) { foreach (var r in rods) if (r.Setup.RigId == rigId) { rig = r.Rig; return true; } rig = default; return false; }
        public int CopyLures(Span<LureTelemetryState> into) { int n = 0; foreach (var r in rods) { if (n >= into.Length) break; into[n++] = r.Lure; } return n; }
        /// <summary>Both halves of the fight, for whoever builds IFeedbackContext.TryGetFight and for the network.</summary>
        public bool TryGetFight(uint anglerId, out HookedFishForceBridge fight) { var r = Find(anglerId); fight = r != null && r.HasFish ? r.Fight : default; return r != null && r.HasFish; }
        public int WriteLine(uint anglerId, Span<LineCurvePoint> into) => Find(anglerId)?.WriteLine(into) ?? 0;

        /// <summary>Three per rod, in the order of Equip: sinker, swivel, baited hook. The bending rod has no single matrix; its points come from TackleSim.WriteRod.</summary>
        public int WriteInstances(Span<RenderInstance> into)
        {
            int n = 0; foreach (var r in rods) { if (n + 3 > into.Length) break; r.SinkerPose(true, out var p, out var q); into[n++] = Instance(p, q, r); r.SwivelPose(true, out p, out q); into[n++] = Instance(p, q, r); r.HookPose(true, out p, out q); into[n++] = Instance(p, q, r); } return n;
        }
        static RenderInstance Instance(float3 p, quaternion q, TackleSim r)
        {
            var m = new float3x3(q); return new RenderInstance { PrevRow0 = new float4(m.c0.x, m.c1.x, m.c2.x, p.x), PrevRow1 = new float4(m.c0.y, m.c1.y, m.c2.y, p.y), PrevRow2 = new float4(m.c0.z, m.c1.z, m.c2.z, p.z), MaskClass = (uint)NeuralMaskClass.BoatTackle, PrevVertexOffset = uint.MaxValue, Wetness = r.CastId > 0 ? 1 : 0 };
        }

        /// <summary>What sound bounces off: a lead pear, a thin steel hook and a strip of bait. Shape and hardness only.</summary>
        public int WriteProxies(Span<AcousticSceneProxy> into)
        {
            int n = 0; foreach (var r in rods)
            {
                if (r.Lure.InWater == 0) continue; var g = r.Setup.Rig; if (n + 3 > into.Length) break; float t = (float)g.SinkerThickness, bait = (float)g.BaitLength;
                if (!r.SinkerGone) { r.SinkerPose(false, out var at, out var turn); into[n++] = new AcousticSceneProxy { MeshId = ProxyShape.Ellipsoid, Position = at, Rotation = turn, Scale = new float3(t, t, (float)g.SinkerLength), ImpedanceMRayl = 24.5f, Roughness = 0.1f }; }
                r.HookPose(false, out var h, out var hq); into[n++] = new AcousticSceneProxy { MeshId = ProxyShape.Ellipsoid, Position = h, Rotation = hq, Scale = new float3(0.0015f, 0.015f, 0.04f), ImpedanceMRayl = 46, Roughness = 0.1f };
                into[n++] = new AcousticSceneProxy { MeshId = ProxyShape.Ellipsoid, Position = r.Lure.Position, Rotation = hq, Scale = new float3((float)g.BaitWidth, (float)g.BaitThickness, bait), ImpedanceMRayl = 1.6f, Roughness = 0.6f };
            }
            return n;
        }
    }
}
