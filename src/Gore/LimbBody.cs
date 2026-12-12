using UnityEngine;

namespace Atsuko.Gore
{
    // 1.0.2: a cut-off limb as a real physics piece: a capsule along the limb, a rigidbody thrown with the cut's velocity and spin, its
    // collisions with its own body (and ragdoll) ignored (in 0.9.0 a box round the limb snagged on them and hung in the air). It leaves
    // wet marks where it lands (GibBlood), can be pushed by blasts (Ragdolls), and is frozen where it lies after "Cut limbs keep physics".
    internal sealed class LimbBody : MonoBehaviour
    {
        internal static readonly System.Collections.Generic.List<LimbBody> All = new System.Collections.Generic.List<LimbBody>();
        Rigidbody rb; Collider col;
        float born, stillSince = -1f;

        internal static void Make(GameObject piece, EFT.Player p, Bounds localBounds, Vector3 localAlong, float rad, Vector3 vel, Vector3 spinDeg)
        {
            var cap = piece.AddComponent<CapsuleCollider>();
            // 1.0.43 (user: cut limbs could never be shot; log: 64 cuts, 0 "cut limb shot"): bullets only test the game's hit layers
            // (Water, Terrain, HighPolyCollider, TransparentCollider, Deadbody, HitCollider); the piece was on Default. Deadbody is the
            // ragdolls' own layer (lies on the floor like a body, bullets hit it)
            int dl = LayerMask.NameToLayer("Deadbody");
            if (dl >= 0) piece.layer = dl;
            Vector3 a = localAlong.normalized;
            int dirIdx = Mathf.Abs(a.x) > Mathf.Abs(a.y) ? (Mathf.Abs(a.x) > Mathf.Abs(a.z) ? 0 : 2) : (Mathf.Abs(a.y) > Mathf.Abs(a.z) ? 1 : 2);
            cap.direction = dirIdx;
            cap.center = localBounds.center;
            float r = Mathf.Clamp(rad * 0.85f, 0.02f, 0.1f);
            cap.radius = r;
            cap.height = Mathf.Max(localBounds.size[dirIdx], r * 2.2f);
            // never against its own body or ragdoll, nor against any living player (1.0.3, user: never collide with the player)
            if (p != null) foreach (var c in p.GetComponentsInChildren<Collider>(true)) if (c != null) Physics.IgnoreCollision(cap, c, true);
            IgnorePlayers(cap);
            var rb = piece.AddComponent<Rigidbody>();
            float len = cap.height;
            rb.mass = Mathf.Clamp(3.14f * r * r * len * 1050f, 0.8f, 12f);
            rb.drag = 0.05f; rb.angularDrag = 0.6f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            rb.velocity = vel;
            rb.angularVelocity = spinDeg * Mathf.Deg2Rad;
            var gb = piece.AddComponent<GibBlood>();
            gb.Size = Mathf.Clamp(r * 1.6f, 0.03f, 0.12f);
            var lb = piece.AddComponent<LimbBody>();
            lb.rb = rb; lb.col = cap; lb.born = Time.time;
            All.Add(lb);
        }

        // every living player's colliders (the character controller the body walks with, hit boxes, VR hands): a piece never pushes,
        // blocks or trips anyone; players who appear later are caught by Update
        // 1.0.79 (perf): each gib / limb fetched every collider of every living player (allocations + ~1000 ignore calls per piece,
        // 15-40 pieces per head explode / blast). Now the players' colliders are kept for 1 s, and players farther than 60 m from the
        // piece are skipped for gibs (a gib cannot reach them while it has physics; newcomers are caught by TickPlayers for limbs).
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

        // within > 0 (gibs only: their collider goes when they settle, 15 s at most): players farther than that are skipped. Limbs keep
        // their collider when frozen, so they ignore every player as before.
        internal static void IgnorePlayers(Collider mine, float within = 0f)
        {
            var gw = Comfort.Common.Singleton<EFT.GameWorld>.Instance;
            if (gw == null || mine == null) return;
            if (Time.time - plCacheAt > 1f || !ReferenceEquals(gw, plWorld)) FillCache(gw);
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

        // 1.0.58 (perf, grew all raid): each cut limb used to fetch every collider of every living player and ignore each pair again every
        // 2-6 s (thousands of IgnoreCollision calls + garbage with many limbs). Now: a new limb ignores the players there are (Make), and
        // a player who appears later is ignored by every limb once; the local player is looked at again every 10 s (VR hands, a new gun)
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
            if (!ReferenceEquals(gw, lastWorld)) { lastWorld = gw; knownPlayers.Clear(); mainCols = -1; }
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
        // 1.0.33 (user: cut limbs could not be shot after a while): a frozen piece keeps its collider (players never touch it anyway:
        // IgnorePlayers) and wakes when shot or caught in a blast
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
            if (rb.isKinematic) return;
            if (rb.velocity.sqrMagnitude < 0.01f && rb.angularVelocity.sqrMagnitude < 0.05f) { if (stillSince < 0f) stillSince = now; }
            else stillSince = -1f;
            bool old = now - born > Plugin.LimbKeep.Value;
            if (old && (stillSince >= 0f && now - stillSince > 3f || now - born > Plugin.LimbKeep.Value + 20f) || transform.position.y < -1000f)
            {
                rb.isKinematic = true;   // 1.0.33: the collider stays (it can still be shot); players never touch it (IgnorePlayers)
                stillSince = -1f;
            }
        }

        void OnDestroy() { All.Remove(this); }
    }
}
