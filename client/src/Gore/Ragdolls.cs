using System;
using System.Collections.Generic;
using EFT;
using EFT.Interactive;
using EFT.Ballistics;
using HarmonyLib;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static class Ragdolls
    {
        static bool patched;
        internal static bool On => patched && Plugin.RagdollsOn.Value && !EspLink.Present;
        internal static bool PushOn => patched && (Plugin.RagdollsOn.Value || EspLink.Present);
        static readonly Dictionary<Corpse, float> born = new Dictionary<Corpse, float>(Atsuko.BloodFlow.Spt5.PtrEq<Corpse>.I);
        static readonly HashSet<Corpse> allCorpses = new HashSet<Corpse>(Atsuko.BloodFlow.Spt5.PtrEq<Corpse>.I);
        internal static HashSet<Corpse> Corpses => allCorpses;
        static readonly HashSet<Corpse> espThrows = new HashSet<Corpse>(Atsuko.BloodFlow.Spt5.PtrEq<Corpse>.I), knownDeath = new HashSet<Corpse>(Atsuko.BloodFlow.Spt5.PtrEq<Corpse>.I);
        
        static void NoteDeath(Corpse c)
        {
            try
            {
                if (!EspLink.Present) return;
                var p = c.GetComponent<Player>() ?? c.GetComponentInParent<Player>();
                if (p == null) return;
                if (knownDeath.Count > 400) { knownDeath.Clear(); espThrows.Clear(); }
                knownDeath.Add(c);
                var dt = p.LastDamageInfo.DamageType;
                bool thrown = ((int)dt & 0x3C00824) != 0;
                if (thrown) espThrows.Add(c);
                if (deathNotes++ < 8) Plugin.Detail($"[Gore] corpse of {p.Profile?.Nickname}: died by {dt}, {(thrown ? "ESP throws it" : "blasts in the next 3 s are ours to push")}");
            }
            catch { }
        }
        static int deathNotes;
        static bool BlastFree(Corpse c) => c != null && knownDeath.Contains(c) && !espThrows.Contains(c);
        static bool Old(Corpse c) => !EspLink.Present || (c != null && born.TryGetValue(c, out var b) && Time.time - b > 3f) || (c != null && !born.ContainsKey(c));

        static readonly Dictionary<Corpse, float> firstStill = new Dictionary<Corpse, float>(Atsuko.BloodFlow.Spt5.PtrEq<Corpse>.I);
        static readonly Dictionary<Corpse, float> lastPush = new Dictionary<Corpse, float>(Atsuko.BloodFlow.Spt5.PtrEq<Corpse>.I);
        sealed class Woken { public Corpse C; public float Last; }
        static readonly List<Woken> woken = new List<Woken>();
        sealed class Blast { public Vector3 P; public float R, S, Until; public bool Bodies; public readonly HashSet<Rigidbody> Done = new HashSet<Rigidbody>(Atsuko.BloodFlow.Spt5.PtrEq<Rigidbody>.I); }
        static readonly List<Blast> blasts = new List<Blast>();
        static readonly List<(Vector3 p, float t, float r, float s, bool pack)> recent = new List<(Vector3, float, float, float, bool)>();

        internal static float Power(Vector3 at)
        {
            float real = 0f, told = 0f, now = Time.time; bool pack = false;
            foreach (var b in recent)
            {
                if (now - b.t > 3f || (b.p - at).sqrMagnitude > 0.04f) continue;
                pack |= b.pack;
                if (b.s < 0f) told = Mathf.Max(told, -b.s); else real += b.s;
            }
            float s = Mathf.Max(real, told);
            if (!pack) return Mathf.Clamp(1f + (s - 120f) / 160f, 1f, 2.2f);
            return 1f + (Mathf.Clamp(1f + s / 160f, 1f, 2.2f) - 1f) * Mathf.Max(0f, Plugin.PackBlast.Value);
        }

        internal static bool JustBlasted(Vector3 c, float near, float age)
        {
            foreach (var b in recent) if (b.r >= 1.5f && Time.time - b.t <= age && (b.p - c).sqrMagnitude < near * near) return true;
            return false;
        }

        internal static bool RecentBlast(Vector3 c, out Vector3 at, out float reach)
        {
            at = c; reach = 0f; float best = float.MaxValue, now = Time.time;
            foreach (var b in recent)
            {
                if (now - b.t > 3f) continue;
                float d = (b.p - c).sqrMagnitude, lim = Mathf.Max(b.r, 6f);
                if (d < lim * lim && d < best) { best = d; at = b.p; reach = b.r; }
            }
            return best < float.MaxValue;
        }
        static float vanillaSleep = -1f, appliedSleep = -1f, nextSettle;
        internal static int Pushes, Rewoken, Refrozen, BlastPushes;

        internal static void Init(Harmony h)
        {
            try
            {
                var still = typeof(Ragdolls).GetMethod(nameof(StillPost), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
                foreach (var t in new[] { typeof(Corpse), typeof(ObservedCorpse) })
                {
                    var m = AccessTools.DeclaredMethod(t, nameof(Corpse.CheckCorpseIsStill));
                    if (m != null) h.Patch(m, postfix: new HarmonyMethod(still));
                }
                foreach (var n in new[] { "ApplyTransformSyncs", "BeginSettle", "UpdateSettle" })
                {
                    var mv = AccessTools.DeclaredMethod(typeof(ObservedCorpse), n);
                    if (mv != null) h.Patch(mv, prefix: new HarmonyMethod(typeof(Ragdolls), nameof(SnapPre)));
                    else Plugin.Log.LogWarning("[Gore] ObservedCorpse." + n + " not found: Fika may pull pushed bodies back to the host's copy");
                }
                var mk = AccessTools.Method(typeof(Corpse), nameof(Corpse.TryToCreateRagdoll));
                if (mk != null) h.Patch(mk, postfix: new HarmonyMethod(typeof(Ragdolls), nameof(CreatedPost)));
                var rt = AccessTools.Property(typeof(Corpse), "Ragdoll")?.PropertyType;
                var rs = rt != null ? AccessTools.DeclaredMethod(rt, "Start") : null;
                if (rs != null) h.Patch(rs, postfix: new HarmonyMethod(typeof(Ragdolls), nameof(RagdollStartPost)));
                else Plugin.Log.LogWarning("[Gore] ragdoll Start not found: a rebuilt ragdoll of a halved body may pull the halves together");
                var gp = rt != null ? AccessTools.DeclaredMethod(rt, "GetPartsTogether") : null;
                if (gp != null) h.Patch(gp, prefix: new HarmonyMethod(typeof(Ragdolls), nameof(TogetherPre)));
                else Plugin.Log.LogWarning("[Gore] GetPartsTogether not found: the halves of a cut body may jump together when it comes to rest");
                var sl = AccessTools.Method(typeof(EFT.AssetsManager.PlayerRigidbodySleepHierarchy), "TryPutToSleep");
                if (sl != null) h.Patch(sl, prefix: new HarmonyMethod(typeof(Ragdolls), nameof(SleepPre)));
                else Plugin.Log.LogWarning("[Gore] TryPutToSleep not found: parts of a falling body may stiffen early");
                var ex = System.Linq.Enumerable.FirstOrDefault(typeof(Grenade).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public), m => m.Name == nameof(Grenade.Explosion) && m.GetParameters().Length >= 3);
                if (ex != null) h.Patch(ex, postfix: new HarmonyMethod(typeof(Ragdolls), nameof(BlastPost)));
                else Plugin.Log.LogWarning("[Gore] Grenade.Explosion not found: no blast pushes on bodies");
                patched = true;
                Plugin.Log.LogInfo($"[Gore] own ragdoll physics patched ({(Plugin.RagdollsOn.Value ? "on" : "off in the settings")}; they step aside for Euphoria Style Physics only with its support on)");
            }
            catch (Exception e) { Plugin.Log.LogError("[Gore] ragdoll patches: " + e.Message); }
        }

        static bool TogetherPre(CorpseRagdoll __instance)
        {
            try
            {
                var js = __instance._jointSpawners;
                if (js == null) return true;
                Transform half = null;
                foreach (var j in js) if (j != null && (half = Cutter.HalfOf(j.transform)) != null) break;
                if (half == null) return true;
                int left = 0;
                foreach (var j in js)
                {
                    if (j == null || j.connectedBody == null) continue;
                    var to = j.connectedBody.transform;
                    if (j.transform.IsChildOf(half) != to.IsChildOf(half)) { left++; continue; }
                    j.transform.position = Fast.TPoint(to, j.connectedAnchor);
                }
                if (halvesKept++ < 20) Plugin.Detail($"[Gore] cut in half: body came to rest, the halves stay apart ({left} waist joint(s) skipped)");
                return false;
            }
            catch (Exception e) { Fail("parts together", e); return true; }
        }
        static int halvesKept;

        static void RagdollStartPost(object __instance)
        {
            long ht = Atsuko.BloodFlow.HookTime.Start();
            try { Cutter.RagdollRebuilt(__instance); } catch { } finally { Atsuko.BloodFlow.HookTime.End("ragdoll start", ht); }
        }

        static void CreatedPost(Corpse __instance)
        {
            long ht = Atsuko.BloodFlow.HookTime.Start();
            try { CreatedInner(__instance); } finally { Atsuko.BloodFlow.HookTime.End("corpse made", ht); }
        }
        static void CreatedInner(Corpse __instance)
        {
            try
            {
                if (__instance == null) return;
                if (born.Count > 400) born.Clear();
                born[__instance] = Time.time;
                if (allCorpses.Count > 600) allCorpses.RemoveWhere(x => x == null);
                allCorpses.Add(__instance);
                NoteDeath(__instance);
                if (!On) return;
                if (__instance.Ragdoll != null) __instance.Ragdoll._keepRigidbody = true;
                NoteParts(__instance);
                Track(__instance);
                BodySync.OnRagdoll(__instance);
            }
            catch { }
        }

        sealed class CalmState { public Corpse C; public EFT.AssetsManager.PlayerRigidbodySleepHierarchy[] Parts; public float Since = -1f; public int Frame = -1; }
        static readonly Dictionary<Corpse, CalmState> calms = new Dictionary<Corpse, CalmState>(Atsuko.BloodFlow.Spt5.PtrEq<Corpse>.I);
        static readonly Dictionary<EFT.AssetsManager.PlayerRigidbodySleepHierarchy, CalmState> partOf = new Dictionary<EFT.AssetsManager.PlayerRigidbodySleepHierarchy, CalmState>(Atsuko.BloodFlow.Spt5.PtrEq<EFT.AssetsManager.PlayerRigidbodySleepHierarchy>.I);
        internal static int SleepHeld;
        static void NoteParts(Corpse c)
        {
            var l = c.Ragdoll?._rigidbodySleepHierarchy;
            if (l == null) return;
            if (calms.Count > 300)
            {
                var gone = new List<Corpse>();
                foreach (var kv in calms) if (kv.Key == null) gone.Add(kv.Key);
                foreach (var g in gone) { foreach (var x in calms[g].Parts) if (x != null) partOf.Remove(x); calms.Remove(g); }
            }
            var s = new CalmState { C = c, Parts = l.ToArray() };
            calms[c] = s;
            foreach (var x in s.Parts) if (x != null) { x.Reset(); partOf[x] = s; }
        }
        static bool Calm(CalmState s, float now)
        {
            if (s.Frame != Time.frameCount)
            {
                s.Frame = Time.frameCount;
                float lim = Mathf.Max(EFTHardSettings.Instance.CorpseEnergyToSleep, 0.005f); bool slow = true;
                foreach (var x in s.Parts)
                {
                    Rigidbody rb = null; try { rb = x != null && x.RigidbodySpawner != null ? x.RigidbodySpawner.Rigidbody : null; } catch { }
                    if (rb != null && !rb.isKinematic && rb.GetMassNormalizedKineticEnergy() >= lim) { slow = false; break; }
                }
                if (!slow) s.Since = -1f; else if (s.Since < 0f) s.Since = now;
            }
            return s.Since >= 0f && now - s.Since > 0.6f;
        }
        static bool SleepPre(EFT.AssetsManager.PlayerRigidbodySleepHierarchy __instance, ref bool __result)
        {
            try
            {
                if (!On || __instance == null || !partOf.TryGetValue(__instance, out var s) || s.C == null || BodySync.Following(s.C)) return true;
                float now = Time.time;
                bool young = born.TryGetValue(s.C, out var b) && now - b < Plugin.RagdollAwake.Value;
                bool pushed = lastPush.TryGetValue(s.C, out var p) && now - p < 3f;
                if (!Calm(s, now) || young || pushed) { SleepHeld++; __result = false; return false; }
            }
            catch { }
            return true;
        }

        static void StillPost(Corpse __instance, ref bool __result)
        {
            if (!__result || !On || __instance == null) return;
            float now = Time.time;
            if (!born.TryGetValue(__instance, out var f) && !firstStill.TryGetValue(__instance, out f)) { firstStill[__instance] = f = now; }
            bool young = now - f < Plugin.RagdollAwake.Value;
            if (!young && now - f < 25f && calms.TryGetValue(__instance, out var cm) && !Calm(cm, now)) { __result = false; return; }
            bool pushed = lastPush.TryGetValue(__instance, out var p) && now - p < 3f;
            if (young || pushed) __result = false;
        }

        internal static void ModBlast(Vector3 at, float reach)
        {
            if (recent.Count >= 16) recent.RemoveAt(0);
            recent.Add((at, Time.time, reach, -reach * 20f, true));
            VcLink.BlastAt(at, reach);
            if (Plugin.RagdollBlast.Value <= 0f || reach < 0.3f) return;
            float r = Mathf.Clamp(reach, 0.3f, 15f);
            float sc = Mathf.Clamp01(reach / 5f); sc *= sc;
            Plugin.Detail($"[Gore] mod weapon blast: reach {reach:0.0} m, push x{sc:0.00}");
            if (sc < 0.02f) return;
            if (blasts.Count < 8) blasts.Add(new Blast { P = at, R = r, S = sc, Until = Time.time + 1.5f, Bodies = PushOn });
        }

        static void BlastPost(IExplosiveItem grenadeItem, UnityEngine.Vector3 grenadePosition)
        {
            try
            {
                if (recent.Count >= 16) recent.RemoveAt(0);
                recent.Add((grenadePosition, Time.time, grenadeItem != null ? grenadeItem.MaxExplosionDistance : 5f, grenadeItem != null ? grenadeItem.GetStrength : 0f, GoreOps.PackBlast(grenadeItem)));
                VcLink.BlastAt(grenadePosition, grenadeItem != null ? grenadeItem.MaxExplosionDistance : 5f);
                if (grenadeItem != null && grenadeItem.GetStrength > 0f)
                    try
                    {
                        float st = grenadeItem.GetStrength, rad = (grenadeItem.MinExplosionDistance + grenadeItem.MaxExplosionDistance) * 0.5f;
                        float imp = st * 0.5f * 190f * Time.fixedDeltaTime;
                        string At(float d) => rad > d ? (imp * (1f - d / rad) / 10f).ToString("0.0") : "0";
                        Plugin.Detail($"[Gore] blast strength {st:0.#}, reach {grenadeItem.MinExplosionDistance:0.#}-{grenadeItem.MaxExplosionDistance:0.#} m, fixed step {Time.fixedDeltaTime:0.0000}: VC would push a 10 kg body part {At(1f)} m/s at 1 m, {At(2f)} at 2 m, {At(4f)} at 4 m (per collider hit)");
                    }
                    catch { }
                if (Plugin.RagdollBlast.Value <= 0f || grenadeItem == null) return;
                float raw = grenadeItem.MaxExplosionDistance;
                if (raw < 0.3f) return;
                float r = Mathf.Clamp(raw, 0.3f, 15f);
                float sc = Mathf.Clamp01(raw / 5f); sc *= sc;
                Plugin.Detail($"[Gore] blast {grenadeItem.As<EFT.InventoryLogic.Item>()?.TemplateId}: reach {raw:0.0} m, push x{sc:0.00}");
                if (sc < 0.02f) return;
                if (blasts.Count < 8) blasts.Add(new Blast { P = grenadePosition, R = r, S = sc, Until = Time.time + 1.5f, Bodies = PushOn });
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] blast push: " + e.Message); }
        }

        internal static void Shot(Collider col, Vector3 dir, Vector3 point, float energyJ, Player owner = null, bool killing = false, bool claim = false)
        {
            float k = killing ? Plugin.RagdollKillShot.Value : Plugin.RagdollShot.Value;
            if (!PushOn || col == null || k <= 0f) return;
            float imp = Mathf.Clamp(Mathf.Sqrt(Mathf.Max(energyJ, 50f)) * 0.3f, 2f, 18f)    * k;
            if (!killing && Push(col, dir.normalized * imp, point)) return;
            if (owed.Count < 64) owed.Add(new Owed { Col = col, Imp = dir.normalized * imp, Pt = col.transform.InverseTransformPoint(point), Until = Time.time + 0.8f, P = owner, Claim = claim, Killing = killing });
        }
        sealed class Owed { public Collider Col; public Vector3 Imp, Pt; public float Until; public Player P; public bool Claim, Killing; }
        static readonly List<Owed> owed = new List<Owed>();
        internal static int OwedPaid, OwedLost;
        static void PayOwed(float now)
        {
            for (int i = owed.Count - 1; i >= 0; i--)
            {
                var o = owed[i];
                if (o.Col == null) { owed.RemoveAt(i); continue; }
                if (o.Killing && o.P != null && Shots.Living(o.P)) { if (now > o.Until) owed.RemoveAt(i); continue; }
                if (o.Claim && o.P != null && BodySync.On) { try { BodySync.Claim(o.P, "shot"); } catch { } o.Claim = false; }
                if (Push(o.Col, o.Imp, Fast.TPoint(o.Col.transform, o.Pt))) { owed.RemoveAt(i); OwedPaid++; continue; }
                if (now > o.Until) { owed.RemoveAt(i); OwedLost++; }
            }
        }

        static bool Ready(Collider col, out Corpse c, out Rigidbody rb, bool blast = false)
        {
            rb = null; c = col != null ? col.GetComponentInParent<Corpse>() : null;
            if (!ReadyBody(c, blast)) return false;
            rb = col.attachedRigidbody;
            return rb != null && !rb.isKinematic;
        }

        static bool ReadyBody(Corpse c, bool blast)
        {
            if (c == null || c.Ragdoll == null || !(Old(c) || (blast && BlastFree(c)))) return false;
            if (BodySync.Following(c)) return false;
            var r = c.Ragdoll;
            if (r._isPhysicsDone) { if (!Rewake(c)) return false; }
            else { try { r.WakeUp(); } catch (Exception e) { Fail("ragdoll wake", e); } }
            return true;
        }

        static bool Push(Collider col, Vector3 impulse, Vector3 point)
        {
            try
            {
                if (!Ready(col, out var c, out var rb)) return false;
                rb.AddForceAtPosition(impulse, point, ForceMode.Impulse);
                Poke(c);
                Pushes++;
                return true;
            }
            catch (Exception e) { Fail("ragdoll push", e); return false; }
        }

        static readonly HashSet<string> failed = new HashSet<string>();
        static int failCount;
        internal static void Fail(string what, Exception e)
        {
            if (failed.Add(what)) Plugin.Log.LogWarning($"[Gore] {what}: {e}");
            else if (++failCount % 50 == 0) Plugin.Log.LogWarning($"[Gore] {what}: {e.Message} ({failCount} errors so far)");
        }

        static readonly HashSet<Corpse> pushedEver = new HashSet<Corpse>(Atsuko.BloodFlow.Spt5.PtrEq<Corpse>.I);
        static int moveSkips;
        static bool SnapPre(ObservedCorpse __instance)
        {
            if (!PushOn || __instance == null || !(pushedEver.Contains(__instance) || BodySync.Synced(__instance))) return true;
            if (moveSkips++ == 0) Plugin.Log.LogInfo("[Gore] Fika corpse sync: our pushed bodies are no longer pulled back to the host's copy");
            return false;
        }

        internal static void Pushed(Corpse c) { if (c != null) Poke(c); }

        static void Poke(Corpse c)
        {
            float now = Time.time;
            if (pushedEver.Count > 600) pushedEver.RemoveWhere(x => x == null);
            pushedEver.Add(c);
            lastPush[c] = now;
            foreach (var w in woken) if (w.C == c) { w.Last = now; return; }
        }

        internal static bool WakeBody(Player p)
        {
            try
            {
                var c = ((Component)p).GetComponentInChildren<Corpse>(true) ?? ((Component)p).GetComponentInParent<Corpse>();
                if (c == null || c.Ragdoll == null) return false;
                if (BodySync.Following(c)) return false;
                if (c.Ragdoll._isPhysicsDone) Rewake(c); else c.Ragdoll.WakeUp();
                Poke(c);
                return true;
            }
            catch (Exception e) { Fail("wake body", e); return false; }
        }

        static bool Rewake(Corpse c)
        {
            var r = c != null ? c.Ragdoll : null;
            if (r == null || r._rigidbodySpawners == null) return false;
            bool any = false;
            foreach (var s in r._rigidbodySpawners)
            {
                Rigidbody rb = null;
                try { rb = s != null ? s.Rigidbody : null; } catch { rb = null; }
                if (rb == null) continue;
                if (rb.isKinematic)
                {
                    rb.isKinematic = false;
                    rb.collisionDetectionMode = r._collisionDetectionMode;
                    rb.maxDepenetrationVelocity = r._maxDepenetrationVelocity;
                    try { PhysicsExtensions.UpdateController.SupportRigidbody(rb, 0f, null); } catch (Exception e) { Fail("rewake support", e); }
                }
                rb.WakeUp();
                any = true;
            }
            if (!any) return false;
            if (r._rigidbodySleepHierarchy != null)
                foreach (var hsl in r._rigidbodySleepHierarchy)
                    if (hsl != null) { try { hsl.Reset(); } catch (Exception e) { Fail("rewake sleep reset", e); } }
            bool listed = false;
            foreach (var w in woken) if (w.C == c) { listed = true; break; }
            if (!listed) { woken.Add(new Woken { C = c, Last = Time.time }); Rewoken++; }
            return true;
        }

        internal static void Tick()
        {
            if (!patched) return;
            try { EspLink.Tick(); } catch { }
            float now = Time.time;
            if (owed.Count > 0) { try { PayOwed(now); } catch (Exception e) { owed.Clear(); Fail("owed push", e); } }
            if (now > nextSettle)
            {
                nextSettle = now + 1f;
                try
                {
                    var hs = EFTHardSettings.Instance;
                    if (hs != null)
                    {
                        if (vanillaSleep < 0f) vanillaSleep = hs.CorpseEnergyToSleep;
                        float want = On ? vanillaSleep * Plugin.RagdollSettle.Value : vanillaSleep;
                        if (Mathf.Abs(want - appliedSleep) > 1e-6f) { hs.CorpseEnergyToSleep = want; appliedSleep = want; }
                    }
                }
                catch { }
                if (firstStill.Count > 400) { firstStill.Clear(); lastPush.Clear(); }
            }
            if (now > nextNet) { nextNet = now + 2f; try { SafetyNet(now); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] body freeze: " + e.Message); } }
            if (now > nextCap) { nextCap = now + 0.5f; try { Cap(); } catch (Exception e) { Fail("moving body limit", e); } }
            for (int i = blasts.Count - 1; i >= 0; i--)
            {
                var b = blasts[i];
                try { DoBlast(b); } catch (Exception e) { Fail("blast push", e); }
                if (now > b.Until) blasts.RemoveAt(i);
            }
            if (!PushOn) return;
            for (int i = woken.Count - 1; i >= 0; i--)
            {
                var w = woken[i];
                if (w.C == null || w.C.Ragdoll == null) { woken.RemoveAt(i); continue; }
                if (now - w.Last < 2.5f) continue;
                var r = w.C.Ragdoll;
                bool still = now - w.Last > 12f;
                if (!still)
                {
                    still = true;
                    foreach (var s in r._rigidbodySpawners)
                    {
                        var rb = s != null ? s.Rigidbody : null;
                        if (rb != null && !rb.isKinematic && rb.GetMassNormalizedKineticEnergy() > 0.02f) { still = false; break; }
                    }
                }
                if (!still) continue;
                woken.RemoveAt(i);
                try
                {
                    foreach (var s in r._rigidbodySpawners)
                    {
                        Rigidbody rb = null; try { rb = s != null ? s.Rigidbody : null; } catch { }
                        if (rb == null) continue;
                        try { PhysicsExtensions.UpdateController.UnsupportRigidbody(rb); } catch (Exception e) { Fail("refreeze unsupport", e); }
                        rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
                        rb.isKinematic = true;
                    }
                    r.GetPartsTogether();
                    Refrozen++;
                }
                catch (Exception e) { Fail("refreeze", e); }
            }
        }

        sealed class Body { public Corpse C; public float Born; }
        static readonly List<Body> bodies = new List<Body>();
        static float nextNet;
        internal static void Track(Corpse c)
        {
            if (c == null) return;
            if (bodies.Count > 300) bodies.RemoveAll(b => b.C == null);
            foreach (var b in bodies) if (b.C == c) return;
            bodies.Add(new Body { C = c, Born = Time.time });
        }
        internal static int NetFrozen, CapFrozen, MostLoose;

        static float nextCap;
        static readonly List<(Corpse c, float d)> loose = new List<(Corpse, float)>();
        static readonly HashSet<Corpse> looseSeen = new HashSet<Corpse>(Atsuko.BloodFlow.Spt5.PtrEq<Corpse>.I);
        static void Cap()
        {
            int cap = Plugin.RagdollMaxMoving.Value;
            if (cap <= 0 || !On) return;
            var eye = Cutter.Eye();
            if (eye == null) return;
            Vector3 e = eye.position;
            loose.Clear(); looseSeen.Clear();
            void Consider(Corpse c)
            {
                if (c == null || c.Ragdoll == null || c.Ragdoll._rigidbodySpawners == null || !looseSeen.Add(c)) return;
                foreach (var sp in c.Ragdoll._rigidbodySpawners)
                {
                    Rigidbody rb = null; try { rb = sp != null ? sp.Rigidbody : null; } catch { }
                    if (rb != null && !rb.isKinematic) { loose.Add((c, (rb.worldCenterOfMass - e).sqrMagnitude)); return; }
                }
            }
            foreach (var b in bodies) Consider(b.C);
            foreach (var w in woken) Consider(w.C);
            if (loose.Count > MostLoose) MostLoose = loose.Count;
            if (loose.Count <= cap) return;
            loose.Sort((a, b) => b.d.CompareTo(a.d));
            int over = loose.Count - cap;
            float now = Time.time;
            foreach (var (c, d) in loose)
            {
                if (over <= 0 || d < 15f * 15f) break;
                if (lastPush.TryGetValue(c, out var lp) && now - lp < 1f) continue;
                var r = c.Ragdoll;
                bool moving = false;
                foreach (var sp in r._rigidbodySpawners)
                {
                    Rigidbody rb = null; try { rb = sp != null ? sp.Rigidbody : null; } catch { }
                    if (rb != null && !rb.isKinematic && rb.GetMassNormalizedKineticEnergy() > 0.05f) { moving = true; break; }
                }
                if (moving) continue;
                foreach (var sp in r._rigidbodySpawners)
                {
                    Rigidbody rb = null; try { rb = sp != null ? sp.Rigidbody : null; } catch { }
                    if (rb == null || rb.isKinematic) continue;
                    try { PhysicsExtensions.UpdateController.UnsupportRigidbody(rb); } catch (Exception ex) { Fail("limit unsupport", ex); }
                    rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
                    rb.isKinematic = true;
                }
                for (int i = woken.Count - 1; i >= 0; i--) if (woken[i].C == c) woken.RemoveAt(i);
                CapFrozen++; over--;
            }
        }
        static void SafetyNet(float now)
        {
            float soft = Mathf.Max(Plugin.RagdollAwake.Value + 15f, 30f), hard = soft + 60f;
            for (int i = bodies.Count - 1; i >= 0; i--)
            {
                var b = bodies[i];
                var c = b.C;
                if (c == null || c.Ragdoll == null) { bodies.RemoveAt(i); continue; }
                float age = now - b.Born;
                if (age < soft) continue;
                if (lastPush.TryGetValue(c, out var lp) && now - lp < 5f) continue;
                bool inWoken = false;
                foreach (var w in woken) if (w.C == c) { inWoken = true; break; }
                if (inWoken) continue;
                var r = c.Ragdoll;
                bool anyLoose = false, moving = false;
                foreach (var s in r._rigidbodySpawners)
                {
                    var rb = s != null ? s.Rigidbody : null;
                    if (rb == null || rb.isKinematic) continue;
                    anyLoose = true;
                    if (rb.GetMassNormalizedKineticEnergy() > 0.05f) moving = true;
                }
                if (!anyLoose) { if (r._isPhysicsDone) bodies.RemoveAt(i); continue; }
                if (moving && age < hard) continue;
                foreach (var s in r._rigidbodySpawners)
                {
                    var rb = s != null ? s.Rigidbody : null;
                    if (rb == null || rb.isKinematic) continue;
                    PhysicsExtensions.UpdateController.UnsupportRigidbody(rb);
                    rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
                    rb.isKinematic = true;
                }
                NetFrozen++;
            }
        }

        static int blastLogs;
        static void DoBlast(Blast b)
        {
            float speed = 7f * b.S * Plugin.RagdollBlast.Value;
            if (b.Bodies)
            {
                float r2 = b.R * b.R;
                int bodiesNow = 0, partsNow = 0, waiting = 0;
                foreach (var c in allCorpses)
                {
                    try
                    {
                        if (c == null || c.Ragdoll == null || c.Ragdoll._rigidbodySpawners == null) continue;
                        bool inReach = false, allDone = true;
                        foreach (var sp in c.Ragdoll._rigidbodySpawners)
                        {
                            Rigidbody rb = null; try { rb = sp != null ? sp.Rigidbody : null; } catch { }
                            if (rb == null || b.Done.Contains(rb)) continue;
                            allDone = false;
                            if ((rb.worldCenterOfMass - b.P).sqrMagnitude <= r2) { inReach = true; break; }
                        }
                        if (!inReach || allDone) continue;
                        if (!ReadyBody(c, true)) { waiting++; continue; }
                        int parts = 0;
                        foreach (var sp in c.Ragdoll._rigidbodySpawners)
                        {
                            Rigidbody rb = null; try { rb = sp != null ? sp.Rigidbody : null; } catch { }
                            if (rb == null || b.Done.Contains(rb) || rb.isKinematic) continue;
                            if ((rb.worldCenterOfMass - b.P).sqrMagnitude > r2) continue;
                            b.Done.Add(rb);
                            rb.AddExplosionForce(speed, b.P, b.R, 0.8f, ForceMode.VelocityChange);
                            parts++;
                        }
                        if (parts > 0) { Poke(c); BlastPushes++; bodiesNow++; partsNow += parts; if (BodySync.On && BodySync.IAmLead) BodySync.Claim(c, "blast push"); }
                        else waiting++;
                    }
                    catch (Exception e) { Fail("blast push (one body)", e); }
                }
                if ((bodiesNow > 0 || (waiting > 0 && Time.time > b.Until - 0.05f)) && blastLogs++ < 40)
                    Plugin.Detail($"[Gore] blast push: {bodiesNow} body(ies), {partsNow} part(s) at {Time.time:0.00}{(waiting > 0 ? $", {waiting} in reach not movable yet" : "")}");
            }
            foreach (var lb in LimbBody.All.ToArray())
            {
                var rb = lb != null ? lb.Rb : null;
                if (rb == null || b.Done.Contains(rb) || (rb.worldCenterOfMass - b.P).sqrMagnitude > b.R * b.R) continue;
                lb.Wake();
                b.Done.Add(rb);
                rb.AddExplosionForce(speed, b.P, b.R, 0.8f, ForceMode.VelocityChange);
            }
        }

        static readonly Dictionary<Corpse, Transform> roots = new Dictionary<Corpse, Transform>(Atsuko.BloodFlow.Spt5.PtrEq<Corpse>.I);
        static readonly List<Corpse> rootsGone = new List<Corpse>();
        internal static void CorpseRoots(List<Transform> into)
        {
            rootsGone.Clear();
            foreach (var c in allCorpses)
            {
                if (c == null) continue;
                if (!roots.TryGetValue(c, out var t))
                {
                    Player p = null;
                    try { p = c.GetComponent<Player>() ?? c.GetComponentInParent<Player>(); } catch { }
                    t = p != null && !p.IsYourPlayer ? ((Component)p).transform : null;
                    roots[c] = t;
                }
                if (t != null) into.Add(t);
            }
            if (roots.Count > allCorpses.Count + 50) { foreach (var k in roots.Keys) if (k == null || !allCorpses.Contains(k)) rootsGone.Add(k); foreach (var k in rootsGone) roots.Remove(k); }
        }

        internal static int AwakeParts()
        {
            int n = 0;
            foreach (var c in allCorpses)
            {
                try
                {
                    if (c == null || c.Ragdoll == null || c.Ragdoll._rigidbodySpawners == null) continue;
                    foreach (var sp in c.Ragdoll._rigidbodySpawners)
                    {
                        Rigidbody rb = null; try { rb = sp != null ? sp.Rigidbody : null; } catch { }
                        if (rb != null && !rb.isKinematic && !rb.IsSleeping()) n++;
                    }
                }
                catch { }
            }
            foreach (var lb in LimbBody.All) { var rb = lb != null ? lb.Rb : null; if (rb != null && !rb.isKinematic && !rb.IsSleeping()) n++; }
            return n;
        }

        internal static string Summary() { var t = $"ragdolls: pushes {Pushes} (late {OwedPaid}, too late {OwedLost}), blast pushes {BlastPushes}, woken {Rewoken}, frozen again {Refrozen}, frozen late {NetFrozen}, frozen by the limit {CapFrozen}, most loose at once {MostLoose}"; MostLoose = 0; return t; }
    }
}
