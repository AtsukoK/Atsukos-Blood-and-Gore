using UnityEngine;

namespace Atsuko.Gore
{
    internal sealed class LimbBody : MonoBehaviour
    {
        public LimbBody(System.IntPtr p) : base(p) { }
        internal static readonly System.Collections.Generic.List<LimbBody> All = new System.Collections.Generic.List<LimbBody>();
        Rigidbody rb; Collider col;
        float born, stillSince = -1f;
        Vector3 startPos; int checks; int frees;
        Vector3 watchPos; float sameSince = -1f; bool ownFall;
        internal static int OwnFalls; static int ownLogs;
        internal static int Unstuck;

        internal static void Make(GameObject piece, EFT.Player p, Bounds localBounds, Vector3 localAlong, float rad, Vector3 vel, Vector3 spinDeg)
        {
            var cap = piece.AddComponent<CapsuleCollider>();
            int dl = LayerMask.NameToLayer("Deadbody");
            if (dl >= 0) piece.layer = dl;
            Vector3 a = localAlong.normalized;
            int dirIdx = Mathf.Abs(a.x) > Mathf.Abs(a.y) ? (Mathf.Abs(a.x) > Mathf.Abs(a.z) ? 0 : 2) : (Mathf.Abs(a.y) > Mathf.Abs(a.z) ? 1 : 2);
            cap.direction = dirIdx;
            cap.center = localBounds.center;
            float r = Mathf.Clamp(rad * 0.85f, 0.02f, 0.1f);
            cap.radius = r;
            cap.height = Mathf.Max(localBounds.size[dirIdx], r * 2.2f);
            if (p != null) foreach (var c in p.GetComponentsInChildren<Collider>(true)) if (c != null) Physics.IgnoreCollision(cap, c, true);
            IgnorePlayers(cap);
            var rb = piece.AddComponent<Rigidbody>();
            float len = cap.height;
            rb.mass = Mathf.Clamp(3.14f * r * r * len * 1050f, 0.8f, 12f);
            rb.drag = 0.05f; rb.angularDrag = 0.6f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rb.velocity = vel;
            rb.angularVelocity = spinDeg * Mathf.Deg2Rad;
            GamePhysics.Add(rb);
            var gb = piece.AddComponent<GibBlood>();
            gb.Size = Mathf.Clamp(r * 1.6f, 0.03f, 0.12f);
            var lb = piece.AddComponent<LimbBody>();
            lb.rb = rb; lb.col = cap; lb.born = Time.time; lb.startPos = Fast.TPoint(piece.transform, cap.center);
            All.Add(lb);
        }

        sealed class PlCols { public Transform T; public Collider[] C; }
        static readonly System.Collections.Generic.List<PlCols> plCache = new System.Collections.Generic.List<PlCols>();
        static float plCacheAt = -99f; static object plWorld;
        static void FillCache(EFT.GameWorld gw)
        {
            plCache.Clear();
            plCacheAt = Time.time; plWorld = gw;
            var list = gw.AllAlivePlayersList;
            if (list != null) foreach (var pl in list) Add(pl);
            if (gw.MainPlayer != null && (list == null || !list.Contains(gw.MainPlayer))) Add(gw.MainPlayer);
        }
        static void Add(EFT.Player pl)
        {
            if (pl == null) return;
            var cols = new System.Collections.Generic.List<Collider>(pl.GetComponentsInChildren<Collider>(true));
            try { var cc = pl.CharacterController; if (cc != null && cc.GetCollider() is Collider ccc) cols.Add(ccc); } catch { }
            plCache.Add(new PlCols { T = ((Component)pl).transform, C = cols.ToArray() });
        }

        internal static void IgnorePlayers(Collider mine, float within = 0f)
        {
            var gw = Comfort.Common.Singleton<EFT.GameWorld>.Instance;
            if (gw == null || mine == null) return;
            if (Time.time - plCacheAt > 1f || !Spt5.Same(gw, plWorld)) FillCache(gw);
            Vector3 at = mine.transform.position;
            foreach (var pc in plCache)
            {
                if (pc.T == null || (within > 0f && (pc.T.position - at).sqrMagnitude > within * within)) continue;
                foreach (var c in pc.C) if (c != null) Physics.IgnoreCollision(mine, c, true);
            }
        }

        static void IgnoreOne(Collider mine, EFT.Player pl)
        {
            if (pl == null) return;
            foreach (var c in pl.GetComponentsInChildren<Collider>(true)) if (c != null) Physics.IgnoreCollision(mine, c, true);
            var cc = pl.CharacterController;
            if (cc != null && cc.GetCollider() is Collider ccc) Physics.IgnoreCollision(mine, ccc, true);
        }

        static readonly System.Collections.Generic.HashSet<int> knownPlayers = new System.Collections.Generic.HashSet<int>();
        static object lastWorld; static float nextScan, nextMain; static int mainCols = -1;
        internal static void TickPlayers()
        {
            if (All.Count == 0) return;
            float now = Time.time;
            if (now < nextScan) return;
            nextScan = now + 2f;
            var gw = Comfort.Common.Singleton<EFT.GameWorld>.Instance;
            if (gw == null) return;
            if (!Spt5.Same(gw, lastWorld)) { lastWorld = gw; knownPlayers.Clear(); mainCols = -1; }
            var list = gw.AllAlivePlayersList;
            if (list != null) foreach (var pl in list) if (pl != null && !pl.IsYourPlayer && knownPlayers.Add(pl.GetInstanceID())) ToAll(pl, null);
            var mp = gw.MainPlayer;
            if (mp != null && now >= nextMain)
            {
                nextMain = now + 10f;
                var cols = mp.GetComponentsInChildren<Collider>(true);
                if (cols.Length != mainCols) { mainCols = cols.Length; ToAll(mp, cols); }
            }
        }
        static void ToAll(EFT.Player pl, Collider[] cols)
        {
            if (cols == null) cols = pl.GetComponentsInChildren<Collider>(true);
            Collider ccc = null; try { var cc = pl.CharacterController; if (cc != null) ccc = cc.GetCollider(); } catch { }
            foreach (var lb in All)
            {
                if (lb == null || lb.col == null) continue;
                foreach (var c in cols) if (c != null) Physics.IgnoreCollision(lb.col, c, true);
                if (ccc != null) Physics.IgnoreCollision(lb.col, ccc, true);
            }
        }

        internal Rigidbody Body => rb != null && !rb.isKinematic ? rb : null;
        internal Rigidbody Rb => rb;
        internal bool Frozen => rb != null && rb.isKinematic;
        internal void Wake()
        {
            if (rb == null) return;
            if (rb.isKinematic) { rb.isKinematic = false; Woken++; }
            Poke();
        }
        internal static int Woken, ShotPieces;
        internal void Poke() { born = Mathf.Max(born, Time.time - Plugin.LimbKeep.Value + 3f); stillSince = -1f; }

        void Update()
        {
            if (rb == null) return;
            float now = Time.time;
            if (!ownFall && now - born < 2.5f) Watch(now);
            if (rb == null) return;
            if (checks < 3 && now - born > 0.5f + checks * 0.6f) { checks++; try { StuckCheck(); } catch (System.Exception e) { if (frees == 0) Plugin.Detail("[Gore] cut limb stuck check: " + e.Message); } }
            if (rb.isKinematic) return;
            if (rb.velocity.sqrMagnitude < 0.01f && rb.angularVelocity.sqrMagnitude < 0.05f) { if (stillSince < 0f) stillSince = now; }
            else stillSince = -1f;
            bool old = now - born > Plugin.LimbKeep.Value;
            if (old && (stillSince >= 0f && now - stillSince > 3f || now - born > Plugin.LimbKeep.Value + 20f) || Fall.Lost(transform.position.y))
            {
                rb.isKinematic = true;
                stillSince = -1f;
            }
        }

        void Watch(float now)
        {
            Vector3 pos = transform.position;
            bool kin = rb.isKinematic;
            float sp = kin ? 0f : rb.velocity.magnitude;
            if (Time.deltaTime <= 0f) return;
            bool same = (pos - watchPos).sqrMagnitude < 1e-8f;
            watchPos = pos;
            if (kin || (same && sp > 0.05f)) { if (sameSince < 0f) sameSince = now; }
            else { sameSince = -1f; return; }
            if (now - sameSince < 0.2f) return;
            ownFall = true; OwnFalls++;
            var cc = col.As<CapsuleCollider>();
            var f = gameObject.AddComponent<Fall>();
            f.Middle = cc != null ? cc.center : Vector3.zero;
            f.Along = cc == null ? Vector3.up : cc.direction == 0 ? Vector3.right : cc.direction == 1 ? Vector3.up : Vector3.forward;
            f.Rest = cc != null ? cc.radius * 0.9f : 0.04f;
            Vector3 v = kin ? Vector3.zero : rb.velocity, w = kin ? Vector3.zero : rb.angularVelocity * Mathf.Rad2Deg;
            if (w.sqrMagnitude < 1f) w = Random.onUnitSphere * Random.Range(90f, 200f);
            f.Velocity = v; f.Spin = w;
            if (ownLogs++ < 12)
            {
                string sim = "?";
                try { sim = $"game physics on {PhysicsExtensions.Simulation.UpdateEnabled}, mode {Physics.simulationMode}, known bodies {PhysicsExtensions.UpdateController._rigidbodies.Count}, ours {GamePhysics.Held}"; } catch { }
                Plugin.Detail($"[Gore] cut limb {name}: not moved by the game's physics ({(kin ? "kinematic" : $"speed {sp:0.0} m/s but still")}), falls on its own; {sim}");
            }
            var gp = GetComponent<GamePhysics>(); if (gp != null) Destroy(gp);
            Destroy(rb); rb = null;
        }

        static readonly Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Collider> near = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Collider>(24);
        static int stuckLogs;
        void StuckCheck()
        {
            if (col == null || rb == null) return;
            Vector3 mid = Fast.TPoint(transform, col.Cast<CapsuleCollider>().center);
            float moved = (mid - startPos).magnitude;
            startPos = mid;
            if (!rb.isKinematic && (moved > 0.06f || rb.velocity.sqrMagnitude > 0.04f)) return;
            float r = col.Cast<CapsuleCollider>().radius, h = col.Cast<CapsuleCollider>().height;
            int world = LayerMask.GetMask("Terrain", "HighPolyCollider", "LowPolyCollider", "Default");
            var cc = col.Cast<CapsuleCollider>();
            Vector3 along = Fast.TDir(transform, cc.direction == 0 ? Vector3.right : cc.direction == 1 ? Vector3.up : Vector3.forward).normalized;
            bool upright = Mathf.Abs(Vector3.Dot(along, Vector3.up)) > 0.8f && h > 0.25f;
            if (Physics.Raycast(mid, Vector3.down, out var hit, h * 0.5f + r + 0.08f, world, QueryTriggerInteraction.Ignore) && hit.collider != col
                && hit.collider.GetComponentInParent<EFT.Player>() == null && hit.collider.GetComponentInParent<LimbBody>() == null)
            {
                if (!upright) return;
                rb.isKinematic = false; rb.WakeUp();
                Vector3 side = Vector3.Cross(Vector3.up, Random.onUnitSphere); if (side.sqrMagnitude < 1e-4f) side = Vector3.right;
                rb.AddTorque(side.normalized * 6f, ForceMode.VelocityChange);
                rb.AddForceAtPosition(Vector3.ProjectOnPlane(Random.onUnitSphere, Vector3.up).normalized * 1.2f, mid + Vector3.up * h * 0.4f, ForceMode.VelocityChange);
                frees++; Unstuck++;
                if (stuckLogs++ < 20) Plugin.Detail($"[Gore] cut limb {name} stood upright {Time.time - born:0.0} s after the cut: tipped over");
                return;
            }
            int n = Physics.OverlapSphereNonAlloc(mid, h * 0.5f + r + 0.05f, near, ~0, QueryTriggerInteraction.Ignore);
            var held = new System.Collections.Generic.List<string>();
            for (int i = 0; i < n; i++)
            {
                var c = near[i];
                if (c == null || c == col || c.isTrigger) continue;
                bool body = c.GetComponentInParent<EFT.Player>() != null || c.GetComponentInParent<EFT.Interactive.Corpse>() != null
                    || c.GetComponentInParent<LimbBody>() != null || c.attachedRigidbody != null;
                if (!body) continue;
                Physics.IgnoreCollision(col, c, true);
                if (held.Count < 6) held.Add(c.name);
            }
            bool wasKin = rb.isKinematic;
            rb.isKinematic = false;
            rb.WakeUp();
            rb.AddForce(Vector3.down * 1.5f + Random.insideUnitSphere * 0.6f, ForceMode.VelocityChange);
            rb.AddTorque(Random.onUnitSphere * 3f, ForceMode.VelocityChange);
            frees++; Unstuck++;
            if (stuckLogs++ < 20) Plugin.Detail($"[Gore] cut limb {name} stuck {Time.time - born:0.0} s after the cut (moved {moved * 100f:0} cm, kinematic {wasKin}, no floor under it): let go of [{string.Join(", ", held)}], thrown again");
        }

        void OnDestroy() { All.Remove(this); }
    }
}
