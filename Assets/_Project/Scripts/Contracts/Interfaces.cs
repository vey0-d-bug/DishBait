using System;
using Unity.Mathematics;

// Hand-written. The data types these use come from Contracts.g.cs.
namespace Leviathan.Contracts
{
    /// <summary>Write-only end of an event queue. A workstream that only makes events gets this end, so it can't read other people's.</summary>
    public interface IEventSink<T> where T : unmanaged { void Post(in T e); }

    /// <summary>
    /// Fixed-size event queue. Each reader keeps its own cursor, so readers never take events from each other.
    /// Post never blocks: when the queue is full, the oldest events are lost and Read reports how many.
    /// </summary>
    public interface IEventStream<T> : IEventSink<T> where T : unmanaged
    {
        /// <summary>Copies events the reader hasn't seen, oldest first, and moves the cursor. Start with cursor = 0.</summary>
        int Read(ref long cursor, Span<T> into, out int missed);
    }

    // ---- 01 answers these -------------------------------------------------------------------------------------------

    /// <summary>WaterColumnQuery.</summary>
    public interface IWaterField
    {
        WaterColumnSample Sample(float3 pos);
        /// <summary>Same answer for many points. Use this inside loops and jobs.</summary>
        void Sample(ReadOnlySpan<float3> pos, Span<WaterColumnSample> into);
        /// <summary>The numbers behind the answers, for the GPU.</summary>
        WaterGpuConstants Constants { get; }
    }
    /// <summary>OpticalQuery.</summary>
    public interface IOpticalField { OpticalSample Query(float3 src, float3 dst); }
    /// <summary>SurfaceHeightQuery.</summary>
    public interface ISurfaceField { SurfaceSample Sample(float x, float z, double time); }
    public interface IOdorField { OdorSample Sample(float3 pos); }
    /// <summary>Added in version 4. Read-only, and safe to call from several threads at once.</summary>
    public interface ISolidField
    {
        SolidSample Sample(float3 pos);
        /// <summary>Same answer for many points. Use this inside loops and jobs.</summary>
        void Sample(ReadOnlySpan<float3> pos, Span<SolidSample> into);
    }

    /// <summary>Added in version 7. The water of a waterfall while it is in the air. Implemented by 01 on maps with falls. Read-only, and safe to call from several threads at once.</summary>
    public interface IFallingWater
    {
        FallingWaterSample Sample(float3 pos);
        /// <summary>Same answer for many points. Use this inside loops and jobs.</summary>
        void Sample(ReadOnlySpan<float3> pos, Span<FallingWaterSample> into);
    }
    /// <summary>Added in version 7. The same waterfall as strips to draw. Implemented by 01 on maps with falls. Fills the span and returns how many it wrote.</summary>
    public interface IFallStripSource { int CopyStrips(Span<FallStrip> into); }

    // ---- 02 and 03 meet here ----------------------------------------------------------------------------------------

    /// <summary>
    /// Implemented by 03, called by the scheduler inside the 240 Hz loop from the first mouthing until the fish is off.
    /// 03 moves the fish body. 02 treats the mouth as the end of the line.
    /// </summary>
    public interface IHookedFishBody { FishToTackle StepMicro(in TackleToFish pull, float dt); }

    /// <summary>Implemented by 02.</summary>
    public interface ITackleReadout
    {
        bool TryGetLure(uint anglerId, out LureTelemetryState state);
        bool TryGetRig(uint rigId, out RigDescriptor rig);
        int CopyLures(Span<LureTelemetryState> into);
    }

    // ---- readouts ---------------------------------------------------------------------------------------------------

    /// <summary>Implemented by 03, for 06 and the network only.</summary>
    public interface IFishReadout { int CopyAgents(Span<FishAgentState> into); }

    /// <summary>
    /// Added in version 2. Implemented by 03, for the network only. Moves one fish to another PC with everything it is and remembers, so the fight can run where the angler is.
    /// Pack returns the bytes used, or 0 if the fish is unknown or the span too small. From then on only the new PC moves the fish.
    /// </summary>
    public interface IFishHandover { int Pack(uint fishId, uint toPlayer, Span<byte> into); bool Unpack(ReadOnlySpan<byte> from); }

    /// <summary>Implemented by 01, 02 and 03. Fills the span and returns how many it wrote.</summary>
    public interface IAcousticProxySource { int WriteProxies(Span<AcousticSceneProxy> into); }

    /// <summary>Implemented by 04.</summary>
    public interface ISonarReadout { bool TryGetFrame(SonarView view, out SonarFrameInfo info); }

    /// <summary>Implemented by 02, 03 and 04. One entry per visible object, in the order the objects were registered.</summary>
    public interface IRenderInstanceSource { int WriteInstances(Span<RenderInstance> into); }

    /// <summary>Implemented by 02.</summary>
    public interface ILineCurveSource { int WriteLine(uint anglerId, Span<LineCurvePoint> into); }

    /// <summary>Added in version 6. Implemented by landing for the anglers this PC runs, and by the network for the others. Only nets in the hand.</summary>
    public interface ILandingNetSource { int CopyNets(Span<LandingNetState> into); }

    /// <summary>Added in version 2. Implemented by 05. Every view of this frame; the two of a headset share one DisplayTime.</summary>
    public interface IViewSource { int CopyViews(Span<RenderView> into); }

    /// <summary>Added in version 2. Implemented by 05. Every angler in the world, those run by other PCs included. TryGetPose is false when nobody has sent one.</summary>
    public interface IAnglerSource { int CopySeats(Span<AnglerSeat> into); bool TryGetPose(uint anglerId, out AnglerPose pose); }

    /// <summary>Implemented by 06. TryGetSharedScene is false until path tracing is on, so sonar must also work without it.</summary>
    public interface IRenderReadout
    {
        FrameBudgetState Budget { get; }
        bool TryGetSharedScene(out SharedBvhInfo info);
    }

    // ---- what each workstream is handed. It gets nothing else. ------------------------------------------------------

    [Flags] public enum SimLoops : byte { None = 0, Micro = 1, Meso = 2, FishBrain = 4, Odor = 8, Sonar = 16, Macro = 32, Frame = 64 }

    /// <summary>
    /// One workstream's module. The scheduler calls Step once per due tick of each loop the module asked for.
    /// Order inside a tick: Macro, Odor, Meso, FishBrain, then the micro steps. Sonar and Frame run with rendering and never on a server.
    /// </summary>
    public interface ISimModule { SimLoops Loops { get; } void Step(SimLoops loop, double time, float dt); }

    public interface IWorldContext
    {
        WeatherSample Weather { get; }
        IWaterField Water { get; }
        ISurfaceField Surface { get; }
        /// <summary>Added in version 2. Check WorldNumber first in every Step.</summary>
        WorldSession Session { get; }
    }

    /// <summary>Handed to 01.</summary>
    public interface IWaterContext
    {
        IEventStream<OdorPuffEmit> Odors { get; }
        IEventSink<AcousticImpulseEvent> Sounds { get; }
        int CopyBoats(Span<BoatState> into);
        /// <summary>Added in version 2. Check WorldNumber first in every Step.</summary>
        WorldSession Session { get; }
    }

    /// <summary>Handed to 02.</summary>
    public interface ITackleContext : IWorldContext
    {
        bool TryGetInput(uint anglerId, out AnglerControlInput input);
        bool TryGetHookedFish(uint anglerId, out IHookedFishBody fish);
        IEventSink<AcousticImpulseEvent> Sounds { get; }
        IEventSink<OdorPuffEmit> Odors { get; }
        IEventSink<TactileTelemetryFrame> Touch { get; }
        /// <summary>Added in version 2. 02 simulates the anglers whose Player is Session.LocalPlayer and only draws the others.</summary>
        IAnglerSource Anglers { get; }
        /// <summary>Added in version 4.</summary>
        ISolidField Solids { get; }
        /// <summary>Added in version 4. Seats and poses are in the space of the boat; SpaceFormulas needs the boat to turn them into world space.</summary>
        int CopyBoats(Span<BoatState> into);
        /// <summary>Added in version 7. Null on a map without falls, which is also the answer of a world that doesn't implement it.</summary>
        IFallingWater Falls => null;
    }

    /// <summary>Handed to 03. No player input and no sonar: a fish only knows what its senses report. It may not read AcousticImpulseEvent.Source.</summary>
    public interface IFishContext : IWorldContext
    {
        IOpticalField Optics { get; }
        IOdorField Odor { get; }
        ITackleReadout Tackle { get; }
        int CopyAnglers(Span<AnglerPresence> into);
        int CopyBoats(Span<BoatState> into);
        IEventStream<AcousticImpulseEvent> Sounds { get; }
        IEventSink<OdorPuffEmit> Odors { get; }
        IEventSink<FishDiagnosticTrace> Trace { get; }
        /// <summary>Added in version 4. Keeps fish out of the steel, and lets one feel a wall about a body length away. Not a map: a fish has to see or remember a wreck to swim to it.</summary>
        ISolidField Solids { get; }
        /// <summary>Added in version 7. Null on a map without falls, which is also the answer of a world that doesn't implement it.</summary>
        IFallingWater Falls => null;
    }

    /// <summary>
    /// Handed to 04. There is deliberately no fish list, trace, lure or mask class here, so a sonar screen can't cheat.
    /// Sounds can only be posted, because a fish strike carries the fish's position.
    /// </summary>
    public interface IElectronicsContext : IWorldContext
    {
        ReadOnlySpan<IAcousticProxySource> ProxySources { get; }
        IEventSink<AcousticImpulseEvent> Sounds { get; }
        bool TryGetSharedScene(out SharedBvhInfo info);
        SonarSettings Settings { get; }
        /// <summary>Added in version 2. The boat this PC's player stands on, the only one whose sonar is drawn. 0xFFFFFFFF = on foot, no sonar.</summary>
        uint LocalBoat { get; }
    }

    /// <summary>Handed to 05.</summary>
    public interface IFeedbackContext : IWorldContext
    {
        ITackleReadout Tackle { get; }
        IOpticalField Optics { get; }
        IOdorField Odor { get; }
        ISonarReadout Sonar { get; }
        IRenderReadout Render { get; }
        BatterySystemState Battery { get; }
        IEventStream<AcousticImpulseEvent> Sounds { get; }
        IEventStream<TactileTelemetryFrame> Touch { get; }
        IEventStream<FishDiagnosticTrace> Trace { get; }
        /// <summary>Decision M6. False outside practice: only the replay after a cast may show the trace.</summary>
        bool LiveSimLensAllowed { get; }
        /// <summary>UX-3. False in tournaments.</summary>
        bool ReplayAllowed { get; }
        /// <summary>Added in version 2: the schema always named 05 as a reader, but nothing handed it over. False when nothing is on the hook.</summary>
        bool TryGetFight(uint anglerId, out HookedFishForceBridge fight);
        /// <summary>Added in version 2.</summary>
        int CopyBoats(Span<BoatState> into);
        /// <summary>Added in version 2.</summary>
        int CopyMoorings(Span<BoatMooring> into);
        /// <summary>Added in version 6.</summary>
        ILandingNetSource Nets { get; }
    }

    /// <summary>Handed to 06. It draws the world and decides nothing in it.</summary>
    public interface IRenderContext : IWorldContext
    {
        IFishReadout Fish { get; }
        ITackleReadout Tackle { get; }
        ILineCurveSource Lines { get; }
        ISonarReadout Sonar { get; }
        ReadOnlySpan<IRenderInstanceSource> InstanceSources { get; }
        int CopyBoats(Span<BoatState> into);
        /// <summary>Added in version 2.</summary>
        IViewSource Views { get; }
        /// <summary>Added in version 2.</summary>
        IAnglerSource Anglers { get; }
        /// <summary>Added in version 2.</summary>
        int CopyMoorings(Span<BoatMooring> into);
        /// <summary>Added in version 6.</summary>
        ILandingNetSource Nets { get; }
        /// <summary>Added in version 7. Null on a map without falls, which is also the answer of a world that doesn't implement it.</summary>
        IFallStripSource Falls => null;
    }
}
