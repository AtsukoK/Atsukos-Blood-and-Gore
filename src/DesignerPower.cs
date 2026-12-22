using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using G = Atsuko.Gore.Plugin;

namespace Atsuko.BloodFlow
{
    // 1.2.67 (user: the calibre power was hard to find, most people will tune it): every calibre's Power on one page, the master Round
    // power on top, and per calibre what that power does right now (worked out with the same formulas and settings the hits use,
    // the calibre's own values included: CalMods.Enter swaps them in for the sums, Done puts the master back).
    internal static class PowerPage
    {
        internal sealed class Row { public string Line1, Line2; public float Raw, P, Joules; public bool Pellets; }
        static readonly Dictionary<string, Row> cache = new Dictionary<string, Row>();
        static float cacheAt = -1f;
        internal static void Dirty() => cacheAt = -1f;

        static int K => CalMods.K("power");
        internal static float Get(string cal) => CalMods.Get(cal, K);
        internal static void Set(string cal, float v) { CalMods.Set(cal, K, v); Dirty(); }

        internal static Row Of(Dummy.Round r)
        {
            if (Time.unscaledTime - cacheAt > 0.3f) { cache.Clear(); cacheAt = Time.unscaledTime; }
            if (cache.TryGetValue(r.Cal, out var row)) return row;
            row = Work(r);
            cache[r.Cal] = row;
            return row;
        }

        static string Pct(float f) => f >= 0.995f ? "always" : f <= 0.0005f ? "never" : $"{f * 100f:0}%";

        static Row Work(Dummy.Round r)
        {
            var row = new Row();
            var a = r.Loads.Count > 0 ? r.Loads[Mathf.Clamp(r.Default, 0, r.Loads.Count - 1)] : null;
            if (a == null) { row.Line1 = "(no ammo found)"; return row; }
            if (CalMods.CurrentCal != null) { row.Line1 = "…"; return row; }   // a hit is being worked out right now: next refresh
            row.Joules = 0.5f * a.BulletMassGram * 0.001f * a.InitialSpeed * a.InitialSpeed;
            row.Pellets = a.ProjectileCount > 1;
            try
            {
                CalMods.Enter(r.Cal);   // this calibre's multipliers and own settings, as on a real hit
                float raw = Atsuko.Gore.Shots.Raw(row.Joules, 0.92f);
                float P = Atsuko.Gore.Shots.Punch(row.Joules, 0.92f);
                row.Raw = raw; row.P = P;
                // 1.3.0.1 Realistic ballistics: the head feels hard penetrators less (PH), and they tunnel more (same sums as Shots.HeadShot)
                float penT = Atsuko.Gore.Shots.PenT(a.PenetrationPower, row.Joules, row.Pellets, a.FragmentationChance), fx = Atsuko.Gore.Shots.FragX(a.FragmentationChance, row.Joules, row.Pellets), PH = P * Atsuko.Gore.Shots.PenScaleOf(penT) * fx, rawH = raw * Atsuko.Gore.Shots.PenScaleOf(penT) * fx;
                float burst = CalMods.X("headburst");
                bool dyn = Atsuko.Gore.Head.Blowouts;
                // head: the killing shot
                string head;
                if (row.Pellets && G.PelletHead.Value != Atsuko.Gore.PelletMode.AddTogether)
                    head = G.PelletHead.Value == Atsuko.Gore.PelletMode.TightGroupBlowsOut ? "head: small pellet holes; a tight group up close blows it out" : "head: small pellet holes";
                else if (G.HeadFull.Value && burst > 0f && CalMods.X("headfull") > 0f && PH >= G.HeadFullFrom.Value)
                    head = "head: EVERY hit " + (dyn && !G.HeadBlowWhole.Value ? "is the biggest blowout" : "explodes the whole head");
                else
                {
                    float chance = G.HeadBurstByRound.Value ? 1f - Mathf.Pow(1f - Mathf.Clamp(G.HeadKillBurst.Value, 0f, 0.999f), Mathf.Pow(PH, 3.5f)) : G.HeadKillBurst.Value;
                    chance = Mathf.Clamp01(chance * burst);
                    float whole = G.HeadFull.Value ? chance * Mathf.Clamp01(G.HeadFullChance.Value * burst * PH * PH * PH * CalMods.X("headfull")) : 0f;
                    // 1.2.69: the clean tunnel is rolled after the whole head and takes the place of a burst (Shots.HeadShot)
                    float tun = Atsuko.Gore.HeadMorph.On && P >= 0.8f ? Mathf.Clamp01(Atsuko.Gore.Shots.TunnelChance(penT) * CalMods.X("headhole")) : 0f;
                    float tunnel = (1f - whole) * tun, blow = whole + (chance - whole) * (1f - tun);
                    head = dyn ? $"killing head shot: blowout {Pct(blow)} (takes ~{Atsuko.Gore.Head.ShareOf(PH) * 100f:0}% of the head), biggest blowout {Pct(whole)}"
                               : $"killing head shot: burst {Pct(blow)}, whole head {Pct(whole)}";
                    head += Atsuko.Gore.HeadMorph.On ? (P >= 0.8f ? $"; clean tunnel {Pct(tunnel)} (any head hit)" : "; clean tunnel: too weak (needs power 0.8)") : "";
                }
                if (!row.Pellets && CalMods.X("headfull") <= 0f) head += "; whole head: never (switched off for this round)" + (G.WholeKeptBlood.Value && CalMods.X("wholeblood") > 0f ? ", its pieces and blood still come" : "");
                float hx = Mathf.Max(G.HeadWeakest.Value, rawH) * Atsuko.Gore.Shots.Power;
                if (!row.Pellets) head += hx >= 0.85f ? "; exit wound: always" : "; exit wound: 35%";
                if (penT > 0f || fx > 1.0001f) head += $"; realistic ballistics: pen {a.PenetrationPower:0}{(G.RealFrag.Value ? $", frag {a.FragmentationChance:0.00}" : "")}, head feels x{PH / Mathf.Max(1e-4f, P):0.00}";
                else if (G.RealBallistics.Value && !row.Pellets && a.PenetrationPower > 0f) head += G.RealBypassJ.Value > 0f && row.Joules >= G.RealBypassJ.Value ? $"; realistic ballistics: big round, not changed" : $"; realistic ballistics: pen {a.PenetrationPower:0}, expands (not changed)";
                // body
                float strength = 0.92f * P;
                float wound = Mathf.Sqrt(Mathf.Clamp(strength, 0.5f, 2f)) / Mathf.Sqrt(0.92f);
                string body = $"wounds x{wound:0.00} of a 5.45";
                if (!G.Cutting) body += "; no cuts (paint only)";
                else if (G.PaintFirst) body += P >= G.CutAtOnce.Value ? "; chest/belly CUT OPEN at once" : "; chest/belly open once painted deep";
                // limbs (dead bodies)
                string limbs;
                if (!G.Dismember.Value) limbs = "limbs: off";
                else
                {
                    float lx = CalMods.X("limboff"), p3 = Mathf.Max(1e-4f, P * P * P);
                    float easeL = Mathf.Max(0.01f, G.DismemberEase.Value * lx * G.LegEase.Value), easeA = Mathf.Max(0.01f, G.DismemberEase.Value * lx * G.ArmEase.Value);
                    int hl = Mathf.CeilToInt(G.LimbSpotHits.Value / easeL / p3), ha = Mathf.CeilToInt(G.LimbSpotHits.Value / easeA / p3);
                    limbs = lx <= 0f ? "limbs: never" : $"leg off after {hl} hit(s) on one spot, arm {ha}";
                    if (lx > 0f && P >= G.BigCutPunch.Value) limbs += $"; each hit takes it at once: leg {Pct(Mathf.Clamp01(G.BigCutChance.Value * easeL))}, arm {Pct(Mathf.Clamp01(G.BigCutChance.Value * easeA))}";
                    if (lx > 0f) limbs += $"; killing shot takes the leg {Pct(Mathf.Clamp01(G.KillLimbChance.Value * easeL * P * P))}";
                }
                row.Line1 = head;
                row.Line2 = body + "  |  " + limbs;
            }
            catch (Exception e) { row.Line1 = "(could not work it out: " + e.Message + ")"; }
            finally { CalMods.Done(); }
            return row;
        }
    }
}
