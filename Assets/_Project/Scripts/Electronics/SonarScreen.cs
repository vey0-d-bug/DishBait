using Leviathan.Contracts;
using UnityEngine;

namespace Leviathan.Electronics
{
    /// <summary>
    /// A sonar picture on one of the two screens at the helm. It lies a millimetre in front of the modelled glass. It is lit only while the sonar in this PC
    /// belongs to this very boat, so the screens on everybody else's boat stay dark.
    /// </summary>
    public sealed class SonarScreen : MonoBehaviour
    {
        static readonly int Map = Shader.PropertyToID("_EmissiveColorMap"); static Mesh sheet;
        SonarModule sonar; uint boat; SonarView view; Material mine; MeshRenderer face; RenderTexture shown;

        /// <summary>Adds both screens to a boat with the shared console of Tools/blender/boats.py: cone on the left, fan on the right. The material is HDRP/Unlit with an emissive map; each screen makes its own copy.</summary>
        public static void AddTo(Transform boatRoot, uint boatId, SonarModule module, Material lit) { Add(boatRoot, boatId, module, lit, SonarView.Chirp2D, -.17f); Add(boatRoot, boatId, module, lit, SonarView.DownScan, .17f); }

        static void Add(Transform root, uint boatId, SonarModule module, Material lit, SonarView v, float x)
        {
            var o = new GameObject("Sonar screen " + v); o.transform.SetParent(root, false); var turn = Quaternion.Euler(32, 0, 0); o.transform.localRotation = turn; o.transform.localPosition = new Vector3(x, 1.505f, -.057f) + turn * new Vector3(0, 0, -.003f); o.transform.localScale = new Vector3(.259f, .159f, 1);
            o.AddComponent<MeshFilter>().sharedMesh = Sheet(); var s = o.AddComponent<SonarScreen>(); s.sonar = module; s.boat = boatId; s.view = v; s.mine = new Material(lit); s.face = o.AddComponent<MeshRenderer>(); s.face.sharedMaterial = s.mine; s.face.enabled = false; s.face.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        static Mesh Sheet()
        {
            if (sheet != null) return sheet; sheet = new Mesh { name = "Sonar screen" }; sheet.vertices = new[] { new Vector3(-.5f, -.5f, 0), new Vector3(.5f, -.5f, 0), new Vector3(-.5f, .5f, 0), new Vector3(.5f, .5f, 0) }; sheet.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            sheet.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back }; sheet.triangles = new[] { 0, 2, 1, 1, 2, 3 }; return sheet;
        }

        void LateUpdate()
        {
            bool on = sonar.TryGetFrame(view, out var f) && f.BoatId == boat; if (face.enabled != on) face.enabled = on; if (!on) return;
            var p = sonar.Picture(view); if (p != shown) { shown = p; mine.SetTexture(Map, p); }
        }
        void OnDestroy() { if (mine != null) Destroy(mine); }
    }
}
