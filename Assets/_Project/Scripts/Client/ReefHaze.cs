using Leviathan.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace Leviathan.Client
{
    /// <summary>The murk of the Jersey reef, for every camera that is under water there: the player's eyes, the big lure view and the small picture.</summary>
    public sealed class ReefHaze : CustomPass
    {
        /// <summary>How far one sees on a normal day, in feet. Off Jersey it is often less; this is kinder to the player. -seefeet tries another number.</summary>
        public const float SeeFeet = 28;
        /// <summary>The olive green of plankton and silt, as the share of the light that the water throws back. -seecolor 0.02,0.06,0.04 tries another.</summary>
        static Color water = new(.0115f, .040f, .0235f);
        /// <summary>Silt makes the green go brown. This is the water of a storm.</summary>
        static readonly Color silt = new(.021f, .036f, .0135f); static float sight = float.NaN, murk;
        /// <summary>A thing is just visible at this share of the distance after which 2 % of it is left.</summary>
        const float JustVisible = 20f / SeeFeet;
        /// <summary>The reef's own water says how far a diver sees, so that weather and tide change it for eyes, lure cameras and fish alike. NaN while it isn't running: then SeeFeet holds.</summary>
        public static void FromWater(float diverMetres, float ntu) { sight = diverMetres; murk = Mathf.InverseLerp(1.1f, 6f, ntu); }
        public static void NoWater() { sight = float.NaN; murk = 0; }
        static readonly int HazeId = Shader.PropertyToID("_LvnHaze"), ColorId = Shader.PropertyToID("_LvnHazeColor"); static ReefHaze pass; static bool on; Material mat; static float asked = -1; static bool tried;

        /// <summary>Once a frame. surface is the height of the water at the eye, light what falls on the sea in lux.</summary>
        public static void Set(bool wanted, float surface, float light)
        {
            on = wanted; if (!on) return; if (pass == null) { pass = new ReefHaze { name = "Reef haze", clearFlags = ClearFlag.None }; CustomPassVolume.RegisterUniqueGlobalCustomPass(CustomPassInjectionPoint.BeforePostProcess, pass); }
            if (!tried) { var a = System.Environment.GetCommandLineArgs(); int i = System.Array.IndexOf(a, "-seefeet"); asked = i >= 0 && i + 1 < a.Length && float.TryParse(a[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f) ? Mathf.Max(0, f) : -2; if (asked == -2) asked = -1; tried = true; i = System.Array.IndexOf(a, "-seecolor"); if (i >= 0 && i + 1 < a.Length) { var q = System.Array.ConvertAll(a[i + 1].Split(','), x => float.Parse(x, System.Globalization.CultureInfo.InvariantCulture)); water = new Color(q[0], q[1], q[2]); } }
            float far = asked >= 0 ? asked * .3048f : float.IsNaN(sight) ? SeeFeet * .3048f : sight / JustVisible; Shader.SetGlobalVector(HazeId, new Vector4(Mathf.Max(.5f, far), surface, far > 0 ? 1 : 0, 0)); Shader.SetGlobalVector(ColorId, (Vector4)Color.Lerp(water, silt, murk) * (light / (4 * Mathf.PI))); /* the glow of lit water, in the same units as sun and sky, so that the eye adapts to it as to everything else */
        }
        protected override void Execute(CustomPassContext c)
        {
            if (!on) return; if (mat == null) mat = new Material(Shader.Find("Leviathan/ReefHaze")) { hideFlags = HideFlags.HideAndDontSave }; CoreUtils.SetRenderTarget(c.cmd, c.cameraColorBuffer); CoreUtils.DrawFullScreen(c.cmd, mat);
        }
        protected override void Cleanup() { if (mat != null) CoreUtils.Destroy(mat); mat = null; }
    }
}
