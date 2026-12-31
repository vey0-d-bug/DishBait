using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Leviathan.Client
{
    /// <summary>
    /// Says when the picture runs evenly again: after a few quick frames in a row, or when its patience is over. A slow frame starts the count anew.
    /// </summary>
    public sealed class Settling
    {
        readonly int calm; readonly float slow, patience; int quick, frames; float waited;
        public Settling(int calmFrames, float slowFrame, float patience) { calm = calmFrames; slow = slowFrame; this.patience = patience; }
        public float Waited => waited; public float Slowest { get; private set; } public bool GaveUp { get; private set; }
        /// <summary>Takes the length of the last frame in seconds. True once it is settled.</summary>
        public bool Frame(float seconds)
        {
            waited += seconds; if (seconds > Slowest) Slowest = seconds; if (++frames <= 2) return false; /* an effect only starts in the frame after it is switched on */ quick = seconds > slow ? 0 : quick + 1; if (quick >= calm) return true; return GaveUp = waited > patience;
        }
    }

    /// <summary>
    /// Behind the black loading screen, before anybody sees the reef: shows every material of the game to the camera on small squares, and switches the four ray traced effects on one after the other.
    /// The graphics driver makes a program for each effect and material the first time they meet, which can hold up the picture. Better here than in the middle of a fight. The driver keeps what it made, so on later starts
    /// this should be over sooner. How much it helps is still to be measured. It has nothing to do with the memory: that is taken by loaded models and pictures. Unity's own warm-up (GraphicsStateCollection) has no ray tracing. -nowarm leaves it out, for comparing.
    /// </summary>
    public sealed class RayWarmup : MonoBehaviour
    {
        static readonly bool Skip = Array.IndexOf(Environment.GetCommandLineArgs(), "-nowarm") >= 0; const float Slow = .10f, Patience = 60; const int Calm = 6;
        /// <summary>True while the picture is being prepared and has to stay black.</summary>
        public bool Busy { get; private set; }
        App app; readonly List<GameObject> squares = new(); GameObject held; VolumeProfile holding; HDAdditionalLightData sun; bool sunTraced; Mesh sheet;

        public static RayWarmup Begin(App a) { var w = a.gameObject.GetComponent<RayWarmup>(); if (w == null) w = a.gameObject.AddComponent<RayWarmup>(); w.StopAllCoroutines(); w.CleanUp(); w.app = a; if (!Skip && a.Shots == null && SystemInfo.supportsRayTracing) { w.Busy = true; w.StartCoroutine(w.Run()); } return w; }

        IEnumerator Run()
        {
            float began = Time.realtimeSinceStartup; double before = Memory(); Hold(); Squares(); var steps = new (string Name, Action On)[]
            {
                ("the plain picture", () => { }), ("sun shadows", () => { if (sun != null) sun.useRayTracedShadows = sunTraced; }), ("shading in corners", () => Release<ScreenSpaceAmbientOcclusion>()), ("reflections", () => Release<ScreenSpaceReflection>()), ("bounced light", () => Release<GlobalIllumination>())
            };
            for (int i = 0; i < steps.Length; i++)
            {
                steps[i].On(); var settle = new Settling(Calm, Slow, Patience); do { app.Hud.Note($"Getting the picture ready, {i + 1} of {steps.Length}. The first start takes longer.", 1); yield return null; } while (!settle.Frame(Time.unscaledDeltaTime));
                Debug.Log($"[LVN] warm-up {i + 1} of {steps.Length}, {steps[i].Name}: {settle.Waited:0.0} s, slowest frame {settle.Slowest * 1000:0} ms, {Memory():0.0} GB{(settle.GaveUp ? ", did not settle" : "")}");
            }
            int shown = squares.Count; CleanUp(); Debug.Log($"[LVN] warm-up done: {shown} materials in {Time.realtimeSinceStartup - began:0.0} s, memory {before:0.0} to {Memory():0.0} GB"); app.Hud.Note("", 0); Busy = false;
        }
        static double Memory() { using var p = System.Diagnostics.Process.GetCurrentProcess(); return p.PrivateMemorySize64 / 1073741824.0; }

        /// <summary>Holds the ray traced effects back with a volume of the highest priority, so the scene's own settings are never touched.</summary>
        void Hold()
        {
            holding = ScriptableObject.CreateInstance<VolumeProfile>(); var r = holding.Add<ScreenSpaceReflection>(); r.tracing.overrideState = true; r.tracing.value = RayCastingMode.RayMarching; var g = holding.Add<GlobalIllumination>(); g.tracing.overrideState = true; g.tracing.value = RayCastingMode.RayMarching; var a = holding.Add<ScreenSpaceAmbientOcclusion>(); a.rayTracing.overrideState = true; a.rayTracing.value = false;
            held = new GameObject("Ray tracing held back"); var v = held.AddComponent<Volume>(); v.isGlobal = true; v.priority = 10000; v.sharedProfile = holding; sun = app.Rig.Sun != null ? app.Rig.Sun.GetComponent<HDAdditionalLightData>() : null; if (sun != null) { sunTraced = sun.useRayTracedShadows; sun.useRayTracedShadows = false; }
        }
        void Release<T>() where T : VolumeComponent { if (holding != null && holding.TryGet(out T c)) c.active = false; }

        /// <summary>One small square for each material that any model of the game wears, in rows before the camera. Fish and lures that turn up later then find their programs ready.</summary>
        void Squares()
        {
            sheet = new Mesh { name = "Warm-up square" }; sheet.vertices = new[] { new Vector3(-.5f, -.5f, 0), new Vector3(.5f, -.5f, 0), new Vector3(-.5f, .5f, 0), new Vector3(.5f, .5f, 0) }; var uv = new[] { Vector2.zero, Vector2.right, Vector2.up, Vector2.one }; sheet.uv = uv; sheet.uv2 = uv; sheet.colors = Enumerable.Repeat(Color.white, 4).ToArray(); sheet.normals = Enumerable.Repeat(Vector3.back, 4).ToArray(); sheet.tangents = Enumerable.Repeat(new Vector4(1, 0, 0, 1), 4).ToArray(); sheet.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            var all = app.Assets.Prefabs.Where(p => p != null).SelectMany(p => p.GetComponentsInChildren<Renderer>(true)).SelectMany(r => r.sharedMaterials).Concat(app.Assets.Materials).Where(m => m != null && m.shader != null).Distinct().ToArray(); int wide = Mathf.CeilToInt(Mathf.Sqrt(all.Length * 1.8f));
            for (int i = 0; i < all.Length; i++)
            {
                var o = new GameObject("Warm-up " + all[i].name); o.transform.SetParent(app.Cam.transform, false); o.transform.localPosition = new Vector3((i % wide - wide * .5f) * .06f, (i / wide - all.Length / wide * .5f) * .06f, 2); o.transform.localScale = Vector3.one * .05f; o.AddComponent<MeshFilter>().sharedMesh = sheet; var r = o.AddComponent<MeshRenderer>(); r.sharedMaterial = all[i]; r.rayTracingMode = UnityEngine.Experimental.Rendering.RayTracingMode.DynamicTransform; squares.Add(o);
            }
        }
        void CleanUp()
        {
            foreach (var o in squares) if (o != null) Destroy(o); squares.Clear(); if (sheet != null) Destroy(sheet); if (held != null) { if (sun != null) sun.useRayTracedShadows = sunTraced; Destroy(held); } if (holding != null) { foreach (var c in holding.components) if (c != null) Destroy(c); Destroy(holding); } held = null; holding = null; sheet = null; sun = null; Busy = false;
        }
        void OnDestroy() => CleanUp();
    }
}
