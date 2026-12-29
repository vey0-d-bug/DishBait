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
        readonly List<(AvatarView a, Vector3 home, float yaw, string pose, float phase)> list = new();
        void Start() { var app = App.Instance; if (app == null) return; int i = 0; foreach (var s in Spots) { var a = AvatarView.Create(app.Assets, transform, i * 5 + 1, false); a.HasRod = false; list.Add((a, new Vector3(s.x, WorldLayout.DeckTop, s.z), s.yaw, s.pose, i * 1.7f)); i++; } }
        void Update()
        {
            var app = App.Instance; if (app == null || app.Rig == null) return; foreach (var (a, home, yaw, pose, phase) in list) { var st = new PlayerState { State = AnglerState.Idle, Gear = Loadout.Starter }; Vector3 p = home; Quaternion q = Quaternion.Euler(0, yaw, 0); float speed = 0; if (pose == "walk") { float t = Mathf.PingPong(Time.time * 1.1f + phase, 14); bool back = Mathf.Repeat((Time.time * 1.1f + phase) / 14, 2) > 1; p += q * Vector3.forward * t; if (back) q *= Quaternion.Euler(0, 180, 0); speed = 1.1f; a.Pose = null; } else a.Pose = pose; a.Tick(st, p, q, speed, p, Vector3.zero, app.Cam.transform.position, app.Rig, false, Quaternion.identity, Time.deltaTime, null); }
        }
    }
}
