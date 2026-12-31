using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using EFT;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    internal static partial class Designer
    {
        internal static readonly string MenuTestArg = Environment.GetEnvironmentVariable("BG_MENUTEST"); internal static bool MenuTest => !string.IsNullOrEmpty(MenuTestArg);
        static List<(float wait, string name, Action a)> plan; static int planAt = -1, picN; static float planNext; static string planShot;
        static string ShotDir { get { string d = Path.Combine(BepInEx.Paths.BepInExRootPath, "bg_shots"); Directory.CreateDirectory(d); return d; } }
        static ConfigEntryBase Ent(string key) { foreach (var o in rows) if (o.Key == key) return o.E; return null; }
        static Row_ RowOf(string key) { foreach (var o in rows) if (o.Key == key) return o; return null; }
        static void TestSet(string key, float part)
        {
            var o = RowOf(key); if (o == null) { Plugin.Log.LogWarning("[MenuTest] no setting " + key); return; }
            Bounds_(o.E, out var a, out var z); float v = Mathf.Lerp(Convert.ToSingle(a), Convert.ToSingle(z), part); Set(o.E, As(o.E, v)); Touched(o, false);
        }
        static void TestSetW(string key, float part) { var o = RowOf(key); Bounds_(o.E, out var a, out var z); Write_(o.E, As(o.E, Mathf.Lerp(Convert.ToSingle(a), Convert.ToSingle(z), part))); Touched(o, false); }
        static void SaveRt(RenderTexture rt, string name)
        {
            if (rt == null) return; var old = RenderTexture.active; RenderTexture.active = rt; var t = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); t.Apply(); RenderTexture.active = old;
            File.WriteAllBytes(Path.Combine(ShotDir, name + ".png"), ImageConversion.EncodeToPNG(t)); UnityEngine.Object.Destroy(t);
        }
        static Color32[] Small_()
        {
            var t = RenderTexture.GetTemporary(320, 200, 0); Graphics.Blit(TestRoom.Rt, t); var old = RenderTexture.active; RenderTexture.active = t; var x = new Texture2D(320, 200, TextureFormat.RGB24, false);
            x.ReadPixels(new Rect(0, 0, 320, 200), 0, 0); x.Apply(); RenderTexture.active = old; RenderTexture.ReleaseTemporary(t); var px = x.GetPixels32(); var r = new Color32[px.Length]; for (int i = 0; i < r.Length; i++) r[i] = px[i]; UnityEngine.Object.Destroy(x); return r;
        }
        static int Differ(Color32[] a, Color32[] b)
        {
            int n = 0; if (a == null || b == null) return -1; int R(Color32 c) => c.r - Mathf.Max(c.g, c.b); for (int i = 0; i < a.Length; i++) if (Mathf.Abs(R(a[i]) - R(b[i])) > 14) n++; return n;
        }
        static string OnLine()
        {
            var p = Dummy.P; if (p == null) return "no dummy"; Vector3 a = atIn, d = (atOut - atIn).normalized; float len = (atOut - atIn).magnitude; var o = new System.Text.StringBuilder($"{len * 100f:0.0} cm:");
            foreach (var s in ((Component)p).GetComponentsInChildren<SkinnedMeshRenderer>())
            {
                if (s == null || !s.enabled || s.sharedMesh == null || s.forceRenderingOff) continue; var m = new Mesh(); s.BakeMesh(m, true); UnityEngine.Vector3[] v; int[] T; try { v = m.vertices; T = s.sharedMesh.triangles; } catch { continue; } var M = s.transform.localToWorldMatrix; UnityEngine.Object.Destroy(m); if (v.Length == 0 || T.Length == 0) continue;
                for (int i = 0; i < v.Length; i++) v[i] = M.MultiplyPoint3x4(v[i]); var hits = new List<float>(); var clear = new float[10]; for (int i = 0; i < 10; i++) clear[i] = 9f;
                for (int t = 0; t + 2 < T.Length; t += 3)
                {
                    if (T[t] >= v.Length || T[t + 1] >= v.Length || T[t + 2] >= v.Length) continue; Vector3 A = v[T[t]]; float k0 = Vector3.Dot(A - a, d); if (k0 < -0.05f || k0 > len + 0.05f) continue; Vector3 off = A - a - d * k0; float q = off.magnitude; int bin = Mathf.Clamp((int)(k0 / len * 10f), 0, 9); if (q < clear[bin]) clear[bin] = q; if (q > 0.1f) continue;
                    Vector3 e1 = v[T[t + 1]] - A, e2 = v[T[t + 2]] - A, h = Vector3.Cross(d, e2); float det = Vector3.Dot(e1, h); if (Mathf.Abs(det) < 1e-10f) continue; Vector3 s0 = a - d * 0.1f - A; float x = Vector3.Dot(s0, h) / det; if (x < 0f || x > 1f) continue; Vector3 qe = Vector3.Cross(s0, e1); float y = Vector3.Dot(d, qe) / det; if (y < 0f || x + y > 1f) continue; hits.Add(Vector3.Dot(e2, qe) / det - 0.1f);
                }
                if (hits.Count == 0 && !s.name.Contains("solid")) continue; hits.Sort(); o.Append($"\n   {s.name}: on the line at {string.Join(", ", hits.Select(q => (q * 100f).ToString("0.0")))}" + (s.name.Contains("solid") ? " | clear cm " + string.Join(" ", clear.Select(q => (q * 100f).ToString("0.0"))) : ""));
            }
            return o.ToString();
        }
        internal static bool MenuTestStep(float now)
        {
            if (plan == null)
            {
                MapStudio(); plan = new List<(float, string, Action)>(); void S(float w, string n, Action a) => plan.Add((w, n, a)); bool shortRun = MenuTestArg == "modes";
                S(1f, null, () => { Plugin.NewMenu.Value = true; if (!Open) Show(true); });
                if (MenuTestArg == "hand")
                {
                    S(2f, null, () => { Go("pools"); Plugin.Log.LogInfo($"[MenuTest] hand ready {Screen.width}x{Screen.height}"); });
                    for (int i = 0; i < 24; i++) { bool pic = i % 3 == 2; S(1f, pic ? "hand" : null, () => Plugin.Log.LogInfo($"[MenuTest] hand: page {page?.Id}, pool size {Plugin.PoolSize.Value:0.00}, spread {Plugin.PoolTime.Value:0.0}, pools {Plugin.Pools.Value}, search '{find}', scroll {mScroll.y:0}, undo {undo.Count}, showing {peekText}{(peekE != null ? " now" : "")}, mode {Mode}, view {cYaw:0} {cDist:0.00}, mouse {Input.mousePosition}, focus {Application.isFocused}")); }
                    S(1f, null, () => Show(false)); return false;
                }
                if (MenuTestArg == "hand3")
                {
                    S(5f, null, () => { sBullet = null; same = false; Go("holes"); Plugin.RangeClickWhat.Value = "Aim with the laser"; }); S(1f, null, () => { StartAim(); Plugin.Log.LogInfo($"[MenuTest] hand ready {Screen.width}x{Screen.height}"); });
                    for (int i = 0; i < 44; i++) S(0.6f, i % 8 == 7 ? "hand" : null, () => Plugin.Log.LogInfo($"[MenuTest] hand: open {Open}, laser {AimOn}, bullet {CurCal} {AmmoSay(CurCal)}, test {events[HandIx].Id}, same {same}, shots {aimShots}, tests {handTests}, caliber {calEdit}, does {Plugin.RangeClickWhat.Value}, page {page?.Id}"));
                    S(1f, null, () => Show(false)); return false;
                }
                if (MenuTestArg == "hand2")
                {
                    S(5f, null, () => { sBullet = null; Go("holes"); Plugin.Log.LogInfo($"[MenuTest] hand ready {Screen.width}x{Screen.height}"); });
                    for (int i = 0; i < 52; i++) S(1f, i % 3 == 2 ? "hand" : null, () => Plugin.Log.LogInfo($"[MenuTest] hand: open {Open}, caliber {calEdit}, own {CalOwn.Count("Caliber9x19PARA")}, general exit {Ent("Solid voxel body: exit hole size").BoxedValue}, picker {picker} '{pickFind}', drawer {drawer}, part {PartSay()} {SideSay()}, picked {hasPick}, same {same}, holes {holeCount}, bullet {CurCal}, by hand {aimShots}, laser {AimOn}, at {aimPart}, focus {Application.isFocused}"));
                    S(1f, null, () => Show(false)); return false;
                }
                if (MenuTestArg == "react")
                {
                    Color32[] a1 = null, a2 = null; var done = new HashSet<string>();
                    foreach (var o in rows.Where(q => q.E != null && q.Page != "start" && q.Page != "old" && q.Page != "expert").OrderBy(q => q.Scene))
                    {
                        var s0 = SceneOf(o.Scene); if (s0 == null || s0.Body || s0.Id == "mist" || !HasMode(o.Modes, 'V') || !done.Add(o.Key)) continue;
                        object lo, hi; if (o.E.BoxedValue is bool) { lo = false; hi = true; } else { Bounds_(o.E, out lo, out hi); if (Equals(lo, hi)) continue; }
                        var row = o; object was = o.E.BoxedValue; bool needWas = o.Need != null && o.Need.Value; float w = s0.Id == "wall_runs" ? 1.3f : s0.Id == "wall_splat" || s0.Id == "colour" || s0.Id == "ceiling" ? 0.7f : 0.25f;
                        void Put(object v) { if (scene.Id != row.Scene) SetScene(row.Scene, true); if (row.Need != null) Temp(row.Need, true); Temp(row.E, v); sceneKey = row.Key; wantAt = Time.unscaledTime; }
                        S(w, null, () => Put(lo)); S(w, null, () => { a1 = Small_(); Put(lo); }); S(w, null, () => { a2 = Small_(); Put(hi); });
                        S(0.01f, null, () => { var b = Small_(); Temp(row.E, was); if (row.Need != null) Temp(row.Need, needWas); Plugin.Log.LogInfo($"[MenuTest] react|{row.Scene}|{row.Key}|{Differ(a1, a2)}|{Differ(a1, b)}|{Differ(a2, b)}"); });
                    }
                    S(1f, null, () => Show(false)); return false;
                }
                if (MenuTestArg == "peek")
                {
                    void Say(string n, float want) => Plugin.Log.LogInfo($"[MenuTest] {n}: pool size {Plugin.PoolSize.Value:0.00} want {want:0.00} {(Mathf.Abs(Plugin.PoolSize.Value - want) < 0.01f ? "OK" : "WRONG")}");
                    void Pk() { var o = RowOf("Pool size"); Bounds_(o.E, out var a, out var z); Peek(o.E, z, o.Hi); }
                    void Cmp() { var o = RowOf("Pool size"); Bounds_(o.E, out var a, out var z); Compare(o.E, a, z, o.Lo, o.Hi); }
                    S(2f, null, () => { Go("pools"); Set(Plugin.PoolSize, 1.5f); });
                    S(1.5f, "peek", Pk); S(5f, "peek_back", () => { }); S(0.1f, null, () => Say("peek alone", 1.5f));
                    S(1f, null, Pk); S(6f, "set_in_peek", () => Set(Plugin.PoolSize, 0.7f)); S(0.1f, null, () => Say("set during a peek", 0.7f));
                    S(1f, null, Pk); S(6f, "undo_in_peek", Undo); S(0.1f, null, () => Say("undo during a peek", 1.5f));
                    S(0.02f, null, Cmp); S(4f, "set_in_compare", () => Set(Plugin.PoolSize, 0.9f)); S(0.1f, null, () => Say("set during compare", 0.9f));
                    S(2f, "compare", Cmp); S(2f, "after_compare", () => { EndCompare(); Set(Plugin.PoolSize, 1f); }); S(0.1f, null, () => Say("after compare", 1f));
                    S(3f, "runs", () => Go("runs")); S(3f, "trails", () => Go("trails")); S(1f, null, () => Show(false));
                    return false;
                }
                if (MenuTestArg == "tools")
                {
                    int bad = 0; void Ok(string n, bool ok) { if (!ok) bad++; Plugin.Log.LogInfo($"[MenuTest] {(ok ? "OK" : "WRONG")}: {n}"); }
                    const string nine = "Caliber9x19PARA"; var ex = Ent("Solid voxel body: exit hole size"); float gen = 0f; int holes0 = 0, shots0 = 0; string own0 = Plugin.CalibreOwnCfg.Value; var cr = Ent("Curved runs"); object crWas = cr?.BoxedValue;
                    S(6f, "holes", () => { sBullet = null; same = false; life = 0; Go("holes"); });
                    S(0.5f, "d_bullet", () => drawer = "bullet"); S(0.5f, "d_shot", () => drawer = "shot"); S(0.5f, "d_dummy", () => drawer = "dummy"); S(0.5f, "d_room", () => drawer = "room"); S(0.5f, "d_view", () => drawer = "view");
                    S(5f, "head_left", () => { drawer = "shot"; SetPart(0); SetSide(90, 0); }); S(5f, "belly_above", () => { SetPart(3); SetSide(0, 65); }); S(4f, null, () => { SetSide(0, 0); SetPart(-1); });
                    S(0.5f, "pick_all", () => { drawer = "bullet"; OpenPicker(1); }); S(0.5f, "pick_find", () => pickFind = "ak"); S(0.5f, "pick_ammo", () => pickInfo = "Caliber545x39"); S(0.5f, "pick_edit", () => OpenPicker(2));
                    S(6f, "cal_on", () => { gen = Convert.ToSingle(ex.BoxedValue); StartCal(nine); Ok("the caliber is edited", calEdit == nine && CurCal == nine); });
                    S(6f, "cal_big", () => { TestSetW("Solid voxel body: exit hole size", 0.9f); Ok("own value kept apart", CalOwn.Has(nine, ex) && Mathf.Abs(Convert.ToSingle(ex.BoxedValue) - gen) < 1e-4f); });
                    S(0.2f, null, () => Plugin.Log.LogInfo($"[MenuTest] cal_big: exit measured {holeOut * 100f:0.0} cm, in {holeIn * 100f:0.0} cm"));
                    S(1.5f, "cal_peek", () => { var o = RowOf("Solid voxel body: exit hole size"); Bounds_(ex, out var a, out var z); Peek(ex, a, o.Lo); }); S(0.3f, null, () => { float want = Convert.ToSingle(peekOld); StopPeek(); Ok("own value back after show me", Mathf.Abs(Convert.ToSingle(CalOwn.Value(nine, ex)) - want) < 1e-4f && Mathf.Abs(Convert.ToSingle(ex.BoxedValue) - gen) < 1e-4f); });
                    S(2f, "cal_page", () => { Go("walls"); Ok("still that caliber on another page", calEdit == nine); more.Add("~shared"); });
                    S(0.4f, "cal_search", () => find = "size"); S(0.4f, "cal_mode", () => { find = ""; Go("holes"); AskMode('S'); Ok("damage mode waits for an answer", Mode == 'V' && calEdit == nine); }); S(0.4f, "cal_mine", () => { askMode = '\0'; OpenPicker(2); pickKind = 'M'; });
                    S(0.4f, "cal_only", () => { picker = 0; onlyChanged = true; });
                    S(3f, "gen_notice", () => { onlyChanged = false; FinishCal(); sBullet = nine; last = RowOf("Solid voxel body: exit hole size"); Ok("general again, own value stays", calEdit == null && CalOwn.Has(nine, ex)); });
                    S(0.4f, "cal_back", () => { StartCal(nine); Back_(ex); Ok("use general removes it", !CalOwn.Has(nine, ex) && Plugin.CalibreOwnCfg.Value == own0); FinishCal(); sBullet = null; });
                    S(5f, null, () => { same = false; Go("holes"); }); S(3f, null, () => { same = true; holes0 = holeCount; TestSet("Solid voxel body: exit hole size", 0.5f); }); S(3f, null, () => { Ok($"a slider adds no wound to the kept dummy ({holes0} -> {holeCount})", holeCount == holes0 && holes0 > 0); Set(ex, gen); shootNow = true; SetPart(3); }); S(0.5f, "same_two", () => { Ok($"Shoot again adds one ({holes0} -> {holeCount})", holeCount > holes0); });
                    S(5f, null, () => { same = false; SetPart(-1); SetScene("hole_chest", true); });
                    S(1.5f, "changed", () => { Go("runs"); if (cr != null) Set(cr, !(bool)cr.DefaultValue); Ok("a changed switch is marked", RowOf("Curved runs") != null && Mark(RowOf("Curved runs"))); }); S(0.5f, "changed_only", () => onlyChanged = true); S(0.5f, null, () => { onlyChanged = false; if (cr != null) Set(cr, crWas); });
                    S(5f, null, () => { Go("holes"); StartCal(nine); }); S(4.5f, null, () => { shots0 = aimShots; StartAim(); });
                    S(0.6f, "aim", () => { Plugin.Log.LogInfo($"[MenuTest] aim: on {AimOn}, weapon out {Range.WeaponOut}, cursor {Cursor.lockState}, at {aimWho} {aimPart} {aimAt}, menu open {Open}"); var hp = Range.HP; var c = Dummy.Part(EBodyPartColliderType.RibcageUp); if (c != null) { var d = c.bounds.center - EyeCam().transform.position; var e = Quaternion.LookRotation(d).eulerAngles; hp.MovementContext.Rotation = new Vector2(e.y, Mathf.DeltaAngle(0f, e.x)); } });
                    S(0.8f, "aim_at", () => { }); S(4f, "aim_shot", () => { Plugin.Log.LogInfo($"[MenuTest] aim: at {aimWho} {aimPart}, on {AimOn}, up {aimUp}"); AimFire(); }); S(6f, "aim_again", AimFire);
                    S(1.5f, "aim_back", () => { Ok($"two shots fired by hand ({aimShots - shots0})", aimShots - shots0 == 2); shots0 = aimShots; Show(true); }); S(0.3f, null, () => { Ok("back in the menu: caliber kept, no extra shot", calEdit == nine && aimShots == shots0 && queue.Count == 0); Show(false); }); S(1f, null, () => { Show(true); Ok("opened again: all bullets", calEdit == null); });
                    S(0.5f, null, () => Plugin.Log.LogInfo($"[MenuTest] tools: {bad} wrong; own values as before {Plugin.CalibreOwnCfg.Value == own0}")); S(0.5f, null, () => Show(false)); return false;
                }
                if (MenuTestArg == "round3")
                {
                    int bad = 0; void Ok(string n, bool ok) { if (!ok) bad++; Plugin.Log.LogInfo($"[MenuTest] {(ok ? "OK" : "WRONG")}: {n}"); }
                    var ch = Ent("Solid voxel body: clean hole through, chance"); var wd = Ent("Solid voxel body: clean hole through, width"); var arm = Ent("Shot hole size (m)"); object armWas = arm?.BoxedValue; int n0 = 0, h0 = 0; string own0 = Plugin.CalibreOwnCfg.Value; Plugin.RangeClickWhat.Value = "Aim with the laser";
                    void Pics(string n) => S(0.4f, null, () => { SaveRt(TestRoom.Rt, "rt_" + n + "_in"); SaveRt(TestRoom.Rt2, "rt_" + n + "_out"); Plugin.Log.LogInfo("[MenuTest] line " + n + " " + (OnLine() + (Dummy.P != null ? Atsuko.Gore.BodyCopy.HoleSay(((Component)Dummy.P).transform) : "")).Replace("\n", " ## ")); });
                    void Straight() => LineCam();
                    S(7f, "thru_off", () => { sBullet = "Caliber762x54R"; same = false; life = 0; Go("holes"); Set(ch, 0f); wantAt = Time.unscaledTime; }); S(0.5f, null, Straight); Pics("off");
                    S(7f, "thru_on", () => { n0 = Atsuko.Gore.VoxBody.Throughs; Set(ch, 1f); wantAt = Time.unscaledTime; }); S(0.8f, "thru_on2", () => { Straight(); Ok($"a hole goes through ({Atsuko.Gore.VoxBody.Throughs - n0})", Atsuko.Gore.VoxBody.Throughs > n0); }); Pics("on");
                    S(7f, "thru_wide", () => { Set(wd, 3f); wantAt = Time.unscaledTime; }); S(0.8f, "thru_wide2", Straight); Pics("wide");
                    if (Environment.GetEnvironmentVariable("BG_THRU") == "1")
                    {
                        S(7f, null, () => { SetPart(-1); Set(wd, wd.DefaultValue); }); S(0.6f, null, Straight); int nr = 0; Renderer cur = null;
                        for (int k = 0; k < 14; k++) S(0.25f, null, () =>
                        {
                            if (cur != null) { SaveRt(TestRoom.Rt, "leave_" + (nr - 1).ToString("00")); cur.forceRenderingOff = false; cur = null; } if (Dummy.P == null) return;
                            var l = ((Component)Dummy.P).GetComponentsInChildren<Renderer>().Where(x => x != null && x.enabled && !x.forceRenderingOff && x.bounds.IntersectRay(new Ray(atIn - (atOut - atIn), atOut - atIn)) && x.isVisible).ToList();
                            if (nr < l.Count) { cur = l[nr]; cur.forceRenderingOff = true; Plugin.Log.LogInfo($"[MenuTest] leave out {nr:00}: {cur.name} ({cur.sharedMaterial?.shader?.name})"); nr++; }
                        });
                    }
                    foreach (int q in new[] { 3, 5 }) { int p = q; S(7f, "thru_part" + p, () => { SetPart(p); }); S(0.6f, null, Straight); Pics("part" + p); }
                    S(7f, "thru_9mm", () => { SetPart(-1); Set(wd, wd.DefaultValue); sBullet = "Caliber9x19PARA"; wantAt = Time.unscaledTime; }); S(0.6f, null, Straight); Pics("9mm");
                    S(1f, null, () => { Set(ch, ch.DefaultValue); }); if (Environment.GetEnvironmentVariable("BG_THRU") == "1") { S(1f, null, () => Show(false)); return false; }
                    S(1f, "edit_button", () => { StartCal(CurCal); Ok("editing the bullet that is fired", calEdit == "Caliber9x19PARA"); }); S(5f, null, () => FinishCal());
                    S(1f, "handrow_test", () => Plugin.RangeClickWhat.Value = "Run a test"); S(1f, "pools_row", () => Go("pools")); S(1f, null, () => { Plugin.RangeClickWhat.Value = "Aim with the laser"; Go("holes"); });
                    S(3.5f, "aim", StartAim);
                    S(0.6f, "wheel", () => { var seen = new HashSet<string>(); for (int i = 0; i < WheelCals().Count; i++) { AimWheel(1); seen.Add(sBullet); } Ok($"the wheel shows every caliber ({seen.Count} of {WheelCals().Count})", seen.Count == WheelCals().Count && seen.Count > 15); Plugin.Log.LogInfo("[MenuTest] wheel: " + string.Join(", ", WheelCals().Select(CalSay))); AimWheel(1); });
                    S(0.6f, "wheel_ammo", () => { string a = AmmoSay(CurCal); StepLoad(HandCal, 1); Ok($"other ammo ({a} -> {AmmoSay(CurCal)})", AmmoSay(CurCal) != a); });
                    foreach (int q in new[] { 0, 2, 3, 5, 6 }) { int e = q; S(9f, "test_" + events[e].Id, () => { Plugin.RangeClickWhat.Value = "Run a test"; sBullet = null; h0 = handTests; evIx = e; Ok("no laser while tests are on", HandOn && !AimOn); ClickFire(); Ok("test " + events[e].Name + " (" + info + ")", handTests == h0 + 1); }); }
                    S(4f, "back", () => Show(true)); S(0.3f, null, () => { Ok("menu open again", Open && !wantFire); Plugin.RangeClickWhat.Value = "Aim with the laser"; Plugin.Log.LogInfo($"[MenuTest] round3: {bad} wrong; own values as before {Plugin.CalibreOwnCfg.Value == own0}"); Show(false); });
                    return false;
                }
                if (MenuTestArg == "flow")
                {
                    float ft = 0f; int fn = 0; double m0 = 0;
                    void Mark(string n) => S(0.05f, null, () => { SaveRt(TestRoom.Rt, "rt_" + n); Plugin.Log.LogInfo($"[MenuTest] {n}: pieces {Spray.RillsMade}, spills {Spray.SpillsMade}, joins {Spray.FlowJoins}, pours {Spray.PoursMade}, pools {Spray.FlowPools}, marks {World.LeftIn(TestRoom.Box)}"); });
                    void Frames(string n) { S(0.05f, null, () => { ft = Time.unscaledTime; fn = Time.frameCount; m0 = Spray.FlowMs; }); S(3f, null, () => Plugin.Log.LogInfo($"[MenuTest] {n}: {(Time.unscaledTime - ft) * 1000f / Mathf.Max(1, Time.frameCount - fn):0.00} ms a frame, flowing blood {(Spray.FlowMs - m0) / Mathf.Max(1, Time.frameCount - fn):0.0000} ms a frame, worst {Spray.FlowMsMax:0.00} ms")); }
                    S(2f, "new_page", () => { Go("new"); Set(Plugin.NewFlow, false); Set(Plugin.NewSpill, false); });
                    if (Environment.GetEnvironmentVariable("BG_FLOW") == "rail")
                    {
                        foreach (int k in new[] { 0, 1, 2, 3 })
                        {
                            int q = k; string t = new[] { "rail_gravel_off", "rail_gravel_on", "rail_sleeper_off", "rail_sleeper_on" }[k];
                            S(1f, null, () => { sSeed = 11; RailTop = q > 1; Spray.EdgesMissed = Spray.EdgesSlanted = 0; Set(Plugin.NewSpill, q % 2 == 1); Set(Plugin.NewFlow, q % 2 == 1); SetScene("flow_rail", true); });
                            S(3f, null, () => { }); Mark(t + "_a"); S(9f, null, () => { }); Mark(t); S(0.1f, null, () => Plugin.Log.LogInfo($"[MenuTest] {t}: edges missed {Spray.EdgesMissed}, bevelled or slanted {Spray.EdgesSlanted}"));
                        }
                        S(1f, null, () => { Set(Plugin.NewFlow, false); Set(Plugin.NewSpill, false); Show(false); }); return false;
                    }
                    foreach (var id in new[] { "flow_bench", "flow_crate", "flow_stairs", "flow_bench", "flow_crate" })
                    {
                        if (Environment.GetEnvironmentVariable("BG_FLOW") is string only && only.Length > 0 && !id.EndsWith(only)) continue;
                        string q = id; bool crate = q == "flow_crate";
                        foreach (bool nw in new[] { false, true })
                        {
                            bool on = nw; string t = q.Substring(5) + (on ? "_new" : "_old");
                            S(crate ? 3f : 2.5f, null, () => { Spray.FlowMsMax = 0; Set(Plugin.NewFlow, crate && on); Set(Plugin.NewSpill, !crate && on); SetScene(q, true); });
                            if (on && q == "flow_bench") { S(0.6f, null, () => { }); Mark(t + "_p"); Frames(t + " while it pours"); }
                            if (on) { Mark(t + "_a"); S(crate ? 3f : 2.5f, null, () => { }); Mark(t + "_b"); }
                            Frames(t); S(crate ? 5f : 3f, null, () => { }); Mark(t + "_end");
                        }
                    }
                    foreach (bool both in new[] { false, true })
                    {
                        bool b2 = both; string t = b2 ? "stairs_both" : "stairs_flow";
                        S(1f, null, () => { Set(Plugin.NewFlow, true); Set(Plugin.NewSpill, b2); SetScene("flow_crate", true); });
                        S(2f, null, () => SetScene("flow_stairs", true)); S(2.5f, null, () => { }); Mark(t + "_a"); S(0.05f, null, () => Plugin.Log.LogInfo($"[MenuTest] speed-up on the stairs {Spray.RunRush:0.0} (must be 1)"));
                        S(9f, null, () => { }); Mark(t + "_end");
                    }
                    if (Environment.GetEnvironmentVariable("BG_FLOW") == "bench") for (int k = 0; k < 9; k++)
                        {
                            int z = k; S(z < 5 ? 5.5f : z == 5 ? 0.6f : 9f, null, () => { Set(Plugin.NewSpill, true); sSeed = 11 + z * 7; SetScene(z < 5 ? "flow_bench" : "flow_stairs", true); });
                            if (z == 5) for (int i = 0; i < 9; i++) { S(0.6f, null, () => { }); Mark("time" + i); }
                            if (z < 5) for (int i = 0; i < 3; i++) { Mark("seed" + z + "_" + i); S(1.2f, null, () => { }); }
                            Mark("seed" + z);
                        }
                    S(0.1f, "new_page_on", () => { }); S(0.5f, null, () => { Set(Plugin.NewFlow, false); Set(Plugin.NewSpill, false); Go("holes"); }); S(1f, null, () => Show(false)); return false;
                }
                if (MenuTestArg == "short")
                {
                    S(8f, "start", () => Go("start"));
                    foreach (var id in new[] { "limbs", "heads", "falling", "blasts", "runs", "trails", "power", "impacts" }) { var q = id; S(q == "limbs" ? 13f : q == "trails" || q == "power" || q == "impacts" ? 3f : 7f, "page_" + q, () => Go(q)); }
                    foreach (float w in new[] { 0.9f, 0.5f, 0.5f, 0.5f }) { float d = w; S(d, "air", () => { if (page.Id != "air") Go("air"); }); }
                    foreach (var id in new[] { "hole_belly", "body_bleed", "ceiling" }) { var q = id; S(6f, "scene_" + q, () => SetScene(q, true)); }
                    S(7f, "exit_big", () => { Go("holes"); TestSet("Solid voxel body: exit hole size", 0.8f); }); S(1f, "presets", () => { presetList = true; }); S(1f, null, () => Show(false));
                    return false;
                }
                if (MenuTestArg == "find")
                {
                    void Where_(string n) { var a = look; Plugin.Log.LogInfo($"[MenuTest] {n}: time {Time.time:0}, looks at {look}, room {TestRoom.Box}, marks {World.LeftIn(TestRoom.Box)} | {World.Summary()}"); SaveRt(TestRoom.Rt, "rt_" + n); KillTest.Look(n, a, a + new Vector3(0.1f, 1.6f, -1.4f)); }
                    S(3f, "pool", () => { Go("pools"); }); S(0.5f, null, () => Where_("pool"));
                    void X(string n, Action a2) { S(0.8f, null, a2); S(0.1f, null, () => { SaveRt(TestRoom.Rt, "x_" + n); Plugin.Log.LogInfo($"[MenuTest] {n}: camera hdr {TestRoom.Cam.allowHDR} path {TestRoom.Cam.actualRenderingPath} mode {TestRoom.Cam.depthTextureMode}"); }); }
                    X("base", () => { });
                    X("nohdr", () => { TestRoom.ForceLow = true; }); X("hdr", () => { TestRoom.ForceLow = false; });
                    X("plain", () => { var sm = new Material(Shader.Find("Standard")); foreach (var r in TestRoom.Root.GetComponentsInChildren<Renderer>()) { var ms = r.sharedMaterials; for (int i = 0; i < ms.Length; i++) ms[i] = sm; r.sharedMaterials = ms; } });
                    X("plain_nohdr", () => { TestRoom.ForceLow = true; });
                    X("event", () => { TestRoom.ForceLow = false; TestRoom.TestEvent(UnityEngine.Rendering.CameraEvent.AfterGBuffer); });
                    X("back", () => TestRoom.TestEvent(UnityEngine.Rendering.CameraEvent.BeforeLighting));
                    S(1.5f, "world", () => Show(false));
                    return false;
                }
                S(6f, "start", () => Go("start"));
                foreach (char m in "VSMP") { char k = m; S(8f, "mode_" + k, () => { SetMode(k); SetScene("hole_repeat", true); wantAt = Time.unscaledTime + 1f; }); S(0.2f, null, () => { SaveRt(TestRoom.Rt, "modein_" + k); SaveRt(TestRoom.Rt2, "modeout_" + k); }); }
                S(2f, null, () => SetMode('V'));
                if (!shortRun)
                {
                    foreach (var p in new List<Page_>(pages)) { var q = p; if (q.Id == "start") continue; bool body = SceneOf(q.Scene)?.Body ?? false; S(q.Scene == "limb_off" ? 12f : body ? 8f : 3.5f, "page_" + q.Id, () => { Go(q.Id); }); }
                    S(2f, "pool_small", () => { Go("pools"); TestSet("Pool size", 0.1f); });
                    S(2f, "pool_big", () => TestSet("Pool size", 0.6f));
                    S(2f, "pool_compare", () => { var o = RowOf("Pool size"); Bounds_(o.E, out var a, out var z); Compare(o.E, a, z, o.Lo, o.Hi); });
                    S(1.5f, "pool_peek", () => { EndCompare(); var o = RowOf("Pool size"); Bounds_(o.E, out var a, out var z); Peek(o.E, z, o.Hi); });
                    S(5f, "pool_back", () => Set(Ent("Pool size"), Ent("Pool size").DefaultValue));
                    S(7f, "hole_small", () => { Go("holes"); TestSet("Cut only: bullet hole size", 0.1f); });
                    S(7f, "hole_big", () => TestSet("Cut only: bullet hole size", 0.7f));
                    S(7f, "exit_big", () => { var h = Ent("Cut only: bullet hole size"); Set(h, h.DefaultValue); TestSet("Solid voxel body: exit hole size", 0.8f); });
                    S(6f, "wall_compare", () => { var h = Ent("Solid voxel body: exit hole size"); Set(h, h.DefaultValue); Go("walls"); SetScene("wall_splat"); wantAt = -1f; foreach (var o in page.Rows) if (o.Scene == "wall_splat" && o.E.BoxedValue is float) { last = o; Bounds_(o.E, out var a, out var z); Compare(o.E, a, z, o.Lo, o.Hi); break; } });
                    foreach (var s in scenes) { var t = s; if (!(t.Id == "hole_belly" || t.Id == "head_small" || t.Id == "ceiling" || t.Id == "footprints" || t.Id == "drag" || t.Id == "body_bleed")) continue; S(t.Id == "limb_off" ? 10f : t.Body ? 7f : 3f, "scene_" + t.Id, () => { EndCompare(); SetScene(t.Id, true); }); }
                    S(1f, "groups", () => { Go("runs"); more.Add("Forks"); }); S(1f, "old", () => { Go("old"); }); S(1f, "search", () => { find = "pool"; });
                    S(1f, "presets", () => { find = ""; presetList = true; });
                    S(2f, "classic", () => { presetList = false; Set(Plugin.NewMenu, false); });
                    S(2f, "again", () => { Set(Plugin.NewMenu, true); OpenStudio(true); Go("start"); });
                    S(1f, null, () => Show(false));
                }
            }
            if (now < planNext) return false;
            if (planShot != null)
            {
                string f = Path.Combine(ShotDir, $"{++picN:00}_{planShot}.png"); planShot = null; ScreenCapture.CaptureScreenshot(f); planNext = now + 0.4f;
                Plugin.Log.LogInfo($"[MenuTest] {Path.GetFileName(f)}: page {page?.Id}, scene {scene?.Id}, mode {Mode}, holes {holeCount} in {holeIn * 100f:0.0} out {holeOut * 100f:0.0} cm, {1f / Mathf.Max(0.0001f, Time.smoothDeltaTime):0} fps, {info}"); return false;
            }
            if (++planAt >= plan.Count) { Plugin.Log.LogInfo("[MenuTest] finished"); return true; }
            var st = plan[planAt]; try { st.a(); } catch (Exception e) { Plugin.Log.LogError("[MenuTest] " + st.name + ": " + e); }
            planNext = now + st.wait; planShot = st.name; return false;
        }
    }
}
