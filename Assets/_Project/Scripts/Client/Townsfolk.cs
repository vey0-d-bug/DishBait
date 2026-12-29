using System.Collections.Generic;
using Leviathan.Core;
using Leviathan.Net;
using UnityEngine;

namespace Leviathan.Client
{
    /// <summary>Residents of Timberline Marina: scenery people who talk, work and rest on the deck. Anglers come from the server.</summary>
    public sealed class Townsfolk : MonoBehaviour
    {
        static readonly (float x, float z, float yaw, string pose, float lift)[] Spots = { (-4.6f, 14.6f, 70, "talk", 0), (-3.5f, 14.1f, 330, "talk", 0), (-2.7f, 15.4f, 235, "talk", 0), (-3.9f, 15.8f, 150, "talk", 0), (1.5f, 12.2f, 60, "talk", 0), (2.2f, 11.3f, 30, "work", 0), (4.9f, 11.3f, 335, "talk", 0), (5.3f, 12.6f, 280, "work", 0), (-7.7f, 9.0f, 78, "sit", 0), (-12.7f, 16.3f, 90, "sit", 0), (-9.2f, 22f, 200, "walk", 0), (-10.4f, 26.4f, 160, "talk", 0), (-9.7f, 25.6f, 330, "talk", 0), (3.6f, 27.4f, 200, "talk", 0), (4.4f, 26.5f, 320, "talk", 0), (16.2f, 32.6f, 170, "talk", 0), (24f, 33.6f, 90, "talk", 0) };
        /// <summary>One person at the marina. Facing is set while they talk to somebody.</summary>
        public sealed class Resident { public AvatarView View; public Vector3 Home; public float Yaw, Phase, Turn, Walked; public string Pose; public int Index; public Vector3? Facing; }
        readonly List<Resident> list = new(); public static Townsfolk Instance { get; private set; } public IReadOnlyList<Resident> People => list;
        void OnEnable() => Instance = this; void OnDisable() { if (Instance == this) Instance = null; }
        /// <summary>The nearest person within reach, a little in favour of whoever stands in front of the player.</summary>
        public Resident Closest(Vector3 at, Vector3 ahead, float reach) { Resident best = null; float score = float.MaxValue; foreach (var r in list) { Vector3 d = r.View.transform.position - at; d.y = 0; float m = d.magnitude; if (m > reach) continue; float s = m * (1.4f - .6f * Vector3.Dot(d / Mathf.Max(.01f, m), ahead)); if (s < score) { score = s; best = r; } } return best; }
        void Start() { var app = App.Instance; if (app == null) return; int i = 0; foreach (var s in Spots) { var a = AvatarView.Create(app.Assets, transform, i * 5 + 1, false); a.HasRod = false; list.Add(new Resident { View = a, Home = new Vector3(s.x, WorldLayout.DeckTop, s.z), Yaw = s.yaw, Pose = s.pose, Phase = i * 1.7f, Index = i }); i++; } }
        void Update()
        {
            var app = App.Instance; if (app == null || app.Rig == null) return; foreach (var r in list) { var (a, home, yaw, pose, phase) = (r.View, r.Home, r.Yaw, r.Pose, r.Phase); var st = new PlayerState { State = AnglerState.Idle, Gear = Loadout.Starter }; Vector3 p = home; Quaternion q = Quaternion.Euler(0, yaw, 0); float speed = 0; if (pose == "walk") { if (r.Facing == null) r.Walked += Time.deltaTime; float t = Mathf.PingPong(r.Walked * 1.1f + phase, 14); bool back = Mathf.Repeat((r.Walked * 1.1f + phase) / 14, 2) > 1; p += q * Vector3.forward * t; if (back) q *= Quaternion.Euler(0, 180, 0); speed = r.Facing == null ? 1.1f : 0; a.Pose = r.Facing == null ? null : "talk"; } else a.Pose = pose; float want = 0; if (r.Facing is { } you && pose != "sit") { Vector3 d = you - p; want = Mathf.DeltaAngle(q.eulerAngles.y, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg); } r.Turn = Mathf.MoveTowardsAngle(r.Turn, want, Time.deltaTime * 240); q *= Quaternion.Euler(0, r.Turn, 0); a.Tick(st, p, q, speed, p, Vector3.zero, app.Cam.transform.position, app.Rig, false, Quaternion.identity, Time.deltaTime, null); }
        }
    }
}
