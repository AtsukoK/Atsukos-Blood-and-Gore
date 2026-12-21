using System;
using System.Collections.Generic;
using UnityEngine;

namespace Atsuko.Gore
{
    // The models from gore.bundle (Tripo models, see Gore/SourceArt and SESSION_NOTES): the broken skull (16 vault pieces + the face),
    // a brain whole and in 8 chunks, a meat chunk, a broken bone. Each submesh gets an Atsuko/Gore/Bone material: _Part 0 the model's
    // own surface, 1 the skull's inner wall, 2 a bone break, 3 a soft tissue break.
    // Thrown pieces get a box collider + rigidbody; at most Plugin.MaxGibs at once (the oldest go first).
    internal static class Gibs
    {
        internal static GameObject Skull, Brain, BrainPieces, Meat, BoneModel, Torso, Guts, GutStrips;
        static Material[] skullM, brainM, meatM, boneM, torsoM, gutsM, stripM;
        internal static Material GutStripMat() => stripM != null ? stripM[0] : null;   // 1.2.91.23
        static readonly Queue<GameObject> thrown = new Queue<GameObject>();

        // 1.0.107: every thrown piece gone at once (GoreApi.ClearPieces, the Body Cleanup mod)
        // 1.1.26 hit designer: the thrown pieces inside a box only (the test room)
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
            thrown.Clear(); pending.Clear(); jobs.Clear();
            return n;
        }

        internal static bool Ready => Skull != null && Plugin.BoneShader != null;

        // the solid head (tools/head_core.py): its pieces, the layer field, root space -> the model's own space (HeadMap)
        internal static GameObject HeadCore;
        internal static Texture3D HeadField;
        internal static Matrix4x4 HeadToCore;
        static Material headAll;
        internal static bool HeadReady => HeadCore != null && HeadField != null && Plugin.HeadShader != null && Plugin.HeadShader.isSupported && headFit;
        static bool headFit;

        // a head's own material (its keep balls set on it), or the shared one that draws all of a piece (thrown pieces)
        internal static Material HeadMat(bool all)
        {
            if (all && headAll != null) return headAll;
            var m = new Material(Plugin.HeadShader);
            m.SetTexture("_Field", HeadField); m.SetFloat("_Seed", UnityEngine.Random.Range(1f, 90f)); m.SetFloat("_Blood", 0.5f);
            m.SetFloat("_KeepCount", all ? -1f : 0f);
            if (all) headAll = m;
            return m;
        }

        // (0.8.7, user: bits a bit more bloody and reddish) the solid head drawn bloodier, for the small skull bits a burst throws
        static Material headBloody;
        internal static Material HeadBloodyMat()
        {
            if (headBloody != null) return headBloody;
            headBloody = new Material(HeadMat(true));
            headBloody.SetFloat("_Blood", 0.9f); headBloody.SetFloat("_Seed", UnityEngine.Random.Range(1f, 90f));
            return headBloody;
        }

        // 1.1.2: each model with the materials it is drawn with (the shader warm-up while loading)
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
            Skull = b.LoadAsset<GameObject>(M + "Skull/skull_pieces.fbx");
            Brain = b.LoadAsset<GameObject>(M + "Brain/brain.fbx");
            BrainPieces = b.LoadAsset<GameObject>(M + "Brain/brain_pieces.fbx");
            Meat = b.LoadAsset<GameObject>(M + "Meat/meat.fbx");
            BoneModel = b.LoadAsset<GameObject>(M + "Bone/bone.fbx");
            Torso = b.LoadAsset<GameObject>(M + "Torso/torso_pieces.fbx");
            Guts = b.LoadAsset<GameObject>(M + "Guts/guts_pieces.fbx");
            GutStrips = b.LoadAsset<GameObject>(M + "GutStrips/strips.fbx");   // 1.2.91.23
            HeadCore = b.LoadAsset<GameObject>(M + "Head/head_core.fbx");
            HeadField = b.LoadAsset<Texture3D>(M + "Head/head_field.asset");
            HeadMorph.SkullModel = b.LoadAsset<GameObject>(M + "Skull/skull.fbx"); HeadMorph.Wet = b.LoadAsset<Shader>("Assets/Gore/GoreSkinWet.shader");   // 1.2.49
            Plugin.Log.LogInfo($"[Gore] dynamic heads: skull {HeadMorph.SkullModel != null}, wet skin shader {(HeadMorph.Wet == null ? "NOT loaded" : HeadMorph.Wet.isSupported ? "loaded" : "not supported")}");
            headFit = HeadCore != null && HeadMap.Fit(HeadCore, out HeadToCore);
            Plugin.Log.LogInfo($"[Gore] solid head: model {HeadCore != null}, field {HeadField != null}, map {(headFit ? "fitted" : "NOT fitted")}");
            skullM = Mats(b, M + "Skull/skull", new Color(0.72f, 0.64f, 0.54f), 0.45f, 0f, 1f, 2f);
            brainM = Mats(b, M + "Brain/brain", new Color(0.62f, 0.36f, 0.34f), 0.75f, 0f, 1f, 3f);   // 0.8.7: redder, bloodier (was 0.7/0.55/0.55, 0.45)
            meatM = Mats(b, M + "Meat/meat", new Color(0.7f, 0.42f, 0.4f), 0.35f, 0f);
            boneM = Mats(b, M + "Bone/bone", new Color(0.72f, 0.66f, 0.58f), 0.45f, 0f);
            torsoM = Mats(b, M + "Torso/torso", new Color(0.72f, 0.64f, 0.55f), 0.55f, 0f);
            RibBlood();   // 1.0.24
            Plugin.RibBloodAmt.SettingChanged += (_, __) => RibBlood();
            Plugin.RibFilm.SettingChanged += (_, __) => RibBlood();   // 1.2.91.20
            gutsM = Mats(b, M + "Guts/guts", new Color(0.85f, 0.7f, 0.68f), 0.4f, 0f, 1f, 3f);
            if (GutStrips != null) { stripM = Mats(b, M + "GutStrips/strips", new Color(0.85f, 0.66f, 0.63f), 0.45f, 0f); stripM[0].SetFloat("_Rest", 1f); }
            OrganBlood();   // 1.2.91.47
            if (Plugin.OrganBloodAmt != null) Plugin.OrganBloodAmt.SettingChanged += (_, __) => OrganBlood();
            if (Plugin.OrganFilm != null) Plugin.OrganFilm.SettingChanged += (_, __) => OrganBlood();
            Plugin.Log.LogInfo($"[Gore] models: skull {Skull != null}, brain {Brain != null}, brain chunks {BrainPieces != null}, meat {Meat != null}, bone {BoneModel != null}, ribcage {Torso != null}, organs {Guts != null}");
        }

        // 1.2.49: one material of the inside of a dynamic head
        internal static Material HeadPart(string tex, Color tint, float blood, float part) => Mats(Atsuko.BloodFlow.Plugin.Bundle, "Assets/Gore/Models/" + tex, tint, blood, part)[0];

        static Material[] Mats(AssetBundle b, string tex, Color tint, float blood, params float[] parts)
        {
            var main = b.LoadAsset<Texture2D>(tex + "_basecolor.png");
            var nrm = b.LoadAsset<Texture2D>(tex + "_normal.png");
            var rough = b.LoadAsset<Texture2D>(tex + "_roughness.png");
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

        // 1.0.24 (user: the ribs look bone-white inside an opened body): ribs inside a body sit under muscle and lining, wet with blood.
        // "Ribcage bloodiness" 0..1: the blood coat (0.55 before -> up to 1 = nearly all of it) and the bone tinted toward bloody muscle
        static void RibBlood()
        {
            if (torsoM == null) return;
            float a = Mathf.Clamp01(Plugin.RibBloodAmt.Value);
            float film = Mathf.Clamp01(Plugin.RibFilm.Value);   // 1.2.91.20: see-through blood, and the bone under it keeps its colour
            var tint = Color.Lerp(new Color(0.72f, 0.64f, 0.55f), new Color(0.5f, 0.17f, 0.14f), a * 0.75f * (1f - 0.9f * film));
            foreach (var m in torsoM) { if (m == null) continue; m.SetFloat("_Blood", Mathf.Lerp(0.55f, 1.05f, a)); m.SetColor("_Tint", tint); m.SetFloat("_Film", film); }
        }

        // 1.2.91.47 (user: see the organs' colours better, like the ribs): the guts / lungs' blood coat (0.4 before = about 0.65 here)
        // and the same see-through film as the ribs; their own colour is kept
        static void OrganBlood()
        {
            float a = Plugin.OrganBloodAmt != null ? Mathf.Clamp01(Plugin.OrganBloodAmt.Value) : 0.65f;
            float film = Plugin.OrganFilm != null ? Mathf.Clamp01(Plugin.OrganFilm.Value) : 0f;
            foreach (var l in new[] { gutsM, stripM })
                if (l != null) foreach (var m in l) { if (m == null) continue; m.SetFloat("_Blood", Mathf.Lerp(0.1f, 0.65f, a)); m.SetFloat("_Film", film); }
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
                ShadowSwitch.Add(r);   // 1.2.91.42
            }
        }

        // 1.2.48: guts, meat and brain (not bone) wobble
        static bool Soft(Material m) => m != null && (Is(gutsM, m) || Is(meatM, m) || Is(brainM, m));
        static bool Is(Material[] l, Material m) { if (l != null) foreach (var x in l) if (x == m) return true; return false; }

        // a piece flies off: out of its parent, a box round its mesh, thrown with v (m/s) and a spin
        internal static void Throw(Transform piece, Vector3 v, float mass = 0.05f)
        {
            piece.SetParent(null, true);
            var g = piece.gameObject;
            foreach (var tr in g.GetComponentsInChildren<Renderer>(true)) ShadowSwitch.Add(tr);   // 1.2.91.42
            var mf = g.GetComponent<MeshFilter>();
            if (Plugin.SimpleGibs.Value)
            {   // 1.2.71: own light physics: no collider, no rigidbody, nothing to ignore
                var bb0 = mf != null && mf.sharedMesh != null ? mf.sharedMesh.bounds.size : Vector3.one * 0.03f;
                float sc = g.transform.lossyScale.x, size0 = bb0.magnitude * sc;
                if (size0 < 0.08f) foreach (var rr in g.GetComponentsInChildren<Renderer>()) rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                var sg = g.AddComponent<SimpleGib>();
                sg.V = v; sg.W = UnityEngine.Random.insideUnitSphere * 18f;
                sg.R = Mathf.Clamp(Mathf.Min(bb0.x, Mathf.Min(bb0.y, bb0.z)) * sc * 0.5f, 0.004f, 0.06f);
                sg.Size = Mathf.Clamp(size0 * 0.6f, 0.01f, 0.08f);
                var mr0 = g.GetComponent<MeshRenderer>();
                if (mr0 != null && Soft(mr0.sharedMaterial)) { sg.Soft = mr0; sg.Span = size0; Wobble.Piece(mr0, v, size0); }
                Keep(g);
                return;
            }
            var box = g.AddComponent<BoxCollider>();
            if (mf != null && mf.sharedMesh != null) { var bb = mf.sharedMesh.bounds; box.center = bb.center; box.size = Vector3.Max(bb.size, Vector3.one * 0.01f); }
            LimbBody.IgnorePlayers(box, 60f);   // 1.0.3: gibs never hit a player either
            var rb = g.AddComponent<Rigidbody>();
            GamePhysics.Add(rb);   // 1.3.0.9
            rb.mass = mass; rb.drag = 0.05f; rb.angularDrag = 0.3f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            // 1.0.57 (user: performance much worse with 1.0.56's many more pieces): speculative CCD (much cheaper than ContinuousDynamic),
            // small pieces cast no shadow, and a piece that has come to rest loses its physics (GibSettle)
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.sleepThreshold = 0.05f;
            rb.velocity = v;
            rb.angularVelocity = UnityEngine.Random.insideUnitSphere * 18f;
            float size = box.size.magnitude * g.transform.lossyScale.x;
            if (size < 0.08f) foreach (var rr in g.GetComponentsInChildren<Renderer>()) rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var gb = g.AddComponent<GibBlood>();
            gb.Size = Mathf.Clamp(size * 0.6f, 0.01f, 0.08f);
            // 1.2.48: soft pieces wobble as they fly off and when they land
            var mr = g.GetComponent<MeshRenderer>();
            if (mr != null && Soft(mr.sharedMaterial)) { gb.Soft = mr; gb.Span = size; Wobble.Piece(mr, v, size); }
            g.AddComponent<GibSettle>();
            Keep(g);
        }

        // a new gib from a model (a random child for the brain chunks and the gut pieces), at p, scaled, then thrown.
        // 1.0.51 (user: small stutters on explosions): spawns are queued and made a few per frame (Pump), and only the one child that
        // is used is copied (it copied the WHOLE model, every piece, then threw all but one away: 30-60 times per blast).
        struct Pending { public Kind K; public Vector3 P, V; public float S; }
        static readonly Queue<Pending> pending = new Queue<Pending>();
        static readonly System.Diagnostics.Stopwatch pumpWatch = new System.Diagnostics.Stopwatch();
        // 1.0.57: any gib work (head explode chunks, skull / brain model bursts) queued for Pump, made a few per frame
        static readonly Queue<System.Action> jobs = new Queue<System.Action>();
        internal static void Later(System.Action a) { if (jobs.Count < 200) jobs.Enqueue(a); }

        internal static void Spawn(Kind k, Vector3 p, Vector3 v, float scale)
        {
            if (pending.Count > 400) return;
            pending.Enqueue(new Pending { K = k, P = p, V = v, S = scale });
        }

        // a few each frame: at least 3, then until about 1.5 ms is used
        internal static void Pump()
        {
            if (pending.Count == 0 && jobs.Count == 0) return;
            pumpWatch.Restart();
            int made = 0;
            while (jobs.Count > 0 && (made < 2 || pumpWatch.Elapsed.TotalMilliseconds < 1.5))
            {
                var j = jobs.Dequeue(); made++;
                try { j(); } catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] gib job: " + e.Message); }
            }
            while (pending.Count > 0 && (made < 3 || pumpWatch.Elapsed.TotalMilliseconds < 1.5))
            {
                var q = pending.Dequeue(); made++;
                try { SpawnNow(q.K, q.P, q.V, q.S); } catch (System.Exception e) { Plugin.Log.LogWarning("[Gore] gib: " + e.Message); }
            }
        }

        static void SpawnNow(Kind k, Vector3 p, Vector3 v, float scale)
        {
            GameObject src = k == Kind.Meat ? Meat : k == Kind.Bone ? BoneModel : k == Kind.Guts ? Guts : k == Kind.Torso ? Torso : BrainPieces;
            if (src == null) return;
            GameObject one = src;
            if ((k == Kind.Brain || k == Kind.Guts || k == Kind.Torso) && src.transform.childCount > 0)   // 1.0.18: Torso = a rib piece
                one = src.transform.GetChild(UnityEngine.Random.Range(0, src.transform.childCount)).gameObject;
            else if (src.GetComponent<MeshFilter>() == null && src.transform.childCount > 0)
                one = src.transform.GetChild(0).gameObject;   // the model's mesh sits on a child: throw that one
            var g = UnityEngine.Object.Instantiate(one);
            if (!g.activeSelf) g.SetActive(true);
            Transform piece = g.transform;
            Paint(piece.gameObject, k);
            piece.position = p; piece.rotation = UnityEngine.Random.rotation;
            piece.localScale = Vector3.one * scale;
            Throw(piece, v, k == Kind.Bone ? 0.15f : 0.06f);
        }

        // 1.0.57: for the [Perf] line: pieces kept, how many still have physics, how many are waiting to be made
        internal static string Stats()
        {
            int live = 0, phys = 0;
            foreach (var g in thrown) { if (g == null) continue; live++; if (g.GetComponent<Rigidbody>() != null || g.GetComponent<SimpleGib>() != null) phys++; }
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

    // on a thrown gib: a wet mark where it lands (and the first few bounces), a smear while it slides; wet for a few seconds only
    internal sealed class GibBlood : MonoBehaviour
    {
        public float Size = 0.03f, Span; public Renderer Soft; float nextWobble;   // 1.2.48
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

    // 1.2.71 (user: gore pieces pushed players, and hitched when many came at once): a piece's own light physics. Gravity and a little
    // drag, one ray a frame along its way against the world (and dead bodies after a moment), bounce / slide / rest, a wet mark on the
    // first hard landings and smears while it slides. No collider: it never touches a living player. At rest on a body it rides along.
    internal sealed class SimpleGib : MonoBehaviour
    {
        internal static bool Alive(EFT.Player pl) { try { return pl.HealthController != null && pl.HealthController.IsAlive; } catch { return false; } }
        public Vector3 V, W; public float R = 0.01f, Size = 0.03f, Span; public Renderer Soft;
        static int bodyMask = -1;
        float born, slow, nextWobble, nextSmear; int marks; Vector3 lastP; bool sliding;
        void Awake() { born = Time.time; }
        void Update()
        {
            float now = Time.time, dt = Mathf.Min(Time.deltaTime, 0.05f); if (dt <= 0f) return;
            if (now - born > 15f) { Destroy(gameObject); return; }   // never came to rest (fell out of the map)
            int mask = Atsuko.BloodFlow.Spray.WorldMask; if (mask == 0) mask = Physics.DefaultRaycastLayers;
            if (bodyMask < 0) { int l = LayerMask.NameToLayer("Deadbody"); bodyMask = l >= 0 ? 1 << l : 0; }
            if (now - born > 0.3f) mask |= bodyMask;   // not the body it just came out of
            V += Physics.gravity * dt; V *= 1f - 0.05f * dt;
            var p = transform.position; var step = V * dt; float len = step.magnitude;
            if (len > 1e-6f && Physics.Raycast(p, step / len, out var h, len + R, mask, QueryTriggerInteraction.Ignore))
            {
                var n = h.normal; float vn = Vector3.Dot(V, n); var vt = V - n * vn; float hit = -vn;
                transform.position = h.point + n * R;
                if (hit > 0.7f)
                {
                    if (Soft != null && now >= nextWobble) { nextWobble = now + 0.25f; Wobble.Piece(Soft, V, Span); }
                    if (marks < 4 && now - born < 8f) { Blood.GibHit(h.point, n, V, Size * (marks == 0 ? 1f : 0.7f)); marks++; }
                }
                if (sliding && now >= nextSmear && now - born < 8f && (h.point - lastP).sqrMagnitude > 0.03f * 0.03f)
                {
                    if ((h.point - lastP).sqrMagnitude < 0.4f * 0.4f) Blood.Smear(lastP, h.point, n, Size * 0.45f);
                    nextSmear = now + 0.12f;
                }
                if (!sliding || (h.point - lastP).sqrMagnitude > 0.03f * 0.03f) lastP = h.point;
                sliding = n.y > 0.5f;
                V = vt * (n.y > 0.5f ? 0.55f : 0.8f) - n * vn * 0.25f;   // bounce a little, rub along it
                W *= 0.6f;
                if (n.y > 0.5f && V.sqrMagnitude < 0.35f * 0.35f) slow += dt * 4f;
                if (n.y > 0.5f && (V.sqrMagnitude < 0.12f * 0.12f || slow > 1f))
                {   // at rest: on a body it moves with it; then a plain mesh
                    // 1.2.88 (user: a torn-off boot stuck in front of the face): never onto a living player (you): it would ride on your head
                    var onP = h.collider.GetComponentInParent<EFT.Player>();
                    if (onP != null && Alive(onP)) { Destroy(gameObject); return; }
                    if (((1 << h.collider.gameObject.layer) & bodyMask) != 0 || onP != null) transform.SetParent(h.collider.transform, true);
                    PieceMerge.Add(gameObject);   // 1.2.91.45: lying still, merged with others near it
                    Destroy(this); return;
                }
            }
            else { transform.position = p + step; sliding = false; }
            float wl = W.magnitude; if (wl > 0.01f) transform.rotation = Quaternion.AngleAxis(wl * dt * Mathf.Rad2Deg, W / wl) * transform.rotation;
        }
    }

    // 1.0.57: a thrown piece that has come to rest (asleep or nearly still for a while, or after 15 s at most) loses its rigidbody and
    // collider: it stays where it lies as a plain mesh, no physics or collision callbacks any more
    internal sealed class GibSettle : MonoBehaviour
    {
        static int bodyMask = -1;
        // what lies under the piece: the world (true), a body part (true, the piece is parented to it so it moves with the body), or nothing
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
                    if (h.collider.GetComponent<GibSettle>() == null && onP != null && !SimpleGib.Alive(onP)) onBody = h.collider.transform;   // 1.2.88: not a living player
                    continue;
                }
                return true;   // the world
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
            // 1.2.59 (user: head chunks frozen in the air for the other players): a piece can come to rest on a synced body, whose parts are
            // moved by hand (kinematic) on the machines that follow it; moving them does not wake what lies on them, so the piece stayed
            // asleep in the air after the body moved on, then lost its physics here. It now only settles with ground under it; otherwise it
            // is woken to fall, and one still floating after 15 s is removed.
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
                PieceMerge.Add(gameObject);   // 1.2.91.45
                Destroy(this);
            }
        }
    }
}
