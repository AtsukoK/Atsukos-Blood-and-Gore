using System;
using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.Gore
{
    internal static class Gibs
    {
        internal static GameObject Skull, Brain, BrainPieces, Meat, BoneModel, Torso, Guts, GutStrips;
        static Material[] skullM, brainM, meatM, boneM, torsoM, gutsM, stripM;
        internal static Material GutStripMat() => stripM != null ? stripM[0] : null;
        static readonly Queue<GameObject> thrown = new Queue<GameObject>();

        internal static int ClearIn(Bounds box)
        {
            int n = 0; var keep = new Queue<GameObject>();
            foreach (var g in thrown) { if (g == null) continue; if (box.Contains(g.transform.position)) { UnityEngine.Object.Destroy(g); n++; } else keep.Enqueue(g); }
            thrown.Clear(); foreach (var g in keep) thrown.Enqueue(g);
            return n;
        }

        internal static int ClearAll()
        {
            int n = 0;
            foreach (var g in thrown) if (g != null) { UnityEngine.Object.Destroy(g); n++; }
            thrown.Clear(); pending.Clear(); jobs.Clear(); first.Clear(); Flyers.Clear();
            return n;
        }

        internal static bool Ready => Skull != null && Plugin.BoneShader != null;

        internal static GameObject HeadCore;
        internal static Texture3D HeadField;
        internal static Matrix4x4 HeadToCore;
        static Material headAll;
        internal static bool HeadReady => HeadCore != null && HeadField != null && Plugin.HeadShader != null && Plugin.HeadShader.isSupported && headFit;
        static bool headFit;

        internal static Material HeadMat(bool all)
        {
            if (all && headAll != null) return headAll;
            var m = new Material(Plugin.HeadShader);
            m.SetTexture("_Field", HeadField); m.SetFloat("_Seed", UnityEngine.Random.Range(1f, 90f)); m.SetFloat("_Blood", 0.5f);
            m.SetFloat("_KeepCount", all ? -1f : 0f);
            if (all) headAll = m;
            return m;
        }

        static Material headBloody;
        internal static Material HeadBloodyMat()
        {
            if (headBloody != null) return headBloody;
            headBloody = new Material(HeadMat(true));
            headBloody.SetFloat("_Blood", 0.9f); headBloody.SetFloat("_Seed", UnityEngine.Random.Range(1f, 90f));
            return headBloody;
        }

        internal static System.Collections.Generic.List<(GameObject Model, Material[] Mats)> Models()
        {
            var l = new System.Collections.Generic.List<(GameObject, Material[])>();
            void Add(GameObject g, Material[] m) { if (g != null && m != null && m.Length > 0) l.Add((g, m)); }
            Add(Skull, skullM); Add(Brain, brainM); Add(BrainPieces, brainM); Add(Meat, meatM); Add(BoneModel, boneM); Add(Torso, torsoM); Add(Guts, gutsM);
            if (HeadReady) { try { Add(HeadCore, new[] { HeadMat(true), HeadBloodyMat() }); } catch { } }
            if (HeadMorph.On) { try { Add(HeadMorph.SkullModel, HeadMorph.WarmMats()); } catch { } }
            return l;
        }

        internal static void Load(AssetBundle b)
        {
            if (b == null || Plugin.BoneShader == null) return;
            const string M = "Assets/Gore/Models/";
            Skull = b.LoadAs<GameObject>(M + "Skull/skull_pieces.fbx");
            Brain = b.LoadAs<GameObject>(M + "Brain/brain.fbx");
            BrainPieces = b.LoadAs<GameObject>(M + "Brain/brain_pieces.fbx");
            Meat = b.LoadAs<GameObject>(M + "Meat/meat.fbx");
            BoneModel = b.LoadAs<GameObject>(M + "Bone/bone.fbx");
            Torso = b.LoadAs<GameObject>(M + "Torso/torso_pieces.fbx");
            Guts = b.LoadAs<GameObject>(M + "Guts/guts_pieces.fbx");
            GutStrips = b.LoadAs<GameObject>(M + "GutStrips/strips.fbx");
            HeadCore = b.LoadAs<GameObject>(M + "Head/head_core.fbx");
            HeadField = b.LoadAs<Texture3D>(M + "Head/head_field.asset");
            HeadMorph.SkullModel = b.LoadAs<GameObject>(M + "Skull/skull.fbx"); HeadMorph.Wet = b.LoadAs<Shader>("Assets/Gore/GoreSkinWet.shader");
            Plugin.Log.LogInfo($"[Gore] dynamic heads: skull {HeadMorph.SkullModel != null}, wet skin shader {(HeadMorph.Wet == null ? "NOT loaded" : HeadMorph.Wet.isSupported ? "loaded" : "not supported")}");
            headFit = HeadCore != null && HeadMap.Fit(HeadCore, out HeadToCore);
            Plugin.Log.LogInfo($"[Gore] solid head: model {HeadCore != null}, field {HeadField != null}, map {(headFit ? "fitted" : "NOT fitted")}");
            skullM = Mats(b, M + "Skull/skull", new Color(0.72f, 0.64f, 0.54f), 0.45f, 0f, 1f, 2f);
            brainM = Mats(b, M + "Brain/brain", new Color(0.62f, 0.36f, 0.34f), 0.75f, 0f, 1f, 3f);
            meatM = Mats(b, M + "Meat/meat", new Color(0.7f, 0.42f, 0.4f), 0.35f, 0f);
            boneM = Mats(b, M + "Bone/bone", new Color(0.72f, 0.66f, 0.58f), 0.45f, 0f);
            torsoM = Mats(b, M + "Torso/torso", new Color(0.72f, 0.64f, 0.55f), 0.55f, 0f);
            RibBlood();
            Plugin.RibBloodAmt.SettingChanged += (_, __) => RibBlood();
            Plugin.RibFilm.SettingChanged += (_, __) => RibBlood();
            gutsM = Mats(b, M + "Guts/guts", new Color(0.85f, 0.7f, 0.68f), 0.4f, 0f, 1f, 3f);
            if (GutStrips != null) { stripM = Mats(b, M + "GutStrips/strips", new Color(0.85f, 0.66f, 0.63f), 0.45f, 0f); stripM[0].SetFloat("_Rest", 1f); }
            OrganBlood();
            if (Plugin.OrganBloodAmt != null) Plugin.OrganBloodAmt.SettingChanged += (_, __) => OrganBlood();
            if (Plugin.OrganFilm != null) Plugin.OrganFilm.SettingChanged += (_, __) => OrganBlood();
            Plugin.Log.LogInfo($"[Gore] models: skull {Skull != null}, brain {Brain != null}, brain chunks {BrainPieces != null}, meat {Meat != null}, bone {BoneModel != null}, ribcage {Torso != null}, organs {Guts != null}");
        }

        internal static Material HeadPart(string tex, Color tint, float blood, float part) => Mats(Atsuko.BloodFlow.Plugin.Bundle, "Assets/Gore/Models/" + tex, tint, blood, part)[0];

        static Material[] Mats(AssetBundle b, string tex, Color tint, float blood, params float[] parts)
        {
            var main = b.LoadAs<Texture2D>(tex + "_basecolor.png");
            var nrm = b.LoadAs<Texture2D>(tex + "_normal.png");
            var rough = b.LoadAs<Texture2D>(tex + "_roughness.png");
            var list = new Material[parts.Length];
            for (int i = 0; i < parts.Length; i++)
            {
                var m = new Material(Plugin.BoneShader);
                if (main != null) m.SetTexture("_MainTex", main);
                if (nrm != null) m.SetTexture("_BumpMap", nrm);
                if (rough != null) m.SetTexture("_RoughMap", rough);
                m.SetColor("_Tint", tint); m.SetFloat("_Part", parts[i]); m.SetFloat("_Blood", blood); m.SetFloat("_Seed", UnityEngine.Random.Range(1f, 90f));
                list[i] = m;
            }
            return list;
        }

        static void RibBlood()
        {
            if (torsoM == null) return;
            float a = Mathf.Clamp01(Plugin.RibBloodAmt.Value);
            float film = Mathf.Clamp01(Plugin.RibFilm.Value);
            var tint = Color.Lerp(new Color(0.72f, 0.64f, 0.55f), new Color(0.5f, 0.17f, 0.14f), a * 0.75f * (1f - 0.9f * film));
            foreach (var m in torsoM) { if (m == null) continue; m.SetFloat("_Blood", Mathf.Lerp(0.55f, 1.05f, a)); m.SetColor("_Tint", tint); m.SetFloat("_Film", film); }
        }

        static void OrganBlood()
        {
            float a = Plugin.OrganBloodAmt != null ? Mathf.Clamp01(Plugin.OrganBloodAmt.Value) : 0.65f;
            float film = Plugin.OrganFilm != null ? Mathf.Clamp01(Plugin.OrganFilm.Value) : 0f;
            foreach (var l in new[] { gutsM, stripM })
                if (l != null) foreach (var m in l) { if (m == null) continue; m.SetFloat("_Blood", Mathf.Lerp(0.1f, 0.65f, a)); m.SetFloat("_Film", film); }
        }

        internal static Material InsideMat(Shader sh, bool organs)
        {
            var src = (organs ? gutsM : torsoM)[0]; var m = new Material(sh);
            foreach (var n in new[] { "_MainTex", "_BumpMap", "_RoughMap" }) m.SetTexture(n, src.GetTexture(n));
            m.SetColor("_Tint", organs ? new Color(0.60f, 0.43f, 0.41f) : new Color(0.50f, 0.49f, 0.46f)); m.SetFloat("_Organ", organs ? 1f : 0f);
            return m;
        }

        internal enum Kind { Skull, Brain, Meat, Bone, Torso, Guts }

        internal static void Paint(GameObject g, Kind k)
        {
            var mats = k == Kind.Skull ? skullM : k == Kind.Brain ? brainM : k == Kind.Meat ? meatM : k == Kind.Torso ? torsoM : k == Kind.Guts ? gutsM : boneM;
            foreach (var r in g.GetComponentsInChildren<MeshRenderer>(true))
            {
                var mf = r.GetComponent<MeshFilter>();
                int n = mf != null && mf.sharedMesh != null ? mf.sharedMesh.subMeshCount : 1;
                var sm = new Material[n];
                for (int i = 0; i < n; i++) sm[i] = mats[Mathf.Min(i, mats.Length - 1)];
                r.sharedMaterials = sm;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
                ShadowSwitch.Add(r);
            }
        }

        static bool Soft(Material m) => m != null && (Is(gutsM, m) || Is(meatM, m) || Is(brainM, m));
        static bool Is(Material[] l, Material m) { if (l != null) foreach (var x in l) if (x == m) return true; return false; }

        internal static void Throw(Transform piece, Vector3 v, float mass = 0.05f)
        {
            piece.SetParent(null, true);
            var g = piece.gameObject;
            foreach (var tr in g.GetComponentsInChildren<Renderer>(true)) ShadowSwitch.Add(tr);
            var mf = g.GetComponent<MeshFilter>();
            if (Plugin.SimpleGibs.Value)
            {
                var bb0 = mf != null && mf.sharedMesh != null ? (Vector3)mf.sharedMesh.bounds.size : Vector3.one * 0.03f;
                float sc = g.transform.lossyScale.x, size0 = bb0.magnitude * sc;
                if (size0 < 0.08f) foreach (var rr in g.GetComponentsInChildren<Renderer>()) rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var sg = Flyers.Add(g, v, UnityEngine.Random.insideUnitSphere * 18f);
                sg.R = Mathf.Clamp(Mathf.Min(bb0.x, Mathf.Min(bb0.y, bb0.z)) * sc * 0.5f, 0.004f, 0.06f);
                sg.Size = Mathf.Clamp(size0 * 0.6f, 0.01f, 0.08f);
                var mr0 = g.GetComponent<MeshRenderer>();
                if (mr0 != null && Soft(mr0.sharedMaterial)) { sg.Soft = mr0; sg.Span = size0; Wobble.Piece(mr0, v, size0); }
                Keep(g);
                return;
            }
            var box = g.AddComponent<BoxCollider>();
            if (mf != null && mf.sharedMesh != null) { var bb = mf.sharedMesh.bounds; box.center = bb.center; box.size = Vector3.Max(bb.size, Vector3.one * 0.01f); }
            LimbBody.IgnorePlayers(box, 60f);
            var rb = g.AddComponent<Rigidbody>();
            GamePhysics.Add(rb);
            rb.mass = mass; rb.drag = 0.05f; rb.angularDrag = 0.3f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.sleepThreshold = 0.05f;
            rb.velocity = v;
            rb.angularVelocity = UnityEngine.Random.insideUnitSphere * 18f;
            float size = box.size.magnitude * g.transform.lossyScale.x;
            if (size < 0.08f) foreach (var rr in g.GetComponentsInChildren<Renderer>()) rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var gb = g.AddComponent<GibBlood>();
            gb.Size = Mathf.Clamp(size * 0.6f, 0.01f, 0.08f);
            var mr = g.GetComponent<MeshRenderer>();
            if (mr != null && Soft(mr.sharedMaterial)) { gb.Soft = mr; gb.Span = size; Wobble.Piece(mr, v, size); }
            g.AddComponent<GibSettle>();
            Keep(g);
        }

        struct Pending { public Kind K; public Vector3 P, V; public float S, T; }
        static readonly Queue<Pending> pending = new Queue<Pending>();
        static readonly System.Diagnostics.Stopwatch pumpWatch = new System.Diagnostics.Stopwatch();
        static readonly Queue<System.Action> jobs = new Queue<System.Action>();
        static readonly System.Collections.Generic.List<System.Action> first = new System.Collections.Generic.List<System.Action>();
        internal static void LaterFirst(System.Action a) { if (first.Count < 32) { first.Add(a); Hold(); } }
        static int holdFrame = -1, heldFor;
        static void Hold() { if (!InPump) holdFrame = Time.frameCount; }
        internal static void Later(System.Action a) { if (Atsuko.BloodFlow.KillTest.NoPieces) return; if (jobs.Count < 200) { jobs.Enqueue(a); Hold(); } }

        internal static void Spawn(Kind k, Vector3 p, Vector3 v, float scale)
        {
            if (pending.Count > 400 || Atsuko.BloodFlow.KillTest.NoPieces) return;
            pending.Enqueue(new Pending { K = k, P = p, V = v, S = scale, T = Time.time }); Hold();
        }

        internal static bool InPump;
        static float hurryTo = -1f; internal static void Hurry() => hurryTo = Time.unscaledTime + 0.5f;
        internal static void Along(ref Vector3 p, ref Vector3 v, float t0)
        {
            float dt = Mathf.Clamp(Time.time - t0, 0f, 0.1f); if (dt <= 0f) return;
            var g = Physics.gravity; p += v * dt + 0.5f * g * dt * dt; v += g * dt;
        }
        static readonly int sT_gibs_made = Atsuko.Gore.Steps.Id("gibs made");
        internal static void Pump()
        { long __st0 = Atsuko.Gore.Steps.T0(); try {
            if (pending.Count == 0 && jobs.Count == 0 && first.Count == 0) return;
            bool hurry = Time.unscaledTime < hurryTo;
            if (!hurry && Time.frameCount == holdFrame && heldFor < 3) { heldFor++; return; }
            heldFor = 0;
            pumpWatch.Restart();
            int made = 0; double most = pending.Count + jobs.Count > 60 ? 1.5 : 0.6;
            if (hurry) most = Mathf.Max(3f, Plugin.BlastNowMs.Value * 0.5f); else if (Atsuko.BloodFlow.FrameShare.Hold()) most *= 0.5;
            InPump = true;
            try
            {
                if (first.Count > 0) { var fl = first.ToArray(); first.Clear(); foreach (var f in fl) { made++; try { f(); } catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] gib job: " + e.Message); } } }
                while (jobs.Count > 0 && (made < 1 || pumpWatch.Elapsed.TotalMilliseconds < most))
                {
                    var j = jobs.Dequeue(); made++;
                    try { j(); } catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] gib job: " + e.Message); }
                }
                while (pending.Count > 0 && (made < 1 || pumpWatch.Elapsed.TotalMilliseconds < most))
                {
                    var q = pending.Dequeue(); made++;
                    var qp = q.P; var qv = q.V; Along(ref qp, ref qv, q.T);
                    try { SpawnNow(q.K, qp, qv, q.S); } catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] gib: " + e.Message); }
                }
            }
            finally { InPump = false; Atsuko.BloodFlow.FrameShare.Made(pumpWatch.Elapsed.TotalMilliseconds); }
        } finally { Atsuko.Gore.Steps.Add(sT_gibs_made, __st0); } }

        static void SpawnNow(Kind k, Vector3 p, Vector3 v, float scale)
        {
            GameObject src = k == Kind.Meat ? Meat : k == Kind.Bone ? BoneModel : k == Kind.Guts ? Guts : k == Kind.Torso ? Torso : BrainPieces;
            if (src == null) return;
            GameObject one = src;
            if ((k == Kind.Brain || k == Kind.Guts || k == Kind.Torso) && src.transform.childCount > 0)
                one = src.transform.GetChild(UnityEngine.Random.Range(0, src.transform.childCount)).gameObject;
            else if (src.GetComponent<MeshFilter>() == null && src.transform.childCount > 0)
                one = src.transform.GetChild(0).gameObject;
            var g = UnityEngine.Object.Instantiate(one);
            if (!g.activeSelf) g.SetActive(true);
            Transform piece = g.transform;
            Paint(piece.gameObject, k);
            piece.position = p; piece.rotation = UnityEngine.Random.rotation;
            piece.localScale = Vector3.one * scale;
            Throw(piece, v, k == Kind.Bone ? 0.15f : 0.06f);
        }

        internal static string Stats()
        {
            int live = 0, phys = 0;
            foreach (var g in thrown) { if (g == null) continue; live++; if (g.GetComponent<Rigidbody>() != null) phys++; }
            phys += Flyers.Count;
            return $"{live} ({phys} with physics, {pending.Count + jobs.Count} queued)";
        }

        static void Keep(GameObject g)
        {
            thrown.Enqueue(g);
            UnityEngine.Object.Destroy(g, Plugin.GibLife.Value);
            while (thrown.Count > Plugin.MaxGibs.Value)
            {
                var old = thrown.Dequeue();
                if (old != null) UnityEngine.Object.Destroy(old);
            }
        }
    }

    internal sealed class GibBlood : MonoBehaviour
    {
        public GibBlood(System.IntPtr p) : base(p) { }
        public float Size = 0.03f, Span; public Renderer Soft; float nextWobble;
        float born, nextMark, nextSmear; int marks; Vector3 lastP; bool sliding;
        void Awake() { born = Time.time; }
        void OnCollisionEnter(Collision c)
        {
            if (Soft != null && Time.time >= nextWobble && c.relativeVelocity.sqrMagnitude > 0.5f) { nextWobble = Time.time + 0.25f; Wobble.Piece(Soft, c.relativeVelocity, Span); }
            if (marks >= 4 || Time.time < nextMark || Time.time - born > 8f) return;
            if (c.gameObject.GetComponent<GibBlood>() != null) return;
            float sp = c.relativeVelocity.magnitude;
            if (sp < 0.7f || c.contactCount == 0) return;
            var ct = c.GetContact(0);
            Blood.GibHit(ct.point, ct.normal, -c.relativeVelocity, Size * (marks == 0 ? 1f : 0.7f));
            marks++; nextMark = Time.time + 0.15f;
            lastP = ct.point; sliding = true; nextSmear = Time.time + 0.1f;
        }
        void OnCollisionStay(Collision c)
        {
            if (!sliding || Time.time < nextSmear || Time.time - born > 8f || c.contactCount == 0) return;
            if (c.gameObject.GetComponent<GibBlood>() != null) return;
            var ct = c.GetContact(0);
            nextSmear = Time.time + 0.12f;
            if ((ct.point - lastP).sqrMagnitude < 0.03f * 0.03f) return;
            if ((ct.point - lastP).sqrMagnitude < 0.4f * 0.4f) Blood.Smear(lastP, ct.point, ct.normal, Size * 0.45f);
            lastP = ct.point;
        }
        void OnCollisionExit(Collision c) { sliding = false; }
    }

    internal static class SimpleGib
    {
        internal static bool Alive(EFT.Player pl) { try { return pl.HealthController != null && pl.HealthController.IsAlive; } catch { return false; } }
    }

    internal sealed class GibSettle : MonoBehaviour
    {
        public GibSettle(System.IntPtr p) : base(p) { }
        static int bodyMask = -1;
        bool Grounded()
        {
            int mask = Atsuko.BloodFlow.Spray.WorldMask; if (mask == 0) mask = Physics.DefaultRaycastLayers;
            if (bodyMask < 0) { bodyMask = 0; foreach (var n in new[] { "Player", "HitCollider", "Deadbody" }) { int l = LayerMask.NameToLayer(n); if (l >= 0) bodyMask |= 1 << l; } }
            var col = GetComponent<Collider>();
            float down = (col != null ? col.bounds.extents.y : 0.08f) + 0.14f;
            Vector3 from = transform.position + Vector3.up * 0.02f;
            Transform onBody = null;
            foreach (var h in Physics.RaycastAll(from, Vector3.down, down, mask | bodyMask, QueryTriggerInteraction.Ignore))
            {
                if (h.collider == null || h.collider == col) continue;
                if (((1 << h.collider.gameObject.layer) & bodyMask) != 0 || h.collider.attachedRigidbody != null)
                {
                    var onP = h.collider.GetComponentInParent<EFT.Player>();
                    if (h.collider.GetComponent<GibSettle>() == null && onP != null && !SimpleGib.Alive(onP)) onBody = h.collider.transform;
                    continue;
                }
                return true;
            }
            if (onBody != null) { transform.SetParent(onBody, true); return true; }
            return false;
        }
        float born, still, next;
        void Awake() { born = Time.time; next = born + 2f; }
        void Update()
        {
            float now = Time.time;
            if (now < next) return;
            next = now + 0.5f;
            var rb = GetComponent<Rigidbody>();
            if (rb == null) { Destroy(this); return; }
            if (rb.IsSleeping() || rb.velocity.sqrMagnitude < 0.0025f) still += 0.5f; else still = 0f;
            if (still >= 1f || now - born > 15f)
            {
                if (!Grounded())
                {
                    if (now - born > 15f) { Destroy(gameObject); return; }
                    rb.WakeUp(); still = 0f; return;
                }
                Destroy(rb);
                var col = GetComponent<Collider>(); if (col != null) Destroy(col);
                var gb = GetComponent<GibBlood>(); if (gb != null) Destroy(gb);
                PieceMerge.Add(gameObject);
                Destroy(this);
            }
        }
    }
}
