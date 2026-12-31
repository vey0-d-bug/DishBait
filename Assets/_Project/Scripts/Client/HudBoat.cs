using System;
using System.Collections.Generic;
using Leviathan.Core;
using Leviathan.Net;
using UnityEngine;
using UnityEngine.UIElements;

namespace Leviathan.Client
{
    /// <summary>The boat menu with its two choices, outboards and New Jersey's limits, and the ruler of the catch screen.</summary>
    public sealed partial class Hud
    {
        VisualElement boatMenu; public bool BoatMenuOpen => boatMenu.visible;
        readonly Button[] enginePick = new Button[Outboards.All.Length]; readonly VisualElement[] engineCard = new VisualElement[Outboards.All.Length]; Button limitSwitch; Label limitNote; VisualElement limitTable; Label boatHint;
        void BuildBoatMenu()
        {
            boatMenu = Box<VisualElement>(root, 560, 130, 560, null, null, null, s => { GlassBox(s, 16); s.backgroundColor = new Color(.05f, .08f, .1f, .86f); s.paddingLeft = s.paddingRight = 32; s.paddingTop = 22; s.paddingBottom = 26; });
            var head = Row(boatMenu, Justify.SpaceBetween); Text(head, "YOUR BOAT", 34, Ink, true); Btn(head, "Close  [O]", () => ShowBoatMenu(false), 140).style.marginRight = 0;
            Text(boatMenu, "OUTBOARDS", 21, Ice, true).style.marginTop = 14; var row = Row(boatMenu); row.style.alignItems = Align.Stretch;
            for (int i = 0; i < Outboards.All.Length; i++)
            {
                int k = i; var d = Outboards.All[i]; var c = engineCard[i] = new VisualElement(); GlassBox(c.style); c.style.flexGrow = 1; c.style.flexBasis = 0; c.style.marginTop = 8; c.style.marginRight = i + 1 < Outboards.All.Length ? 14 : 0; c.style.paddingLeft = c.style.paddingRight = 20; c.style.paddingTop = 16; c.style.paddingBottom = 16; row.Add(c);
                Text(c, d.Name, 28, Ink, true); Text(c, d.About, 17, Dim).style.marginTop = 2; enginePick[i] = Btn(c, "", () => app.Net.SetBoat(k, app.Net.Profile.NoLimits)); enginePick[i].style.marginRight = 0; enginePick[i].style.marginTop = 14;
            }
            boatHint = Text(boatMenu, "Both are free and drive the same. Under way, they change once the boat slows down.", 16, Dim); boatHint.style.marginTop = 8;
            Text(boatMenu, "SIZE AND CATCH LIMITS", 21, Ice, true).style.marginTop = 22; var line = Row(boatMenu, Justify.SpaceBetween); limitNote = Text(line, "", 18, Ink); limitNote.style.whiteSpace = WhiteSpace.Normal; limitNote.style.width = 530; limitSwitch = Btn(line, "", () => app.Net.SetBoat(app.Net.Profile.Engine, !app.Net.Profile.NoLimits), 170); limitSwitch.style.marginRight = 0;
            limitTable = new VisualElement(); limitTable.style.marginTop = 12; boatMenu.Add(limitTable); Text(boatMenu, JerseyLimits.Source + ". In the game it is always mid-June.", 15, Dim).style.marginTop = 10; boatMenu.visible = false;
        }
        public void ShowBoatMenu(bool on) { boatMenu.visible = on; boatSig = null; }
        static VisualElement TableRow(VisualElement p, Color c, bool bold, string kind, string size, string number, string kept)
        {
            var r = Row(p); r.style.height = 28; foreach (var (s, w, a) in new[] { (kind, 230f, TextAnchor.MiddleLeft), (size, 170f, TextAnchor.MiddleLeft), (number, 170f, TextAnchor.MiddleLeft), (kept, 150f, TextAnchor.MiddleRight) }) Text(r, s, 18, c, bold, a).style.width = w; return r;
        }
        string boatSig;
        void TickBoatMenu(NetClient n)
        {
            var p = n.Profile; int day = WorldClock.DayOf(n.World.ClockSeconds); string sig = $"{p.Engine} {p.NoLimits} {day} {(p.Today.Day == day ? p.Today.Kept.Count : 0)}"; if (sig == boatSig) return; boatSig = sig;
            for (int i = 0; i < enginePick.Length; i++) { string model = Outboards.All[i].Model; bool here = model == null || app.Assets.Has(model), mine = p.Engine == i; enginePick[i].text = !here ? "Not in this build yet" : mine ? "On your boat" : "Put on the boat"; enginePick[i].SetEnabled(here && !mine); var s = engineCard[i].style; s.borderTopColor = s.borderBottomColor = s.borderLeftColor = s.borderRightColor = mine && here ? Ice : Edge; }
            limitSwitch.text = p.NoLimits ? "Limits: off" : "Limits: on"; limitNote.text = p.NoLimits ? "Off: you may keep any fish. The ruler still shows its length." : "On: short fish go back, and any over the day's number.";
            limitTable.Clear(); limitTable.style.opacity = p.NoLimits ? .5f : 1; TableRow(limitTable, Dim, true, "FISH", "SMALLEST", "A DAY", "KEPT TODAY");
            foreach (var r in JerseyLimits.Rules) { int bag = JerseyLimits.Bag(r), had = p.Today.Count(r.Species, day); TableRow(limitTable, Ink, false, Species.Get(r.Species).Name, r.MinInches > 0 ? FishRuler.TextOfInches(r.MinInches) : "any size", bag == int.MaxValue ? "no limit" : bag == 0 ? "closed" : $"{bag}", $"{had}"); }
        }

        // ---- The ruler of the catch screen
        FishTape tape; Label revRule; Button keepBtn;
        /// <summary>Lays the landed fish on the ruler, and says whether it may be kept.</summary>
        void Measure(in FishState f)
        {
            float metres = Species.Get(f.Species).LengthFor(f.Kg); var v = app.MayKeep(f.Species, f.Kg); bool jersey = app.Net.World.Sector == SectorId.JerseyReef; var rule = jersey && !app.Net.Profile.NoLimits ? JerseyLimits.For(f.Species) : null; tape.style.display = revRule.style.display = jersey ? DisplayStyle.Flex : DisplayStyle.None; keepBtn.SetEnabled(v == CatchVerdict.Keep); keepBtn.style.opacity = v == CatchVerdict.Keep ? 1 : .4f; if (!jersey) return;
            tape.Lay(metres, rule?.MinInches ?? 0, v == CatchVerdict.Keep, f.Species is SpeciesId.SummerFlounder or SpeciesId.ClearnoseSkate); revRule.style.color = v == CatchVerdict.Keep ? Ink : Amber;
            revRule.text = v != CatchVerdict.Keep ? JerseyLimits.Why(v, f.Species, metres) + " Let it go with [L]." : app.Net.Profile.NoLimits ? "The limits are switched off in the boat menu [O]." : rule is { MinInches: > 0 } ? $"Long enough. The smallest you may keep is {FishRuler.TextOfInches(rule.MinInches)}." : "Any size may be kept.";
        }
    }
}
