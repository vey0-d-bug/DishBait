using System.Collections.Generic;
using Leviathan.Core;
using Leviathan.Net;
using float3 = Unity.Mathematics.float3;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Leviathan.Client
{
    /// <summary>Root of a sector scene. Turns the shared world state into sun, sky, clouds, fog and water.</summary>
    public sealed class SectorRig : MonoBehaviour
    {
        public SectorId Sector; public WaterSurface Water; public Light Sun, Moon, Flash; public Volume Global; public float SunScale = 1, SunAzimuth = 330, SunMaxElevation = 48; public LocalVolumetricFog[] Mist; public float[] MistBase; public Transform CameraHint; public float WindScale = 1, ExposureBias; public bool Outdoor = true;
        public static SectorRig Active { get; private set; }
        public static readonly List<Light> NightLights = new();
        VolumeProfile prof; Fog fog; VolumetricClouds clouds; PhysicallyBasedSky sky; Exposure exposure; VisualEnvironment env; float wet = -1; float flashT = 99, flashPower; Vector3 flashPos; double waterStart = double.NaN; public float SunElevation { get; private set; } public float Night { get; private set; } public float Underwater { get; private set; }
        static readonly int SmoothMin = Shader.PropertyToID("_SmoothnessRemapMin");

        /// <summary>Every rig that is switched on, newest last. While the tackle cabin loads and unloads there can be two, and losing one must leave the other in charge.</summary>
        static readonly List<SectorRig> on = new(); void OnEnable() { foreach (var r in on) if (r != null && r != this) r.Lights(false); /* one sun at a time */ on.Remove(this); on.Add(this); Active = this; Lights(true); prof = Global.profile; prof.TryGet(out fog); prof.TryGet(out clouds); prof.TryGet(out exposure); prof.TryGet(out env); prof.TryGet(out sky); }
        void OnDisable() { if (Sector == SectorId.JerseyReef) ReefHaze.Set(false, 0, 0); on.Remove(this); Active = on.Count > 0 ? on[^1] : null; if (Active != null) Active.Lights(true); }
        void Lights(bool lit) { if (Sun != null) Sun.enabled = lit; if (!lit && Moon != null) Moon.enabled = false; }

        public void Apply(in WorldState w, double renderTime, Vector3 cam, float dt)
        {
            float hour = (float)(w.ClockSeconds % WorldClock.SecondsPerDay / 3600.0), ang = (hour - 6f) / 12f * Mathf.PI; SunElevation = Mathf.Asin(Mathf.Sin(ang) * Mathf.Sin(SunMaxElevation * Mathf.Deg2Rad)) * Mathf.Rad2Deg; float az = SunAzimuth + (hour - 7.7f) * 14f; Sun.transform.rotation = Quaternion.LookRotation(-(Quaternion.Euler(-SunElevation, az, 0) * Vector3.forward)); Night = Mathf.InverseLerp(1f, -7f, SunElevation); Sun.enabled = SunElevation > -9f; Sun.intensity = 105000f * Mathf.Lerp(1f, .0006f, Mathf.Pow(w.Weather.Cloud, 4)); if (sky != null) sky.multiplier.value = Mathf.Lerp(1f, 7f, Night) * Mathf.Lerp(1f, .55f, Mathf.Pow(w.Weather.Cloud, 5));
            float gloom = Mathf.Pow(w.Weather.Cloud, 4) * (1 - Night); Moon.enabled = Night > .05f || gloom > .05f; Moon.intensity = Mathf.Lerp(0, 2.2f, Night) + gloom * 1700f; Moon.transform.rotation = gloom > .05f ? Quaternion.Euler(72, 160, 0) : Quaternion.Euler(38, 205, 0); /* a covered sky still lights the land from above */ Sun.intensity *= SunScale; foreach (var l in NightLights) if (l != null) l.enabled = Night > .15f || w.Weather.Cloud > .9f || !Outdoor;
            var v = w.Weather; bool storm = v.WindSpeed > 15;
            if (clouds != null) { clouds.densityMultiplier.value = Mathf.Lerp(.12f, .62f, v.Cloud * v.Cloud); clouds.shapeFactor.value = Mathf.Lerp(.95f, .28f, v.Cloud); clouds.erosionFactor.value = Mathf.Lerp(.92f, .62f, v.Cloud); clouds.sunLightDimmer.value = Mathf.Lerp(1f, .8f, v.Cloud); }
            if (env != null) { env.windOrientation.value = 90f - v.WindDirection; env.windSpeed.value = v.WindSpeed * 3.6f; }
            float clear = Mathf.Lerp(11000, 4600, v.Mist); clear = Mathf.Lerp(clear, 520, v.Rain); fog.meanFreePath.value = clear; bool sub = Underwater > .5f; fog.depthExtent.value = sub ? 16 : storm ? 160 : 260; fog.anisotropy.value = sub ? .35f : .62f; if (exposure != null) { if (float.IsNaN(baseComp)) { baseComp = exposure.compensation.value; baseMin = exposure.limitMin.value; } exposure.compensation.value = baseComp + (sub ? .55f : 0); exposure.limitMin.value = sub ? 0 : baseMin; } Shafts(sub); Skylight(sub, cam); ShadowTurns(); for (int i = 0; i < Mist.Length; i++) { var p = Mist[i].parameters; p.meanFreePath = MistBase[i] / Mathf.Max(.03f, v.Mist * Mathf.Lerp(1.15f, .35f, Mathf.InverseLerp(18, 45, SunElevation))); p.textureScrollingSpeed = v.WindVector * .06f; Mist[i].parameters = p; }
            if (Water != null)
            {
                float kmh = v.WindSpeed * 3.6f * WindScale; Water.largeWindSpeed = Mathf.MoveTowards(Water.largeWindSpeed, kmh, dt * 2); Water.ripplesWindSpeed = Mathf.Clamp(v.WindSpeed * 1.15f, 1.2f, 15f); Water.largeOrientationValue = 90f - v.WindDirection; float a = Mathf.Lerp(14f, 3f, w.Turbidity * 1.6f); Water.absorptionDistance = Sector == SectorId.NordicFjord ? 5f : Sector == SectorId.JerseyReef ? 6.5f : Sector == SectorId.ChinookRun ? 3.2f : Mathf.Lerp(8.5f, 2.5f, w.Turbidity * 1.5f); Water.absorptionDistanceMultiplier = Sector == SectorId.NordicFjord ? 2.4f : Sector == SectorId.JerseyReef ? 7f : 2.4f;
                // One shared clock: the same simulation time gives the same waves on every client.
                float want = (float)(renderTime % 86400.0); if (double.IsNaN(waterStart) || Mathf.Abs(Water.simulationTime - want) > .12f) { Water.simulationTime = want; waterStart = want; }
                float level = Height(cam.x, cam.z); Underwater = cam.y < level ? 1 : 0; ReefHaze.Set(Sector == SectorId.JerseyReef, level, (Sun.enabled ? Sun.intensity * 1.35f : 0) + (Moon.enabled ? Moon.intensity : 0) + 12000 * (1 - Night) * Mathf.Clamp01(SunElevation / 20f + .15f));
            }
            float target = Mathf.Clamp01(Mathf.Max(v.Rain * 1.1f, Sector == SectorId.TimberlineMarina ? .55f : .12f)); if (Mathf.Abs(target - wet) > .01f) { wet = target; Shader.SetGlobalFloat("_LvnWetness", wet); }
            flashT += dt; float f = flashT < .9f ? flashPower * (Mathf.Exp(-flashT * 16) + .75f * Mathf.Exp(-Mathf.Pow((flashT - .14f) / .035f, 2)) + .5f * Mathf.Exp(-Mathf.Pow((flashT - .30f) / .06f, 2))) : 0; Flash.enabled = f > .002f; Flash.intensity = f * 1400;
        }

        HDAdditionalLightData sunData; bool shafts;
        /// <summary>Under water the live caustics become the cookie of the sun, so volumetric light breaks into shafts that move with the waves.</summary>
        void Shafts(bool on)
        {
            if (Water == null || Sun == null) return; sunData ??= Sun.GetComponent<HDAdditionalLightData>(); if (!on) { if (shafts) { shafts = false; Sun.cookie = null; Water.caustics = true; sunData.volumetricDimmer = 1.4f; } return; }
            if (cookie == null) { cookie = new RenderTexture(1024, 1024, 0, RenderTextureFormat.ARGBHalf) { wrapMode = TextureWrapMode.Repeat, useMipMap = false }; cookie.Create(); cookieMat = new Material(Shader.Find("Leviathan/CausticCookie")); } cookieMat.SetFloat("_T", Time.time); Graphics.Blit(null, cookie, cookieMat); cookie.IncrementUpdateCount(); if (!shafts) { shafts = true; Water.caustics = false; sunData.SetCookie(cookie, Vector2.one * 5f); sunData.volumetricDimmer = Sector == SectorId.JerseyReef ? 3.5f : 8f; }
        }
        RenderTexture cookie; Material cookieMat; float baseComp = float.NaN, baseMin;
        Light veil; bool veilTold;
        /// <summary>Daylight scattered by the water itself. The sun alone leaves everything in deep water a silhouette; this soft light from above and behind the eye grows with depth.</summary>
        public float DiveExposure => (float.IsNaN(baseComp) ? 0 : baseComp) + .55f; bool veilWas; float veilPower; Vector3 veilAt;
        /// <summary>Lights the water for a second picture that is drawn after the main one, and then puts everything back.</summary>
        public void BeginExtraDive(Vector3 eye, Vector3 ahead)
        {
            sunWas = Sun.intensity; Sun.intensity *= .3f; /* the big dive breaks the sun up with a pattern of waves, which leaves about this much */
            veilWas = veil != null && veil.enabled; sunHue = Sun.color; if (Water != null) SunHue(Water.transform.position.y - eye.y); if (veil == null) return; veilPower = veil.intensity; veilAt = veil.transform.position; float deep = Water != null ? Mathf.Clamp01((Water.transform.position.y - eye.y) / 14f) : 0; veil.enabled = deep > .02f; if (!veil.enabled) return; const float far = 40; veil.intensity = sunWas * .95f * deep * deep * .6f * far * far; ahead.y = 0; veil.transform.position = eye + (-ahead.normalized * .8f + Vector3.up * .75f).normalized * far;
        }
        float sunWas; Color sunHue; public void EndExtraDive() { Sun.intensity = sunWas; Sun.color = sunHue; if (veil == null) return; veil.enabled = veilWas; veil.intensity = veilPower; veil.transform.position = veilAt; }
        /// <summary>The colour of the light on the Jersey reef before the water takes its share (HDRP does that for all light alike), linear. The bottom comes out as in the approved pictures.</summary>
        static readonly bool oldLight = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-oldreeflight") >= 0; static readonly Vector3 ReefLight = new(.94f, 1f, .87f);
        /// <summary>
        /// The sun keeps the warm colour of a low sun at any depth, because HDRP filters sun and scattered daylight alike. Ripples then get reddish sun sides and teal shade sides.
        /// Real light has bounced around so often after a few metres that all of it has one colour, so this takes out what the air put in. Above the water nothing changes. -oldreeflight shows the light as it was, to compare.
        /// </summary>
        void SunHue(float depth) { if (Sector == SectorId.JerseyReef && !oldLight) Sun.color = ((Color)(Vector4)Vector3.Lerp(Vector3.one, Hue(SunElevation), Mathf.Clamp01(depth / 6f))).gamma; }
        /// <summary>What the light's colour has to be, linear, so that the sun has the colour ReefLight under water. elevation in degrees.</summary>
        static Vector3 Hue(float elevation)
        {
            float up = Mathf.Max(elevation, 8f), air = 1 / (Mathf.Sin(up * Mathf.Deg2Rad) + .50572f * Mathf.Pow(up + 6.07995f, -1.6364f)); // times the air right overhead (Kasten and Young)
            Color own = Mathf.CorrelatedColorTemperatureToRGB(5700); // SceneForge gives the sun this temperature
            Vector3 left = new(own.r * Mathf.Exp(-.053f * air), own.g * Mathf.Exp(-.127f * air), own.b * Mathf.Exp(-.266f * air)); // air and ozone as in HDRP's physically based sky
            return new Vector3(ReefLight.x * left.y / left.x, 1, ReefLight.z * left.y / left.z);
        }
        void Skylight(bool sub, Vector3 cam)
        {
            if (veil == null) { veil = new GameObject("Scattered daylight").AddComponent<Light>(); veil.transform.SetParent(transform, false); veil.type = LightType.Point; veil.range = 160; var h = veil.gameObject.AddComponent<HDAdditionalLightData>(); h.volumetricDimmer = 0; h.applyRangeAttenuation = false; veil.lightUnit = UnityEngine.Rendering.LightUnit.Candela; veil.shadows = LightShadows.None; veil.color = Sector == SectorId.JerseyReef && !oldLight ? ((Color)(Vector4)ReefLight).gamma : new Color(.80f, 1f, .94f); }
            SunHue(sub && Water != null ? Water.transform.position.y - cam.y : 0);
            // HDRP dims directional light with depth, so this is a far point light: 40 m away it falls almost evenly on everything in view.
            float deep = sub && Water != null ? Mathf.Clamp01((Water.transform.position.y - cam.y) / 14f) : 0; veil.enabled = deep > .02f; if (!veil.enabled || !Views.TryCover(out var view)) return; const float far = 40; veil.intensity = Sun.intensity * .95f * deep * far * far; Vector3 f = Views.Forward(view); f.y = 0; veil.transform.position = cam + (-f.normalized * .8f + Vector3.up * .75f).normalized * far; if (!veilTold) { veilTold = true; Debug.Log($"[LVN] reef light: depth share {deep:0.00}, sun {Sun.intensity:0} {Sun.lightUnit}, veil {veil.intensity:0} {veil.lightUnit}, dimmer {veil.GetComponent<HDAdditionalLightData>().lightDimmer}"); }
        }
        static readonly bool everyFrame = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-allshadows") >= 0; int shadowTurn; bool turns;
        /// <summary>
        /// Solid things get ray-traced sun shadows every frame. The four shadow maps only serve water, mist and glass, and the sun crawls,
        /// so the two near ones are redrawn every other frame and the two far ones every eighth. -allshadows redraws all of them always.
        /// </summary>
        void ShadowTurns()
        {
            if (everyFrame || Sun == null || !Sun.enabled) return; var h = Sun.GetComponent<HDAdditionalLightData>(); if (!turns) { turns = true; h.shadowUpdateMode = ShadowUpdateMode.OnDemand; h.RequestShadowMapRendering(); return; }
            switch (shadowTurn++ & 7) { case 0: case 4: h.RequestSubShadowMapRendering(0); break; case 2: case 6: h.RequestSubShadowMapRendering(0); h.RequestSubShadowMapRendering(1); break; case 1: h.RequestSubShadowMapRendering(2); break; case 5: h.RequestSubShadowMapRendering(3); break; }
        }
        public void Lightning(Vector3 at, float power) { flashT = 0; flashPower = power; Flash.transform.rotation = Quaternion.LookRotation(-(at + Vector3.up * 600).normalized); }
        public void HoldFlash(float t) { flashT = t; flashPower = 1; }

        /// <summary>Rendered water height at a point, including swell and ripples of the visible surface.</summary>
        public float Height(float x, float z) => Sample(x, z, out _);
        public float Sample(float x, float z, out Vector3 normal)
        {
            normal = Vector3.up; if (Water == null) return 0; var p = new WaterSearchParameters { startPositionWS = new float3(x, 0, z), targetPositionWS = new float3(x, 0, z), error = .01f, maxIterations = 6, includeDeformation = false, excludeSimulation = false, outputNormal = true };
            if (!Water.ProjectPointOnWaterSurface(p, out var r)) return 0; normal = r.normalWS; return r.projectedPositionWS.y;
        }
    }

    /// <summary>Live ripples: casts, bobbers, rain, wakes and fighting fish push a wave equation that deforms the HDRP water.</summary>
    public sealed class RippleField : MonoBehaviour
    {
        struct Drop { public Vector2 Pos; public float Radius, Strength, Foam; public Vector3 Pad; }
        const int N = 1024; public float Size = 30f; public static RippleField Instance { get; private set; } public float Rain;
        ComputeShader cs; RenderTexture a, b, packed; ComputeBuffer buf; readonly List<Drop> drops = new(); readonly Drop[] arr = new Drop[64]; Vector2 origin; float acc; uint frame; WaterDecal decal; int kStep, kPack;

        public void Init(GameAssets g, WaterSurface water)
        {
            Instance = this; cs = g.Ripples; kStep = cs.FindKernel("Step"); kPack = cs.FindKernel("Pack"); RenderTexture Rt(RenderTextureFormat f, bool mips = false) { var r = new RenderTexture(N, N, 0, f, RenderTextureReadWrite.Linear) { enableRandomWrite = true, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear }; r.Create(); var old = RenderTexture.active; RenderTexture.active = r; GL.Clear(false, true, Color.clear); RenderTexture.active = old; return r; }
            a = Rt(RenderTextureFormat.ARGBFloat); b = Rt(RenderTextureFormat.ARGBFloat); packed = Rt(RenderTextureFormat.ARGBHalf); buf = new ComputeBuffer(64, 32);
            var go = new GameObject("Ripple decal"); go.transform.SetParent(transform, false); decal = go.AddComponent<WaterDecal>(); decal.scaleMode = DecalScaleMode.ScaleInvariant; decal.regionSize = new Vector2(Size, Size); decal.resolution = new Vector2Int(N, N); decal.updateMode = CustomRenderTextureUpdateMode.Realtime; decal.amplitude = 1; var m = new Material(g.WaterDecal); m.SetTexture("_Deformation_Texture", packed); m.SetTexture("_Foam_Texture", packed); m.SetFloat("_Remap_Min", -.6f); m.SetFloat("_Remap_Max", .6f); decal.material = m;
            water.deformation = true; water.deformationRes = WaterSurface.WaterDecalRegionResolution.Resolution1024; water.foam = true; water.foamResolution = WaterSurface.WaterDecalRegionResolution.Resolution1024; water.decalRegionSize = new Vector2(Size * 1.05f, Size * 1.05f); water.decalRegionAnchor = go.transform;
        }
        public void Splash(Vector3 at, float radius, float strength, float foam = 0) { if (drops.Count < 64) drops.Add(new Drop { Pos = new Vector2(at.x, at.z), Radius = radius, Strength = strength, Foam = foam }); }

        public void Tick(Vector3 centre, float dt)
        {
            if (cs == null) return; float cell = Size / N; Vector2 want = new(Mathf.Floor((centre.x - Size / 2) / cell) * cell, Mathf.Floor((centre.z - Size / 2) / cell) * cell); if ((want - origin).magnitude < Size * .12f) want = origin; int sx = Mathf.RoundToInt((want.x - origin.x) / cell), sy = Mathf.RoundToInt((want.y - origin.y) / cell); origin = want; acc = Mathf.Min(acc + dt, .05f); const float h = 1f / 120f; bool first = true; int n = Mathf.Max(1, Mathf.FloorToInt(acc / h)); if (acc < h && sx == 0 && sy == 0 && drops.Count == 0) return; acc = Mathf.Max(0, acc - n * h);
            for (int i = 0; i < n; i++)
            {
                int c = 0; if (first) { foreach (var d in drops) { var q = d; q.Pos -= origin; arr[c++] = q; } drops.Clear(); buf.SetData(arr); }
                float speed = 1.15f; cs.SetInt("_DropCount", c); cs.SetInt("_N", N); cs.SetInts("_Shift", first ? sx : 0, first ? sy : 0); cs.SetFloat("_C2", Mathf.Min(.45f, speed * speed * h * h / (cell * cell))); cs.SetFloat("_Damp", .9965f); cs.SetFloat("_FoamDamp", .9935f); cs.SetFloat("_Size", Size); cs.SetFloat("_Rain", Rain); cs.SetInt("_Frame", (int)frame++); cs.SetBuffer(kStep, "_Drops", buf); cs.SetTexture(kStep, "_In", a); cs.SetTexture(kStep, "_Out", b); cs.Dispatch(kStep, N / 8, N / 8, 1); (a, b) = (b, a); first = false;
            }
            cs.SetInt("_N", N); cs.SetTexture(kPack, "_In", a); cs.SetTexture(kPack, "_Packed", packed); cs.Dispatch(kPack, N / 8, N / 8, 1); decal.transform.SetPositionAndRotation(new Vector3(origin.x + Size / 2, 0, origin.y + Size / 2), Quaternion.identity);
        }
        void OnDestroy() { a?.Release(); b?.Release(); packed?.Release(); buf?.Release(); if (Instance == this) Instance = null; }
    }

    /// <summary>Rain, spray, bubbles, silt and lightning bolts.</summary>
    public sealed class WeatherFx : MonoBehaviour
    {
        ParticleSystem rain, silt, bubbles, spray, drips; LineRenderer[] bolts; float boltT = 99, boltFar = 1500; GameAssets g;
        ParticleSystem Make(string n, Material m, int max, System.Action<ParticleSystem> set) { var go = new GameObject(n); go.transform.SetParent(transform, false); var p = go.AddComponent<ParticleSystem>(); p.Stop(); var r = go.GetComponent<ParticleSystemRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; var mn = p.main; mn.maxParticles = max; mn.simulationSpace = ParticleSystemSimulationSpace.World; mn.playOnAwake = false; set(p); p.Play(); return p; }
        public void Init(GameAssets a)
        {
            g = a; rain = Make("Rain", g.Mat("FxRain"), 60000, p => { var m = p.main; m.startLifetime = 1.1f; m.startSpeed = 0; m.startSize = new ParticleSystem.MinMaxCurve(.003f, .006f); m.startColor = new Color(.85f, .90f, .96f, .75f); var s = p.shape; s.shapeType = ParticleSystemShapeType.Box; s.scale = new Vector3(34, .1f, 34); var r = p.GetComponent<ParticleSystemRenderer>(); r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = .022f; r.lengthScale = 1; });
            silt = Make("Silt", g.Mat("FxSoft"), 2600, p => { var m = p.main; m.startLifetime = 14; m.startSpeed = .02f; m.startSize = new ParticleSystem.MinMaxCurve(.0015f, .007f); m.startColor = new Color(.85f, .9f, .75f, .5f); var s = p.shape; s.shapeType = ParticleSystemShapeType.Box; s.scale = new Vector3(9, 4, 9); var n = p.noise; n.enabled = true; n.strength = .05f; n.frequency = .4f; });
            bubbles = Make("Bubbles", g.Mat("FxBubble"), 900, p => { var m = p.main; m.startLifetime = new ParticleSystem.MinMaxCurve(.7f, 2.2f); m.startSpeed = .08f; m.startSize = new ParticleSystem.MinMaxCurve(.002f, .010f); m.gravityModifier = -.035f; var e = p.emission; e.rateOverTime = 0; var n = p.noise; n.enabled = true; n.strength = .12f; n.frequency = 2; });
            spray = Make("Spray", g.Mat("FxSpray"), 9000, p => { var m = p.main; m.startLifetime = new ParticleSystem.MinMaxCurve(.5f, 1.5f); m.startSpeed = 0; m.startSize = new ParticleSystem.MinMaxCurve(.015f, .11f); m.gravityModifier = .8f; m.startColor = new Color(.92f, .95f, .97f, .5f); var e = p.emission; e.rateOverTime = 0; var c = p.colorOverLifetime; c.enabled = true; var gr = new Gradient(); gr.SetKeys(new[] { new GradientColorKey(Color.white, 0) }, new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(.6f, .4f), new GradientAlphaKey(0, 1) }); c.color = gr; });
            drips = Make("Drips", g.Mat("FxDrop"), 400, p => { var m = p.main; m.startLifetime = .7f; m.startSpeed = 0; m.startSize = new ParticleSystem.MinMaxCurve(.003f, .0065f); m.gravityModifier = 1; var e = p.emission; e.rateOverTime = 0; var r = p.GetComponent<ParticleSystemRenderer>(); r.renderMode = ParticleSystemRenderMode.Mesh; r.mesh = Drop(); r.alignment = ParticleSystemRenderSpace.World; });
            bolts = new LineRenderer[9]; for (int i = 0; i < bolts.Length; i++) { var l = new GameObject("Bolt" + i).AddComponent<LineRenderer>(); l.transform.SetParent(transform, false); l.sharedMaterial = g.Mat("FxBolt"); l.useWorldSpace = true; l.shadowCastingMode = ShadowCastingMode.Off; l.enabled = false; l.numCornerVertices = 4; bolts[i] = l; }
        }
        static Mesh Drop() { var go = GameObject.CreatePrimitive(PrimitiveType.Sphere); var m = Instantiate(go.GetComponent<MeshFilter>().sharedMesh); Destroy(go); var v = m.vertices; for (int i = 0; i < v.Length; i++) if (v[i].y > 0) v[i] = new Vector3(v[i].x * (1 - v[i].y * 1.3f), v[i].y * 1.9f, v[i].z * (1 - v[i].y * 1.3f)); m.vertices = v; m.RecalculateNormals(); return m; }

        public void Tick(in WorldState w, Vector3 cam, Vector3 fwd, bool under, float dt)
        {
            var v = w.Weather; var e = rain.emission; e.rateOverTime = under ? 0 : 42000 * v.Rain * v.Rain; Vector3 fall = Vector3.down * 9.5f + v.WindVector * .34f; rain.transform.position = cam + new Vector3(fwd.x, 0, fwd.z) * 9 - fall * .45f + Vector3.up * 1.5f; var vo = rain.velocityOverLifetime; vo.enabled = true; vo.space = ParticleSystemSimulationSpace.World; vo.x = fall.x; vo.y = fall.y; vo.z = fall.z;
            var se = silt.emission; se.rateOverTime = under ? 190 : 0; silt.transform.position = cam + fwd * 3.2f; if (RippleField.Instance != null) RippleField.Instance.Rain = v.Rain; boltT += dt; float k = boltT < .55f ? Mathf.Max(Mathf.Exp(-boltT * 9), .6f * Mathf.Exp(-Mathf.Pow((boltT - .15f) / .05f, 2))) : 0; for (int i = 0; i < bolts.Length; i++) { bolts[i].enabled = k > .03f && bolts[i].positionCount > 1; bolts[i].widthMultiplier = (i == 0 ? .0036f : .0016f) * boltFar * Mathf.Sqrt(k); }
        }
        public void Bubble(Vector3 p, int n, float spread = .012f) { for (int i = 0; i < n; i++) bubbles.Emit(new ParticleSystem.EmitParams { position = p + Random.insideUnitSphere * spread, applyShapeToPosition = false }, 1); }
        public void Drip(Vector3 p) => drips.Emit(new ParticleSystem.EmitParams { position = p, applyShapeToPosition = false }, 1);
        public void Spray(Vector3 p, Vector3 vel, int n, float spread = .4f, float size = 1) { for (int i = 0; i < n; i++) spray.Emit(new ParticleSystem.EmitParams { position = p + Random.insideUnitSphere * spread, velocity = vel * Random.Range(.4f, 1.15f) + Random.insideUnitSphere * vel.magnitude * .35f, startSize = Random.Range(.012f, .10f) * size, applyShapeToPosition = false }, 1); }
        public void HoldBolt(float t) => boltT = t;

        /// <summary>Forked bolt from the cloud base down, the same for every client because the server sends the seed.</summary>
        public void Bolt(Vector3 at, uint seed)
        {
            var r = new Rng(seed); boltT = 0; if (Views.TryCover(out var view)) boltFar = Mathf.Clamp(Vector3.Distance(at, view.Position), 200, 4000); var main = Path(r, at + new Vector3(r.Range(-160, 160), 900, r.Range(-90, 90)), new Vector3(at.x, 0, at.z), 46, 46); Set(bolts[0], main); for (int i = 1; i < bolts.Length; i++) { int s = r.Int(6, 34); Vector3 a = main[s], b = a + new Vector3(r.Range(-260, 260), -r.Range(120, 330), r.Range(-120, 120)); Set(bolts[i], Path(r, a, b, 16, 26)); }
            static void Set(LineRenderer l, Vector3[] p) { l.positionCount = p.Length; l.SetPositions(p); l.widthCurve = AnimationCurve.Linear(0, 1, 1, .25f); }
            static Vector3[] Path(Rng r, Vector3 a, Vector3 b, int n, float jag) { var p = new Vector3[n]; Vector3 o = Vector3.zero; for (int i = 0; i < n; i++) { float t = i / (n - 1f); o += new Vector3(r.Range(-1, 1), r.Range(-.25f, .25f), r.Range(-1, 1)) * jag * .55f; o *= .86f; p[i] = Vector3.Lerp(a, b, t) + o * Mathf.Sin(t * Mathf.PI); } return p; }
        }
    }
}
