using System;
using System.Collections.Generic;
using EFT;
using EFT.Interactive;
using HarmonyLib;
using UnityEngine;

namespace Atsuko.Gore
{
    // 0.9.3 (user 2026-12-07): own ragdoll physics in place of Visceral Combat's, off by itself when VC is installed.
    // Why vanilla bodies feel stiff (decompiled CorpseRagdoll.WorkingCycle): after 1 s every part that is slow enough is put to
    // sleep EVERY frame from then on (PlayerRigidbodySleepHierarchy.MustBeSleeping never resets), the body is made kinematic as soon
    // as all parts sleep, and its rigidbodies are removed once it is out of sight; a later shot cannot move it.
    // Here: the body stays loose for a while (and for 3 s after every push), parts settle at a lower energy, a shot on a dead body
    // pushes the part it hit (by the round's energy), an explosion throws the dead round it, a body already frozen is woken for the
    // push and frozen again when it lies still, and the rigidbodies are kept (kinematic) so old bodies can still be moved.
    // Physics is local on each machine (Fika does not sync these pushes): bodies may lie a little differently for each player.
    internal static class Ragdolls
    {
        static bool patched;
        // 1.0.59: VC was looked for in Awake, before VC itself had loaded (log: type not found), so both ragdoll systems ran together.
        // Now asked the first time it matters (in a raid every plugin is loaded)
        static int vc = -1;
        internal static bool VcPresent
        {
            get
            {
                if (vc < 0)
                {
                    bool f = BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("com.servph.VisceralCombat");
                    vc = f ? 1 : 0;
                    Plugin.Log.LogInfo(f ? "[Gore] Visceral Combat found: own ragdoll physics stay off (VC does them)" : "[Gore] Visceral Combat not installed");
                }
                return vc == 1;
            }
        }
        internal static bool On => patched && Plugin.RagdollsOn.Value && !VcPresent && !EspLink.Present;
        // 1.0.67 (user: grenades and rounds hardly move bodies already dead): Euphoria Style Physics pushes and throws only bodies
        // still DYING (rounds into a dying body, blast throw of the ones the blast kills); a body already dead got no push from
        // anyone, as our pushes stepped aside for ESP. Now shot / blast pushes on dead bodies stay on with ESP, from 3 s after death
        // (ESP's dying phase has its own pushes). The rest of our ragdoll physics (keeping bodies loose) still steps aside.
        // with ESP installed "Own ragdoll physics" has nothing else to do, so these follow only Shot push / Explosion push (0 = off)
        internal static bool PushOn => patched && !VcPresent && (Plugin.RagdollsOn.Value || EspLink.Present);
        static readonly Dictionary<Corpse, float> born = new Dictionary<Corpse, float>();
        static bool Old(Corpse c) => !EspLink.Present || (c != null && born.TryGetValue(c, out var b) && Time.time - b > 3f) || (c != null && !born.ContainsKey(c));

        static readonly Dictionary<Corpse, float> firstStill = new Dictionary<Corpse, float>();
        static readonly Dictionary<Corpse, float> lastPush = new Dictionary<Corpse, float>();
        sealed class Woken { public Corpse C; public float Last; }
        static readonly List<Woken> woken = new List<Woken>();
        sealed class Blast { public Vector3 P; public float R, S, Until; public bool Bodies; public readonly HashSet<Rigidbody> Done = new HashSet<Rigidbody>(); }
        static readonly List<Blast> blasts = new List<Blast>();
        static readonly List<(Vector3 p, float t, float r)> recent = new List<(Vector3, float, float)>();

        // the blast that most likely killed someone at c: the nearest of the last 3 s within its reach (at least 6 m)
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
                var mk = AccessTools.Method(typeof(Corpse), nameof(Corpse.TryToCreateRagdoll));
                if (mk != null) h.Patch(mk, postfix: new HarmonyMethod(typeof(Ragdolls), nameof(CreatedPost)));
                var ex = System.Linq.Enumerable.FirstOrDefault(typeof(Grenade).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public), m => m.Name == nameof(Grenade.Explosion) && m.GetParameters().Length >= 3);   // 1.0.7: the static one (the instance overload has no parameters: patch failed)
                if (ex != null) h.Patch(ex, postfix: new HarmonyMethod(typeof(Ragdolls), nameof(BlastPost)));
                else Plugin.Log.LogWarning("[Gore] Grenade.Explosion not found: no blast pushes on bodies");
                patched = true;
                Plugin.Log.LogInfo($"[Gore] own ragdoll physics patched ({(Plugin.RagdollsOn.Value ? "on" : "off in the settings")}; they step aside for Visceral Combat or Euphoria Style Physics)");
            }
            catch (Exception e) { Plugin.Log.LogError("[Gore] ragdoll patches: " + e.Message); }
        }

        // keep the rigidbodies when the body is out of sight (vanilla removes them: the body could never move again)
        static void CreatedPost(Corpse __instance)
        {
            try
            {
                if (__instance == null) return;
                if (born.Count > 400) born.Clear();
                born[__instance] = Time.time;
                if (!On) return;
                if (__instance.Ragdoll != null) __instance.Ragdoll._keepRigidbody = true;
                Track(__instance);
            }
            catch { }
        }

        // the game asks every frame whether the body lies still (then it is frozen): not while it is young or was just pushed
        static void StillPost(Corpse __instance, ref bool __result)
        {
            if (!__result || !On || __instance == null) return;
            float now = Time.time;
            if (!firstStill.TryGetValue(__instance, out var f)) { firstStill[__instance] = f = now; }
            bool young = now - f < Plugin.RagdollAwake.Value;
            bool pushed = lastPush.TryGetValue(__instance, out var p) && now - p < 3f;
            if (young || pushed) __result = false;
        }

        static void BlastPost(IExplosiveItem grenadeItem, Vector3 grenadePosition)
        {
            try
            {
                // 1.0.18: every blast is remembered (where, when, how big) for the explosion kill (limbs, chest opening):
                // the DamageInfo's origin was never filled in (log: "blast origin not known" every time)
                if (recent.Count >= 16) recent.RemoveAt(0);
                recent.Add((grenadePosition, Time.time, grenadeItem != null ? grenadeItem.MaxExplosionDistance : 5f));
                VcLink.BlastAt(grenadePosition, grenadeItem != null ? grenadeItem.MaxExplosionDistance : 5f);   // 1.0.39: dead bodies near it
                // 1.0.62 (user: match VC's grenade throw): what Visceral Combat would have done here, for comparing with ESP's
                // "thrown by a blast at X m/s" lines. VC: AddExplosionForce(strength * 0.5 * 190, pos, radius = random min..max reach),
                // ForceMode.Force once = impulse force * fixed step, falling off linearly to 0 at the radius
                if (grenadeItem != null && grenadeItem.GetStrength > 0f)
                    try
                    {
                        float st = grenadeItem.GetStrength, rad = (grenadeItem.MinExplosionDistance + grenadeItem.MaxExplosionDistance) * 0.5f;
                        float imp = st * 0.5f * 190f * Time.fixedDeltaTime;
                        string At(float d) => rad > d ? (imp * (1f - d / rad) / 10f).ToString("0.0") : "0";
                        Plugin.Log.LogInfo($"[Gore] blast strength {st:0.#}, reach {grenadeItem.MinExplosionDistance:0.#}-{grenadeItem.MaxExplosionDistance:0.#} m, fixed step {Time.fixedDeltaTime:0.0000}: VC would push a 10 kg body part {At(1f)} m/s at 1 m, {At(2f)} at 2 m, {At(4f)} at 4 m (per collider hit)");
                    }
                    catch { }
                // 1.0.62: cut-off limbs are ours, so a blast throws them also when Euphoria Style Physics / VC throw the bodies
                if (Plugin.RagdollBlast.Value <= 0f || grenadeItem == null) return;
                // 1.0.14 (user: .50 cal impacts next to bodies threw them): explosive rounds go through Grenade.Explosion too, with a tiny
                // blast; it was raised to 2 m and given a grenade's full push. Now the push and its reach follow the real blast size:
                // a grenade (5 m and more) pushes fully, a round's small blast only nudges what lies right by it
                float raw = grenadeItem.MaxExplosionDistance;
                if (raw < 0.3f) return;
                float r = Mathf.Clamp(raw, 0.3f, 15f);
                float sc = Mathf.Clamp01(raw / 5f); sc *= sc;
                Plugin.Log.LogInfo($"[Gore] blast {(grenadeItem as EFT.InventoryLogic.Item)?.TemplateId}: reach {raw:0.0} m, push x{sc:0.00}");
                if (sc < 0.02f) return;
                // bodies killed by this blast become ragdolls a moment later: looked for over 0.6 s
                if (blasts.Count < 8) blasts.Add(new Blast { P = grenadePosition, R = r, S = sc, Until = Time.time + 0.6f, Bodies = PushOn });
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] blast push: " + e.Message); }
        }

        // a round hit a dead body: a push on the part it hit, by the round's energy (J)
        internal static void Shot(Collider col, Vector3 dir, Vector3 point, float energyJ)
        {
            if (!PushOn || col == null || Plugin.RagdollShot.Value <= 0f) return;
            float imp = Mathf.Clamp(Mathf.Sqrt(Mathf.Max(energyJ, 50f)) * 0.3f, 2f, 18f)   /* 1.0.14: cap 30 -> 18 (a .50 cal threw the part) */ * Plugin.RagdollShot.Value;
            Push(col, dir.normalized * imp, point);
        }

        static bool Ready(Collider col, out Corpse c, out Rigidbody rb)
        {
            rb = null; c = col != null ? col.GetComponentInParent<Corpse>() : null;
            if (c == null || c.Ragdoll == null || !Old(c)) return false;
            var r = c.Ragdoll;
            if (r._isPhysicsDone) { if (!Rewake(c)) return false; }
            else r.WakeUp();
            rb = col.attachedRigidbody;
            return rb != null && !rb.isKinematic;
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
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] ragdoll push: " + e.Message); return false; }
        }

        static void Poke(Corpse c)
        {
            float now = Time.time;
            lastPush[c] = now;
            foreach (var w in woken) if (w.C == c) { w.Last = now; return; }
        }

        // a frozen body made loose again (as CorpseRagdoll.Start does); frozen again by Tick when it lies still
        // 1.0.40: wake a whole body (cut in half: both halves move)
        internal static bool WakeBody(Player p)
        {
            try
            {
                var c = ((Component)p).GetComponentInChildren<Corpse>(true) ?? ((Component)p).GetComponentInParent<Corpse>();
                if (c == null || c.Ragdoll == null) return false;
                if (c.Ragdoll._isPhysicsDone) Rewake(c); else c.Ragdoll.WakeUp();
                Poke(c);
                return true;
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Gore] wake body: " + e.Message); return false; }
        }

        static bool Rewake(Corpse c)
        {
            var r = c.Ragdoll;
            bool any = false;
            foreach (var s in r._rigidbodySpawners)
            {
                var rb = s != null ? s.Rigidbody : null;
                if (rb == null) continue;
                if (rb.isKinematic)
                {
                    rb.isKinematic = false;
                    rb.collisionDetectionMode = r._collisionDetectionMode;
                    rb.maxDepenetrationVelocity = r._maxDepenetrationVelocity;
                    PhysicsExtensions.UpdateController.SupportRigidbody(rb, 0f, null);
                }
                rb.WakeUp();
                any = true;
            }
            if (!any) return false;
            foreach (var hsl in r._rigidbodySleepHierarchy) hsl.Reset();
            bool listed = false;
            foreach (var w in woken) if (w.C == c) { listed = true; break; }
            if (!listed) { woken.Add(new Woken { C = c, Last = Time.time }); Rewoken++; }
            return true;
        }

        internal static void Tick()
        {
            if (!patched) return;
            float now = Time.time;
            // lower settle energy (parts keep moving until they really lie still)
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
            for (int i = blasts.Count - 1; i >= 0; i--)
            {
                var b = blasts[i];
                try { DoBlast(b); } catch (Exception e) { Plugin.Log.LogWarning("[Gore] blast push: " + e.Message); }
                if (now > b.Until) blasts.RemoveAt(i);
            }
            if (!PushOn) return;   // frozen bodies we woke for a push are frozen again when still (also alongside ESP)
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
                foreach (var s in r._rigidbodySpawners)
                {
                    var rb = s != null ? s.Rigidbody : null;
                    if (rb == null) continue;
                    PhysicsExtensions.UpdateController.UnsupportRigidbody(rb);
                    rb.collisionDetectionMode = CollisionDetectionMode.Discrete;
                    rb.isKinematic = true;
                }
                r.GetPartsTogether();
                woken.RemoveAt(i);
                Refrozen++;
            }
        }

        // 1.0.59 (user log 2026-12-09: awake physics bodies grew by ~14 per dead body, 250 -> 1280 at 72 bodies, fps 60 -> 30):
        // a body that still has moving parts long after death is frozen here, the way the game freezes one that lies still.
        // Settled = every part slower than a crawl; after the hard limit it is frozen whatever it does.
        sealed class Body { public Corpse C; public float Born; }
        static readonly List<Body> bodies = new List<Body>();
        static float nextNet;
        // bodies the safety net watches: every new one with our physics on; with Euphoria Style Physics only the ones we took over
        internal static void Track(Corpse c)
        {
            if (c == null) return;
            if (bodies.Count > 300) bodies.RemoveAll(b => b.C == null);
            foreach (var b in bodies) if (b.C == c) return;
            bodies.Add(new Body { C = c, Born = Time.time });
        }
        internal static int NetFrozen;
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
                if (inWoken) continue;   // Tick freezes those itself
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

        static readonly Collider[] near = new Collider[256];
        static void DoBlast(Blast b)
        {
            float speed = 7f * b.S * Plugin.RagdollBlast.Value;
            int n = b.Bodies ? Physics.OverlapSphereNonAlloc(b.P, b.R, near, ~0, QueryTriggerInteraction.Ignore) : 0;
            for (int i = 0; i < n; i++)
            {
                var col = near[i];
                var rb0 = col != null ? col.attachedRigidbody : null;
                if (rb0 != null && b.Done.Contains(rb0)) continue;
                if (!(col.GetComponentInParent<Corpse>() is Corpse c0) || c0.Ragdoll == null) continue;
                if (!Ready(col, out var c, out var rb) || b.Done.Contains(rb)) continue;
                b.Done.Add(rb);
                rb.AddExplosionForce(speed, b.P, b.R, 0.8f, ForceMode.VelocityChange);
                Poke(c);
                BlastPushes++;
            }
            // 1.0.2: cut-off limbs lying round are thrown too
            foreach (var lb in LimbBody.All.ToArray())
            {
                var rb = lb != null ? lb.Rb : null;
                if (rb == null || b.Done.Contains(rb) || (rb.worldCenterOfMass - b.P).sqrMagnitude > b.R * b.R) continue;
                lb.Wake();   // 1.0.33: frozen pieces too
                b.Done.Add(rb);
                rb.AddExplosionForce(speed, b.P, b.R, 0.8f, ForceMode.VelocityChange);
            }
        }

        internal static string Summary() => $"ragdolls: pushes {Pushes}, blast pushes {BlastPushes}, woken {Rewoken}, frozen again {Refrozen}, frozen late {NetFrozen}";
    }
}
