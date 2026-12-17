using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using EFT.CameraControl;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // 1.2.5 flight path editor. Each kind of spray (Spray.NewBurst source: exit spray, exit burst, ...) can get your own launch paths:
    // a direction (turn / up, measured from the shot: 0/0 = straight on with the round, level), a speed, a cone (how far drops scatter
    // round the line), a speed spread and a share (how often this path is picked). Spray.Fly sends every drop of that kind along one of
    // them, so it works for every hit from any side, in raids too. "How many" (x0 .. x4) and "Mix" (0 = the built-in flight, 1 = only
    // yours) per kind. Stored in one setting (it saves with the profiles); nothing changes until a path is drawn.
    // Drawing (in the test range, F6): aim where the drops should land; the launch from the last hit on the dummy is worked out
    // (ballistic arc at the speed set with the wheel); click adds it.
    internal static class FlightPaths
    {
        internal sealed class FPath { public float Yaw, Pitch, Speed = 4f, Cone = 12f, Var = 0.25f, Share = 1f; }
        internal sealed class FSet { public string Src; public bool On = true; public float Count = 1f, Mix = 1f; public List<FPath> Paths = new List<FPath>(); }

        internal static readonly string[] Kinds = { "Exit spray", "Exit burst", "Entry squirt", "Under the hit", "All-round drops", "Open area plume", "Head blowout", "Gibs" };
        static readonly Dictionary<string, FSet> sets = new Dictionary<string, FSet>();
        static string loadedFrom;
        static int active;
        internal static int Active { get { Sync(); return active; } }   // kinds with paths in use (read from the setting when it changes)

        // ---------------- stored ----------------
        static void Sync()
        {
            string v = Plugin.FlightPathsCfg != null ? Plugin.FlightPathsCfg.Value ?? "" : "";
            if (v == loadedFrom) return;
            loadedFrom = v; sets.Clear();
            try
            {
                foreach (var part in v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    int eq = part.IndexOf('=');
                    var head = (eq < 0 ? part : part.Substring(0, eq)).Split('#');
                    var s = new FSet { Src = head[0] };
                    if (head.Length > 1) s.On = head[1] == "1";
                    if (head.Length > 2) s.Count = F(head[2], 1f);
                    if (head.Length > 3) s.Mix = F(head[3], 1f);
                    if (eq >= 0)
                        foreach (var ps in part.Substring(eq + 1).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            var n = ps.Split(',');
                            if (n.Length < 6) continue;
                            s.Paths.Add(new FPath { Yaw = F(n[0], 0f), Pitch = F(n[1], 0f), Speed = F(n[2], 4f), Cone = F(n[3], 12f), Var = F(n[4], 0.25f), Share = F(n[5], 1f) });
                        }
                    sets[s.Src] = s;
                }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] flight paths could not be read: " + e.Message); }
            active = sets.Values.Count(s => s.On && s.Paths.Count > 0);
        }
        static float F(string s, float d) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : d;
        static string S(float f) => f.ToString("0.###", CultureInfo.InvariantCulture);

        internal static string Serialize()
        {
            var parts = new List<string>();
            foreach (var s in sets.Values)
            {
                if (s.Paths.Count == 0 && s.Count == 1f && s.Mix == 1f) continue;
                parts.Add($"{s.Src}#{(s.On ? 1 : 0)}#{S(s.Count)}#{S(s.Mix)}=" + string.Join(";", s.Paths.Select(p => $"{S(p.Yaw)},{S(p.Pitch)},{S(p.Speed)},{S(p.Cone)},{S(p.Var)},{S(p.Share)}")));
            }
            return string.Join("|", parts);
        }

        // the edited state into the setting (the caller passes it through the designer's undo)
        internal static string Changed()
        {
            string v = Serialize();
            loadedFrom = v;
            active = sets.Values.Count(s => s.On && s.Paths.Count > 0);
            return v;
        }

        internal static FSet Get(string src)
        {
            Sync();
            if (!sets.TryGetValue(src, out var s)) sets[src] = s = new FSet { Src = src };
            return s;
        }

        // for Spray.Fly: the set in use for this kind, or null (built-in flight)
        internal static FSet For(string src)
        {
            Sync();
            if (active == 0 || src == null) return null;
            return sets.TryGetValue(src, out var s) && s.On && s.Paths.Count > 0 ? s : null;
        }

        // ---------------- a launch ----------------
        internal static Vector3 Dir(float yaw, float pitch, Vector3 fwd)
        {
            fwd.y = 0f; if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; fwd.Normalize();
            return Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(-pitch, yaw, 0f) * Vector3.forward;
        }

        internal static Vector3 Launch(FSet s, Vector3 fwd) => Launch(Pick(s), fwd);

        internal static Vector3 Launch(FPath p, Vector3 fwd)
        {
            Vector3 d = Dir(p.Yaw, p.Pitch, fwd);
            if (p.Cone > 0.01f)
            {
                Vector3 perp = Vector3.Cross(d, Mathf.Abs(d.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
                d = Quaternion.AngleAxis(UnityEngine.Random.Range(0f, 360f), d) * (Quaternion.AngleAxis(Mathf.Sqrt(UnityEngine.Random.value) * p.Cone, perp) * d);
            }
            float sp = p.Speed * (1f + UnityEngine.Random.Range(-p.Var, p.Var));
            return d * Mathf.Max(0.1f, sp);
        }

        static FPath Pick(FSet s)
        {
            float sum = 0f; foreach (var p in s.Paths) sum += Mathf.Max(0f, p.Share);
            if (sum <= 0f) return s.Paths[0];
            float r = UnityEngine.Random.value * sum;
            foreach (var p in s.Paths) { r -= Mathf.Max(0f, p.Share); if (r <= 0f) return p; }
            return s.Paths[s.Paths.Count - 1];
        }

        // ---------------- randomizer / variation presets ----------------
        internal static readonly string[] Presets = { "Tight jet", "Natural", "Wide fan", "Mist" };
        internal static void ApplyPreset(FSet s, string name)
        {
            float cone = 12f, v = 0.25f;
            switch (name)
            {
                case "Tight jet": cone = 4f; v = 0.1f; break;
                case "Natural": cone = 14f; v = 0.3f; break;
                case "Wide fan": cone = 35f; v = 0.4f; break;
                case "Mist": cone = 60f; v = 0.6f; break;
            }
            foreach (var p in s.Paths) { p.Cone = cone; p.Var = v; }
        }

        // every path nudged a random bit (a new variation each press)
        internal static void Shake(FSet s, float amount)
        {
            foreach (var p in s.Paths)
            {
                p.Yaw = Mathf.Clamp(p.Yaw + UnityEngine.Random.Range(-15f, 15f) * amount, -180f, 180f);
                p.Pitch = Mathf.Clamp(p.Pitch + UnityEngine.Random.Range(-10f, 10f) * amount, -89f, 89f);
                p.Speed = Mathf.Clamp(p.Speed * (1f + UnityEngine.Random.Range(-0.25f, 0.25f) * amount), 0.3f, 30f);
            }
        }

        // a few more paths scattered round the ones there (a fuller spray from a single drawn line)
        internal static void Spread(FSet s, int n)
        {
            if (s.Paths.Count == 0) return;
            var src = s.Paths.ToList();
            for (int i = 0; i < n; i++)
            {
                var b = src[UnityEngine.Random.Range(0, src.Count)];
                s.Paths.Add(new FPath { Yaw = Mathf.Clamp(b.Yaw + UnityEngine.Random.Range(-25f, 25f), -180f, 180f), Pitch = Mathf.Clamp(b.Pitch + UnityEngine.Random.Range(-15f, 15f), -89f, 89f),
                    Speed = b.Speed * UnityEngine.Random.Range(0.7f, 1.2f), Cone = b.Cone, Var = b.Var, Share = b.Share * 0.6f });
            }
        }

        // ---------------- drawing in the room ----------------
        internal static bool Drawing;
        internal static int KindIx;
        internal static string Kind => Kinds[Mathf.Clamp(KindIx, 0, Kinds.Length - 1)];
        internal static float BrushSpeed = 4f, BrushCone = 12f, BrushVar = 0.25f;
        internal static bool ShowPreview;            // the designer's paths page is open
        static Vector3 aimLaunch; static bool aimOk; static string aimNote = "";

        // where drawn paths start: the last hit in the room, else the lines dummy's chest
        internal static Vector3 Origin => Spray.LastRoomHit != Vector3.zero && TestRoom.In(Spray.LastRoomHit) ? Spray.LastRoomHit
            : TestRoom.StandOf(Dummy.Count > 1 ? 1 : 0) + new Vector3(0f, 1.3f, 0f);
        // and what "straight on" is: the last shot in the room, else the designer's test shot
        internal static Vector3 Forward
        {
            get
            {
                if (Spray.LastRoomDir != Vector3.zero) return Spray.LastRoomDir;
                if (TestRoom.HasShot) return TestRoom.ShotB - TestRoom.ShotA;
                return Vector3.forward;
            }
        }

        internal static void Toggle()
        {
            if (!Range.Active) return;
            Drawing = !Drawing;
            if (Drawing) { Range.Weapon(false); Range.Tell($"Drawing paths for {Kind}: aim where the drops should land, click to add"); }
            else Range.Tell("Path drawing off");
        }

        static Camera Cam()
        {
            try { var c = CameraManager.Instance?.Camera; if (c != null) return c; } catch { }
            return Camera.main;
        }

        // every frame in the range
        internal static void Tick()
        {
            if (!Range.Active) { Drawing = false; TestRoom.Preview.Clear(); poolUsed = 0; return; }
            TestRoom.Preview.Clear(); poolUsed = 0;
            var set = Get(Kind);
            Vector3 o = Origin, fwd = Forward;
            Color col = TestRoom.ColorOf(Kind);
            // the kind's paths drawn as they would fly (faint: a few random drops of each)
            if (Drawing || ShowPreview)
            {
                var st = UnityEngine.Random.state;
                UnityEngine.Random.InitState(1234);
                foreach (var p in set.Paths)
                {
                    Preview(o, Dir(p.Yaw, p.Pitch, fwd) * p.Speed, new Color(col.r, col.g, col.b, 0.95f));
                    for (int k = 0; k < 6; k++) Preview(o, Launch(p, fwd), new Color(col.r, col.g, col.b, 0.3f));
                }
                UnityEngine.Random.state = st;
            }
            if (!Drawing || Designer.Open) return;

            // aim: the view's ray onto the room; the launch from the origin that lands there at the brush speed
            var cam = Cam();
            if (cam == null) return;
            var ray = new Ray(cam.transform.position, cam.transform.forward);
            Vector3 target = Physics.Raycast(ray, out var h, 30f, TestRoom.RoomMask, QueryTriggerInteraction.Ignore) ? h.point : ray.GetPoint(8f);
            aimOk = Solve(o, target, ref BrushSpeed, out aimLaunch, out aimNote);
            if (aimOk)
            {
                Preview(o, aimLaunch, new Color(1f, 1f, 1f, 1f));
                var st = UnityEngine.Random.state;
                UnityEngine.Random.InitState(99);
                var brush = Relative(aimLaunch, fwd);
                for (int k = 0; k < 8; k++) Preview(o, Launch(brush, fwd), new Color(1f, 1f, 1f, 0.3f));
                UnityEngine.Random.state = st;
            }

            // mouse: click adds, wheel = speed, shift + wheel = cone, backspace = last one off
            float wheel = Input.mouseScrollDelta.y;
            bool shift = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);
            if (wheel != 0f)
            {
                if (shift) BrushCone = Mathf.Clamp(BrushCone + Mathf.Sign(wheel) * 2f, 0f, 90f);
                else BrushSpeed = Mathf.Clamp(BrushSpeed + Mathf.Sign(wheel) * 0.25f, 0.5f, 25f);
            }
            if (Input.GetMouseButtonDown(0) && aimOk)
            {
                set.Paths.Add(Relative(aimLaunch, fwd));
                set.On = true;
                Designer.SetPaths(Changed());
                Range.Tell($"{Kind}: path {set.Paths.Count} added");
            }
            if (Input.GetKeyDown(KeyCode.Backspace) && set.Paths.Count > 0)
            {
                set.Paths.RemoveAt(set.Paths.Count - 1);
                Designer.SetPaths(Changed());
                Range.Tell($"{Kind}: last path taken off ({set.Paths.Count} left)");
            }
        }

        static FPath Relative(Vector3 launch, Vector3 fwd)
        {
            fwd.y = 0f; if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward; fwd.Normalize();
            Vector3 d = launch.normalized, flat = new Vector3(d.x, 0f, d.z);
            float yaw = flat.sqrMagnitude > 1e-6f ? Vector3.SignedAngle(fwd, flat.normalized, Vector3.up) : 0f;
            float pitch = Mathf.Asin(Mathf.Clamp(d.y, -1f, 1f)) * Mathf.Rad2Deg;
            return new FPath { Yaw = yaw, Pitch = pitch, Speed = launch.magnitude, Cone = BrushCone, Var = BrushVar, Share = 1f };
        }

        // the launch from o that lands on t at speed v (the low arc); too slow to get there = the speed is raised to just enough
        static bool Solve(Vector3 o, Vector3 t, ref float v, out Vector3 launch, out string note)
        {
            launch = Vector3.zero; note = "";
            float g = -Physics.gravity.y; if (g < 0.1f) g = 9.81f;
            Vector3 d = t - o; Vector3 flat = new Vector3(d.x, 0f, d.z);
            float x = flat.magnitude, y = d.y;
            if (x < 0.02f) { launch = (y >= 0 ? Vector3.up : Vector3.down) * v; return true; }
            float need = Mathf.Sqrt(g * (y + Mathf.Sqrt(x * x + y * y)));
            if (v < need * 1.01f) { v = Mathf.Min(25f, need * 1.01f); note = "speed raised to reach"; }
            float v2 = v * v, disc = v2 * v2 - g * (g * x * x + 2f * y * v2);
            if (disc < 0f) { note = "out of reach"; return false; }
            float ang = Mathf.Atan((v2 - Mathf.Sqrt(disc)) / (g * x));
            launch = flat / x * Mathf.Cos(ang) * v + Vector3.up * Mathf.Sin(ang) * v;
            return true;
        }

        // a flight traced onto the room (as Spray.Fly does it), into the preview lines
        static readonly List<List<Vector3>> ptsPool = new List<List<Vector3>>(); static int poolUsed;
        static void Preview(Vector3 p0, Vector3 v0, Color c)
        {
            Vector3 g = Physics.gravity, p = p0, v = v0; float dt = 0.04f;
            // 1.2.91.9: point lists reused from a pool (were new every frame for every previewed path)
            if (poolUsed >= ptsPool.Count) ptsPool.Add(new List<Vector3>(48));
            var pts = ptsPool[poolUsed++]; pts.Clear(); pts.Add(p);
            for (int k = 0; k < 45; k++)
            {
                Vector3 np = p + v * dt + 0.5f * dt * dt * g, seg = np - p; float len = seg.magnitude;
                if (len > 1e-4f && Physics.Raycast(p, seg / len, out var h, len, TestRoom.RoomMask, QueryTriggerInteraction.Ignore)) { pts.Add(h.point); break; }
                pts.Add(np); p = np; v += g * dt;
            }
            TestRoom.Preview.Add((pts, c));
        }

        // ---------------- on screen while drawing ----------------
        internal static void OnGUI()
        {
            if (!Drawing || !Range.Active || Designer.Open) return;
            var set = Get(Kind);
            var st = new GUIStyle(GUI.skin.box) { fontSize = 14, richText = true, alignment = TextAnchor.MiddleCenter };
            st.normal.textColor = Color.white;
            string k = Plugin.PathDrawKey.Value.ToString();
            GUI.Label(new Rect(Screen.width / 2f - 420f, Screen.height - 120f, 840f, 52f),
                $"<b>DRAWING PATHS: {Kind}</b> ({set.Paths.Count} drawn)   aim where the drops should land   <b>click</b> add   <b>wheel</b> speed {BrushSpeed:0.00} m/s   <b>shift + wheel</b> scatter {BrushCone:0}°\n" +
                $"<b>Backspace</b> take the last off   {Plugin.HitDesignerKey.Value} window (kind, presets, fine tune)   {k} done{(aimNote.Length > 0 ? "   · " + aimNote : "")}", st);
            // a dot in the middle of the view
            var c0 = GUI.color; GUI.color = aimOk ? Color.white : new Color(1f, 0.4f, 0.4f);
            GUI.DrawTexture(new Rect(Screen.width / 2f - 2f, Screen.height / 2f - 2f, 4f, 4f), Texture2D.whiteTexture);
            GUI.color = c0;
        }
    }
}
