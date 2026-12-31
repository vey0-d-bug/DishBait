using System;
using System.Collections.Generic;
using Leviathan.Net;
using Leviathan.Reef;

namespace Leviathan.Client
{
    /// <summary>Joins the reef simulation of this PC to those of friends, through whatever server the player is on. Alone it is the same path with nobody at the other end. Knows no Unity, so tests run it as it is.</summary>
    public sealed class ReefFriends
    {
        public readonly NetClient Net; public readonly ReefShare Share; readonly ReefSim sim; readonly uint me; ReefRoster roster = new();
        /// <summary>The server has been asked for a place, and it has given one.</summary>
        public bool Asked { get; private set; } public bool In { get; private set; }
        /// <summary>This PC runs the free fish and the AI anglers.</summary>
        public bool IsKeeper => In && Share.IsKeeper;
        public IReadOnlyList<uint> People => roster.People; public bool Company => In && roster.People.Count > 1;

        public ReefFriends(ReefSim sim, NetClient net) { this.sim = sim; Net = net; me = net.Id; Share = new ReefShare(sim, net.ReefSend); }
        public void Join() { if (Asked) return; Asked = true; Net.Reef.Clear(); Net.ReefRun(me, true); }
        /// <summary>Takes in what arrived, in order. True when the simulation started over, so rod and line are at the start again.</summary>
        public bool Poll(Action stock)
        {
            bool anew = false; while (Net.Reef.Count > 0)
            {
                var n = Net.Reef.Dequeue(); if (!Asked) continue; if (n.Roster == null) { if (In) Share.Hear(n.From, n.Data); continue; }
                roster = n.Roster; if (!roster.People.Contains(me)) { In = false; continue; } uint world = sim.Session.WorldNumber; Share.Rule(roster.Keeper, roster.Reign, me, roster.People, stock); In = true; anew |= sim.Session.WorldNumber != world;
            }
            return anew;
        }
        public void Leave() { if (!Asked) return; if (In) Share.Leave(ReefShare.Heir(roster.People, me)); Net.ReefRun(me, false); Asked = In = false; roster = new ReefRoster(); }

        /// <summary>An AI angler, whose rod the keeper runs.</summary>
        public bool IsBot(uint id) => roster.Bots.Contains(id);
        /// <summary>Whose PC runs this angler, by the numbers of the simulation: 0 is the keeper.</summary>
        public uint PlayerOf(uint id) => id == roster.Keeper || IsBot(id) ? 0 : id;
    }
}
