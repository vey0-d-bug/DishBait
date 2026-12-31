using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>A moored buoy: it rides the waves that are drawn, leans with them and swings a little on its chain. Far away it rests, because nobody can see it move.</summary>
    public sealed class Afloat : MonoBehaviour
    {
        const float Seen = 700; Vector3 place; Quaternion turn; SectorRig rig; float height; Vector3 up = Vector3.up, tilt;
        void Awake() { place = transform.position; turn = transform.rotation; rig = GetComponentInParent<SectorRig>(); }
        void LateUpdate()
        {
            if (rig == null || !Views.TryCover(out var view) || ((Vector3)view.Position - place).sqrMagnitude > Seen * Seen) return; float dt = Mathf.Min(Time.deltaTime, .1f), y = rig.Sample(place.x, place.z, out var n);
            height = Mathf.Lerp(height, y, 1 - Mathf.Exp(-4 * dt)); Vector3 want = (n - up) * 9 - tilt * 1.6f; tilt += want * dt; up = (up + tilt * dt).normalized; transform.SetPositionAndRotation(new Vector3(place.x, place.y + height, place.z), Quaternion.FromToRotation(Vector3.up, up) * turn);
        }
    }
}
