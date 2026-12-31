using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;

namespace Atsuko.BloodFlow
{
    internal static class Layout
    {
        static readonly Dictionary<string, string> byKey = new Dictionary<string, string>();
        static readonly Dictionary<string, string> byOldAndKey = new Dictionary<string, string>();
        static readonly Dictionary<string, string> old = new Dictionary<string, string>();

        static void Put(string section, params string[] keys) { foreach (var k in keys) byKey[k] = section; }

        static Layout()
        {
            Put("1. General", "Enabled", "Own blood shapes", "Blood brightness", "Blood size (everything)", "Splat size follows the round power",
                "Light mode", "Flow speed", "Blood dries and darkens", "Drying time (x)", "Old blood turns lighter");
            byOldAndKey["Blood 1. General\nWeakest round counts as"] = "1. General";
            Put("2. Wounds and bleeding", "Wounds on bodies", "Wet wounds (own shader)", "Keep painted wounds round openings", "Paint left out of a shader hole (share)", "Layered flesh wounds", "Layered flesh wounds: how fast they open",
                "Painted wound width", "Wound size", "Blood on bodies: match wall blood", "Dark flesh look", "Dark flesh: darkness", "Blood runs down bodies", "Exit on every hit", "Exit chance (x)", "Exit wounds always cut a hole", "Wounds follow the round energy", "Head wounds in layers", "Head wounds: brain under the scalp (no skull layer)", "Wound squirts",
                "Bleeding time", "Flesh wound ambient light", "Wound bursts", "Wound burst size");
            Put("3. Arterial sprays and gushes", "Arterial sprays", "Arterial chance", "Arterial power", "Gushes", "Gush length (s)",
                "Smooth liquid streams", "Slow pour after a gush", "Slow pour length (s)");
            Put("4. Drops, spray and mist", "Drops seen in the air", "Drops seen in the air: size", "Flying drops size far away", "Mist at hits",
                "Blood mist clouds", "Blood mist size", "Blood mist brightness", "Exit spray", "Exit spray spread", "Spray amount", "Spray reach", "Entry squirt: own amount and reach", "Entry squirt amount", "Entry squirt reach", "All-round drops",
                "Angled drop size", "Strands between drops");
            Put("5. Splatter behind hits", "Blood behind hits", "Spatter size", "Spatter shrinks with distance", "Spatter size far away",
                "Spatter far away from (m)", "Big wall splat reach (m)", "Spatter on the lower wall behind hits", "Wall splats with painted drips",
                "Big splat under every hit", "Big floor splat size", "Big floor splats behind hits in the open", "Floor blood from hits (amount)", "Turn streaks a quarter", "Decal depth (m)");
            Put("6. Splat pictures", "Own splat pictures", "Medium splat pictures", "Flip splat tails", "Splats spread out", "Splash on landing",
                "Splash size", "Heavy drops land as small pools", "Drop lands round only when this square on", "Spatter turns directional below this squareness",
                "Varied turn and size for floor splats", "Floor impact pictures", "Directional splats on the floor", "Splat pictures allowed (made in the hit designer)", "Impact builder in use (made in the hit designer)");
            Put("7. Head explode blood", "Head pour comes out of the neck", "Head blowout drops round the body", "Head blowout big floor splats",
                "Head blowout spray", "Head burst spurt speed", "Head burst spurt length", "Big splat where the head hits the floor",
                "Whole head explode: splats round the feet", "Head explode: big wall splat behind every time", "Head explode: blood keeps its size far out",
                "Head explode: collar soaks", "Head explode: collar soak amount",
                "Head explode: big splats on side walls", "Head explode: wall splat reach (m)");
            Put("8. Open area kills", "Open area: blood plume", "Open area: floor fan", "Open area: one big floor splat",
                "Open area: plume and fan on body exits", "Open area: plume mist cloud");
            Put("9. Explosion blood", "Explosion kills tear bodies open", "Explosion wounds amount", "Explosion: wall blood all round", "Explosion blood splats");
            Put("10. Pools, runs and drips", "Pools under bodies", "New pool for new hits on the dead", "Pool size", "Pool growth seconds",
                "Pools follow dragged bodies", "Drag marks: long streaks", "Drag marks: strength", "Drag marks: width (x)", "Drag marks: trail length (x)", "Drips off edges", "Runs down walls", "Blood runs over edges", "Curved runs", "Own shaders",
                "Wall run speed", "Run length", "Wall runs: mostly short", "Drip trails", "Drip trails from yourself", "Drip trail: how many drops", "Drip trail: drop size", "Drip trail: spread",
                "Pool streaks: how many", "Pool streaks: length", "Pool streaks: width", "Pool size variation", "Small splash pools: streaks", "Wall runs: thickness", "Wall runs: how many per big splat", "Wall runs: how often drops start one", "Wall runs: smallest stain that runs (cm)", "Wall runs: small drops: thin streak chance", "Wall runs: small drops: streak length (cm)", "Wall runs: small drops: streak thickness (x)", "Rain washes blood away", "Rain: minutes to wash away", "Rain: body blood washes down to", "Rain: weakest rain that washes", "Rain: test as if it rains", "Bloody footprints", "Footprints: steps after a pool", "Footprints: range (m)", "Footprints: size (x)", "Wall runs: length variation", "Ceiling drips: how many", "Ceiling drips: drop size", "Ceiling drips: keep dripping for (s)", "Ceiling splat size", "Curved runs: length", "Curved runs: length variety", "Curved runs: bend variety", "Curved runs: point away from the splat centre", "Curved runs: share that run straight down", "Wall runs: share that fork", "Wall runs: fork: branches per run (most)", "Wall runs: fork: where it splits (share down the run)", "Wall runs: fork: where, variation", "Wall runs: fork: branch length (share of the rest)", "Wall runs: fork: branch length variation", "Wall runs: fork: branch angle", "Wall runs: fork: branch angle variation", "Wall runs: fork: branch width (x the run)", "Wall runs: split on contact (share)", "Wall runs: split on contact: strands (most)", "Wall runs: split on contact: spread", "Wall runs: split on contact: strand length (x the run)", "Wall runs: split on contact: strand length variation", "Wall slashes going up: share", "Wall slashes going up: length", "Wall slashes going up: streak down length", "Wall slashes: drop splat at the start", "Wall slashes: gravity bend", "Wall slashes going up: from upward speed (m/s)", "Wall slashes going up: fork (share)", "Wall slashes going up: streak down from the end (share)", "Wall slashes: share", "Wall slashes: from speed (m/s)", "Wall slashes: length", "Wall slashes: width", "Wall slashes: split into a feather (share)", "Wall slashes: drip down from the end (share)", "Wall slashes: point away from where the blood came from");
            Put("11. Game and HollywoodFX blood", "Replace the game blood", "Darken the game blood", "Game wall blood behind every hit",
                "HollywoodFX pictures for stains and spatter", "Turn off HollywoodFX stains and splatter");
            Put("12. Gore: general", "Round power", "Wound mode", "Cutting ease (cut mode)", "Cut size", "Gore from shots on the dead", "Clean cut edges",
                "Cut edge wobble", "Sync gore in Fika", "Sync ragdolls in Fika", "Sync every death fall", "Ragdoll sync: poses per second", "Ragdoll sync: smoothing delay (s)", "Ragdoll sync: blend-in (s)", "Weapons fall off dead bodies", "Sync mod weapon blood in Fika", "Helmets can be shot off", "Helmet shot off chance", "Flesh light buffer", "Holes per body",
                "Shot hole size (m)");
            byOldAndKey["Gore 3. Shots\nWeakest round counts as"] = "12. Gore: general";
            Put("13. Gore: chest and belly", "Chest / belly opens from (strength)", "Chest / belly opening size (m)",
                "Chest / belly opens after (hits in one place)", "Wound grows after (hits in one place)", "Wound grows per hit (m)",
                "Chest / belly wounds go all the way through", "Torn flesh rim round holes (cut mode)", "Body insides are flesh (cut mode)",
                "Pieces out every (hits into a wound)", "Pieces out at most (share of the body)", "Ribs and guts stay whole (cut mode)", "Full ribcage / guts destruction (cut mode)", "Guts wobble", "Guts wobble: how long (s)", "Guts wobble: speed",
                "Painted torn edge round openings (cut mode)", "Torn edge width", "Torn flesh rim (picture)", "Torn rim brightness", "Dark rim look", "Torn flesh rim: burst outward look", "Torn flesh rim: photo rims", "Torn flesh rim: photo sheet", "Opening blood run length", "Meat round the ribcage (cut mode)", "Shaped meat (simple mesh)", "Shaped meat: arms and legs too", "Solid insides (experimental)", "Solid insides: debug colours",
                "Fuller insides (cut mode)", "First opening size (m)", "Paint then cut: opens at depth", "Paint then cut: limbs open at depth", "Paint then cut: limb paint counted within (m)", "Paint then cut: paint stops at",
                "Paint then cut: big rounds cut at once from", "Big rounds cut living targets at once", "Chest openings per body",
                "Wounds reach toward hits", "Wound reach: off-centre share", "Wound reach: lobes per wound", "Plain holes: extensions per hole",
                "Insides of holes drawn up to (m)", "Cut through bulky gear", "Bulky gear reach (m)");
            Put("13a. Gore: voxel wounds and realistic holes", "Master: new wound system (1.3.2 and later)", "Cut only: bullet hole size", "Inside meat: textured flesh", "Cut only: no painted layer wounds", "Small holes: tight dark look", "Experimental: wounds painted on the skin", "Experimental: voxel wounds", "Experimental: voxel size (cm)", "Experimental: voxel wounds: shots never widen a hole", "Realistic holes: wound and tear pictures", "Realistic holes: depth inside small holes", "Voxel insides: flesh walls in openings", "Voxel insides: wall depth (cm)", "Realistic hole sizes", "Gear holes by the shader (vests, rigs)", "Solid voxel body (prototype)", "Solid voxel body: cell size (cm)", "Solid voxel body: shots to open the body", "Solid voxel body: small caliber power", "Solid voxel body: small caliber wound size", "Solid voxel body: exit hole size", "Solid voxel body: clean hole through, chance", "Solid voxel body: clean hole through, width", "Solid voxel body: belly hits until the guts spill", "Solid voxel body: hits until a torn half bursts", "Solid voxel body: ribs and organs are shot out", "Solid voxel body: explosion damage", "Solid voxel body: voxel heads", "Prototype: voxel head cell size (mm)", "Prototype: coarser voxel bodies beyond (m)", "Solid voxel body: flesh darkness", "Solid voxel body: torn flaps round holes", "Solid voxel body: limbs come off when shot through", "Layered body (test): real muscle layer under holes", "Layered body: muscle depth (cm)", "Repeated hits open the body", "Repeated hits: hits to open", "Debug: colour holes by how they are drawn");
            Put("14. Gore: head", "Head damage look", "Dynamic head: damage size", "Dynamic head: weakest round counts as", "Dynamic head: bullet hole size", "Dynamic head: face caves in", "Dynamic head: exit wound size", "Dynamic head: clean tunnel chance", "Realistic ballistics: penetration decides head blowouts", "Realistic ballistics: rounds expand below penetration", "Realistic ballistics: clean through from penetration", "Realistic ballistics: head damage left for clean rounds", "Realistic ballistics: clean tunnel chance for clean rounds", "Realistic ballistics: big rounds still blow heads from (J)", "Realistic ballistics: fragmenting rounds tear heads open", "Realistic ballistics: rounds fragment from", "Realistic ballistics: rounds fragment fully at", "Realistic ballistics: fragmenting rounds hit the head harder (x)", "Head: whole head switched off keeps its pieces and blood", "Dynamic head: brain torn out", "Dynamic head: skin torn wider than the bone (m)", "Dynamic head: bone plate size (m)", "Dynamic head: broken plates that stay", "Dynamic head: blood on the face", "Dynamic head: most of a head that can go", "Dynamic head: bursts are blowouts", "Dynamic head: blowout size", "Dynamic head: blowout leaves at least", "Dynamic head: blowout opens at once", "Head burst pieces follow the head missing", "Head burst pieces: amount", "Head kills: no dying breath", "Dynamic head: write over two frames", "Dynamic head: prepare heads on a background thread", "Dynamic head: big rounds still explode the whole head", "Dynamic head: blowout keeps the lower head", "Dynamic head: helmet flies off from (power)", "Shotgun: pellets on a head", "Shotgun: tight group needs (share of pellets)", "Shotgun: tight group size (m)", "Shotgun: tight group works up to (m)", "Shotgun: tight group explodes the whole head (chance)", "Shotgun: power of one pellet", "Shotgun: group power on chest and limbs", "Shotgun: most pellet holes per shot",
                "Head opens from (strength)", "Head opening size (m)", "Head: whole head can explode",
                "Head: whole head explodes from round power", "Head: whole head explode throws the skull and brain models",
                "Head: whole head explode piece size", "Head: whole head chance on a burst", "Head: clean hole through (optional)",
                "Head: clean hole through chance", "Head: clean hole through exit size (m)", "Solid head: share that can come off",
                "Solid head: chip depth (m)", "Solid head: top blows off", "Solid head: hits to blow the top off", "Head: chunks fly, no cuts",
                "Head: killing shot blows the brains out", "Head: burst chance and size follow the round", "Head burst: part of the head goes",
                "Head burst: size of the piece (m)", "Head burst: hanging scalp flaps", "Head burst: short spurts", "Head burst: helmet flies off",
                "Head burst: head snaps back", "Whole head explodes: body thrown back (m/s)", "Solid head");
            Put("15. Gore: limbs", "Limbs come off", "Limb cuts: split modded clothing and gear too", "Torn stumps", "Limb comes off after (shots on one spot)", "Limb spot size (m)",
                "Big rounds can take a limb from (punch)", "Big round takes a limb (chance)", "Limb comes off after (hits on it)",
                "Limb comes off (chance once hit enough)", "Limb insides (cut mode)", "Limb wounds open (cut mode)", "Limb wound opens from (strength)",
                "Limb wound hits in one place", "Limb wound size", "Gashes per limb", "Dismemberment ease", "Arms: ease", "Legs: ease",
                "Killing shot takes the limb (chance)", "Limbs come off only once cut open", "Limb off: flung back first", "Limb off: fling time (s)", "Cut limbs use physics",
                "Cut limbs keep physics (seconds)");
            Put("16. Gore: explosions", "Explosions tear limbs off", "Explosion: limb torn off (chance)", "Explosion: big ribcage opening chance", "Explosion: belly blowout with hanging guts chance", "Mega .50 / .338 killshots", "Mega .50 / .338 killshots: from (J)", "Mega .50 / .338 killshots: chance", "Mega .50 / .338 killshots: hanging guts chance (belly)", "Explosion: head blown open chance", "Explosion: limbs torn off at most",
                "Explosion: pieces out at most (share of the body)", "Explosion: cut in half (experimental)", "Cut in half: hanging guts",
                "Explosion: cut in half keeps both halves ragdolls", "Explosion: upper body blast", "Explosion: upper body blast within (m)",
                "Explosion: upper body blast chance", "Explosion: cut in half chance", "Cut in half: split modded clothing and gear too", "Explosion: cut in half chance on a direct hit",
                "Explosion: cut in half within (m)", "Explosion: Atsukos Weapons power", "Explosion gore: big cuts per frame (ms)", "Explosions tear dead bodies further", "Explosions open the chest (cut mode)",
                "Explosion opening chance", "Explosion opening size", "Explosion openings throw pieces", "Explosion pieces amount",
                "Explosion throws limbs (speed)");
            Put("17. Gore: pieces", "Pieces at most", "Pieces last (s)", "Pieces: simple physics", "Solid head: hidden outer shell (m)", "Skull size", "Skull height (m)",
                "Skull forward (m)", "Ribcage bloodiness", "Rib blood: see-through", "Organ bloodiness", "Organ blood: see-through", "Inside meat size", "Ribcage size", "Ribcage height (share)", "Ribcage forward (m)");
            Put("18. Ragdolls", "Own ragdoll physics", "Euphoria Style Physics support", "Body stays loose (seconds)", "Shot push", "Killing shot push", "Turn off HollywoodFX body push", "Explosion push",
                "Settle energy", "Most moving bodies at once");
            Put("19. Performance", "Distance", "Longer distance in scopes", "Distance in scopes", "Scope distance kept (s)", "Simulated distant blood", "Light mode distance (m)", "Warm up shaders while loading", "Body paints per frame", "Spray: work per frame (ms)", "Body paint: work per frame (ms)",
                "Off-screen bodies update slowly", "Corpse shadows up to (m)", "Hide small gear on corpses beyond (m)", "Small gear size (m)",
                "Hide dead bodies behind walls", "Hide behind walls: not closer than (m)", "Hide behind walls: look ahead (s)",
                "Hide behind walls: hide after (s)", "Hide behind walls: peek reach (m)", "Bodies behind walls count as out of view",
                "Dead bodies out of view keep trickling", "Off-screen angle (degrees)", "Stains kept", "Blood layers on one spot", "Soaked spots: new blood erases older layers (old way)", "Slim decal boxes", "Slim decal boxes: least depth (m)", "Tight splat boxes", "Performance check: run now", "Merge the insides of still bodies", "Merge stumps and cut faces of still bodies", "Gore pieces cast shadows", "Bodies with holes cast shadows", "Freeze still bodies", "Freeze still bodies: most bodies", "Leftover stains kept", "Leftover stains: share of small drops", "Body blood resolution",
                "Explosion gore: work per frame (ms)", "Cut gear in the next frames", "Cut gear on a background thread",
                "Cut skin on a background thread", "Prepare bodies nearer than (m)", "Read body meshes ahead", "Keep cut mesh data",
                "Spray: trace drops on worker threads");
            Put("20. Tests and debug", "Test: splatter where you look", "Test: shape chart where you look", "Test: runs where you look",
                "Test: pool where you look", "Debug: magenta boxes", "Log a summary every 30 seconds", "Test: hole where you look",
                "Test: cut limb where you look", "Test delay (s)", "Hole size (m)", "Hole depth (share of its size)", "Laser aim (off hand)",
                "Laser trigger does", "Settings copied from the old files", "Test: own body shader (look check)", "Test: shader holes instead of cuts", "Shader holes: heads too", "Shots inside a shader hole grow it", "Join shader holes that touch", "Keep wound paint out of shader holes");
            Put("23. New features, to test", "Blood and gore from bot shots", "Bot shots: at once within (m)", "Bot shots: longest wait (s)", "Blood flows on over objects", "Flowing blood: how far it runs", "Flowing blood: runs join within (cm)",
                "Pools spill over edges", "Spilling pools: how much goes over", "Spilling pools: speed", "Spilling pools: strand width", "Spilling pools: falling lines");
            Put("21. Special requests", "Directional floor splats only from the killing blow");
            Put("22. Hit designer (test)", "Hit designer key (test room)", "Test range: new menu", "Test range left click does", "Test range button in the main menu", "Test range weapon key", "Test range clean up key", "Test range new dummy key", "Test range random scav key", "Test range dummies wear different clothes", "Test range next hit kills key", "Test range clean up by itself after (s)", "Test range weapon out on arrival", "Test range dummy wears only clothes", "Test range lines dummy", "Test range: automatic head blowout test", "Test range line colours", "Test range wall behind the dummies (m)", "Test range dummies apart (m)", "Test range hallway width (m)", "Test range wall between the dummies", "Test range wall behind which dummy", "Test range: room", "Test range: walls", "Test range: floor", "Test range: ceiling", "Test range: bullet impacts on the room", "Test range wall closer key", "Test range left dummy dies from hits", "Test range right dummy dies from hits", "Flight paths (made in the flight path editor)", "Test range path drawing key", "Test range dummy turn (degrees)", "Test range turn dummy left key", "Test range turn dummy right key", "Test shot from the side (degrees)", "Test shot from above (degrees)", "Test shot distance (m)", "Test range: simulated distance (m)", "Test range wall further key", "Test range marks in the world", "Test range left click fires a test", "Test range right click opens the hit designer", "Test range: big hit designer hint", "Test range explosive", "Test range picture shows your whole body", "Hit designer picture: pictures per second", "Hit designer: tools for mod makers", "Test range: light every corner", "Test range clean up by itself", "Calibre multipliers (made in the hit designer)", "Calibre own settings (made in the hit designer)", "Impact builder impacts (made in the hit designer)", "Test range memory clean-up past (GB)", "Hit designer window opacity", "Setting ranges stretched (x)");
        }

        static readonly Dictionary<string, string> prev = new Dictionary<string, string>
        {
            ["19. Performance\nLight mode distance (m)"] = "1. General",
            ["13a. Gore: voxel wounds and realistic holes\nCut only: no painted layer wounds"] = "12. Gore: general",
            ["13a. Gore: voxel wounds and realistic holes\nSmall holes: tight dark look"] = "13. Gore: chest and belly",
            ["13a. Gore: voxel wounds and realistic holes\nExperimental: wounds painted on the skin"] = "13. Gore: chest and belly",
            ["13a. Gore: voxel wounds and realistic holes\nExperimental: voxel wounds"] = "13. Gore: chest and belly",
            ["13a. Gore: voxel wounds and realistic holes\nExperimental: voxel size (cm)"] = "13. Gore: chest and belly",
            ["13a. Gore: voxel wounds and realistic holes\nExperimental: voxel wounds: shots never widen a hole"] = "13. Gore: chest and belly",
            ["13a. Gore: voxel wounds and realistic holes\nRealistic holes: wound and tear pictures"] = "13. Gore: chest and belly",
            ["13a. Gore: voxel wounds and realistic holes\nRealistic holes: depth inside small holes"] = "13. Gore: chest and belly",
        };

        static readonly HashSet<string> warned = new HashSet<string>();
        internal static string S(string oldSection, string key)
        {
            if (!byOldAndKey.TryGetValue(oldSection + "\n" + key, out var sec) && !byKey.TryGetValue(key, out sec))
            {
                if (warned.Add(key)) Plugin.Log?.LogWarning($"[Blood & Gore] F12 layout: no place for [{oldSection}] {key}, left there");
                return oldSection;
            }
            if (sec != oldSection) old[sec + "\n" + key] = oldSection;
            return sec;
        }

        internal static string OldSection(ConfigDefinition d) => old.TryGetValue(d.Section + "\n" + d.Key, out var o) ? o : null;
        internal static string PrevSection(ConfigDefinition d) => prev.TryGetValue(d.Section + "\n" + d.Key, out var p) ? p : null;

        internal static void Move(ConfigFile cfg)
        {
            try
            {
                if (old.Count == 0 && prev.Count == 0) return;
                var prop = typeof(ConfigFile).GetProperty("OrphanedEntries", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                if (!(prop?.GetValue(cfg, null) is Dictionary<ConfigDefinition, string> orphans) || orphans.Count == 0) return;
                int n = 0;
                bool save = cfg.SaveOnConfigSet; cfg.SaveOnConfigSet = false;
                try
                {
                    foreach (var kv in new List<KeyValuePair<ConfigDefinition, ConfigEntryBase>>(cfg))
                    {
                        var o = OldSection(kv.Key);
                        string v = null; ConfigDefinition od = null;
                        if (o != null) { od = new ConfigDefinition(o, kv.Key.Key); if (!orphans.TryGetValue(od, out v)) v = null; }
                        if (v == null && prev.TryGetValue(kv.Key.Section + "\n" + kv.Key.Key, out var p1)) { od = new ConfigDefinition(p1, kv.Key.Key); if (!orphans.TryGetValue(od, out v)) v = null; }
                        if (v == null) continue;
                        try { kv.Value.SetSerializedValue(v); n++; } catch { }
                        orphans.Remove(od);
                    }
                }
                finally { cfg.SaveOnConfigSet = save; }
                if (n > 0) { cfg.Save(); Plugin.Log.LogInfo($"[Blood & Gore] F12 layout: {n} of your settings moved to their new sections"); }
            }
            catch (Exception e) { Plugin.Log.LogWarning("[Blood & Gore] F12 layout move: " + e.Message); }
        }
    }
}
