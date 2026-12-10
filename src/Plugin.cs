using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using DeferredDecals;
using EFT;
using EFT.Ballistics;
using HarmonyLib;
using Systems.Effects;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    // Blood that lasts and moves, on top of HollywoodFX / Visceral Combat (they make the spray in the air; this makes what it leaves):
    //  - wounds painted into the body's own blood layer (the game's TextureDecalsPainter, the "_Decal" body shaders), entry + exit,
    //    that keep bleeding: trickles run down the body, step by step over its colliders
    //  - pools that grow under the dead, drip trails under the bleeding
    //  - exit spray: drops fly behind a through-and-through hit and land as stains stretched by how they hit
    //  - runs down walls under big stains, drips from ceilings
    // World blood uses the game's own deferred decal material (vanilla or HollywoodFX's) with this mod's own shapes, drawn by the
    // game's DeferredDecalRenderer, so it shows in both eyes like any game decal. No shaders of its own.
    [BepInPlugin("atsuko.bloodandgore", "AtsukoK-BloodAndGore", "1.0.68")]   // SPT Forge rule: name = ForgeUser-ModName
    public class Plugin : BaseUnityPlugin
    {
        internal static ManualLogSource Log;
        internal static BepInEx.Configuration.ConfigFile Cfg;   // 1.0.0: shared with the Gore part
        internal static AssetBundle Bundle;                     // 1.0.0: the one bundle, shared with the Gore part
        internal static ConfigEntry<float> BoxDepth;
        internal static ConfigEntry<bool> OffScreenSlow, CurvedRuns, ShaderRuns, TestRuns, TestPool, WetWounds, DebugBoxes;
        internal static ConfigEntry<bool> SmoothStreams, WoundsByEnergy, Gushes, Ooze, HeadWounds, BlastWounds, VisibleDrops, Mist, EdgeDrips, FleshWounds, HitPools, Enabled, Wounds, Trickles, Pools, Spray, Runs, Drips, DripsSelf, FloorImpacts, OwnShapes, Report, ExitAlways, Behind, PoolsFollow, UseVC, UseVCJet, Arterial, TestNow, TestShapes, GameWall, StreakTurn, HfxPictures, Squibs, OwnStamps, MediumSplats, FlipStamps, MistClouds, SpreadingSplats, Splashes, EdgeRuns, DarkenGameBlood, ReplaceGameBlood, LightMode, SizeByPower, HeadPourNeck, BloodDries;
        internal static ConfigEntry<float> PaintFrameMs, SprayFrameMs, OffScreenAngle, BlastWallBlood, GushTime, OozeTime, BlastAmount, DropSize, SquirtChance, WoundSize, PoolSize, PoolTime, SprayAmount, SprayReach, RunLength, BleedTime, MaxDistance, SpatterSize, Brightness, FlowSpeed, ArterialPower, ArterialChance, AroundAmount, FleshAmount, SquibSize, MistSize, MistBrightness, SplashSize, HeadFountain, HeadSpray, UnderSplat, LowerWall, DripChance, FloorSplatSize, OpenFloorSplats, HeadFloorSplat, HeadBigSplats, BlastSplats, WallRunSpeed, LightFar, MinPunch, AllSize, SpatterShrink, AngledSize, SpurtSpeed, SpurtTime, FleshAmbient;
        internal static ConfigEntry<bool> RoundVariety, SplashPools, OffViewTrickles, BehindWalls;
        internal static ConfigEntry<float> CorpseShadowFar, SmallGearFar, SmallGearSize;
        internal static ConfigEntry<float> RoundAt, SlantAt;
        internal static ConfigEntry<float> Strands;
        internal static ConfigEntry<int> BodyResolution, StampsPerFrame, MaxStains;

        private void Awake()
        {
            Log = Logger;
            Cfg = Config;
            // 1.0.33: the Fika headless host has no screen: only the gore sync relay and the helmet shoot-off
            if (Atsuko.Gore.GoreSync.Headless)
            {
                try { Atsuko.Gore.Plugin.HeadlessInit(); } catch (Exception e) { Log.LogError("[Blood & Gore] headless init: " + e); }
                return;
            }
            const string G = "Blood 1. General", B = "Blood 2. Bodies", W = "Blood 3. World", P = "Blood 4. Performance";
            Enabled = Config.Bind(G, "Enabled", true, "Everything this mod adds. Can be switched in a raid.");
            OwnShapes = Config.Bind(G, "Own blood shapes", true, "On: pools, runs, stains and wounds use this mod's own shapes (coloured like the game's blood). Off: the game's (or HollywoodFX's) blood pictures stretched to fit. Switch it if the blood looks wrong.");
            Brightness = Config.Bind(G, "Blood brightness", 1f, new ConfigDescription("Colour of this mod's own blood (1 = a deep red). Next raid.", new AcceptableValueRange<float>(0.4f, 2f)));
            AllSize = Config.Bind(G, "Blood size (everything)", 1f, new ConfigDescription("0.14.28 (user): one size for all the blood on top of every other size setting: splats, drops, pools, runs, wet wounds, mist, wound bursts, splash crowns, drops in the air. Live: new blood takes it at once, blood already there keeps its size. (Flesh wound holes keep their own Wound size.)", new AcceptableValueRange<float>(0.3f, 2.5f)));
            SizeByPower = Config.Bind(G, "Splat size follows the round power", true, "0.14.28 (user: a .50 AE made huge splats): spray, drops and the splats behind a hit grow with the round power where it hit (a 5.45 as before, 7.62x54R about the same, .338 a bit bigger; pistols count as the weakest round setting), not with the bullet width. Off: by width as before (9x19 1.65x, .45 ACP 2.1x, .50 AE 2.24x the drops of a 5.45). Live.");
            MinPunch = Config.Bind(G, "Weakest round counts as", 1f, new ConfigDescription("0.14.17 (user): how hard the weakest rounds hit, next to a 5.45 rifle round (1). Weaker rounds (pistols) count as this: wound size, exit wounds, spray and splats like a rifle round; stronger rounds still go up from there. 0.4 = as 0.12.7-0.14.16 (9x19 about 0.7).", new AcceptableValueRange<float>(0.4f, 1.5f)));
            LightMode = Config.Bind(G, "Light mode", false, "0.14.16: less work on the main thread, nearly the same look: fewer drops traced per frame (big bursts spread over a few more frames: marks land a few hundredths of a second later), coarser drop flights (about 40 percent fewer raycasts: a drop may now and then miss a very thin thing such as a wire), and blood farther than Light mode distance gets no small runs, splash crowns, edge drips or body trickles, and half the spray drops. The 30 s log line shows the time by part either way.");
            LightFar = Config.Bind(G, "Light mode distance (m)", 40f, new ConfigDescription("0.14.16: in Light mode, blood farther than this from you is kept simple.", new AcceptableValueRange<float>(10f, 150f)));
            FlowSpeed = Config.Bind(G, "Flow speed", 1f, new ConfigDescription("How fast blood runs: trickles on bodies, runs down walls, pools spreading.", new AcceptableValueRange<float>(0.3f, 3f)));
            UseVC = Config.Bind(G, "Visceral Combat hit sprays", false, "With Visceral Combat installed: its new hit blood (the light / heavy bleed sprays and squirts it plays on hits) out of the far side of every hit, corpses too; its drops leave blood where they land. Its old oversized volumetric splashes are not used.");
            UseVCJet = Config.Bind(G, "Visceral Combat arterial jet", false, "With Visceral Combat installed: its squirt effect shows arterial jets in the air (the blood they leave is this mod's either way).");
            TestNow = Config.Bind(G, "Test: splatter where you look", false, "Switch on in a raid: one hit's blood flies at the wall / floor you look at (from 0.6 m in front of it). Switches itself off.");
            TestNow.SettingChanged += (_, __) => { if (TestNow.Value) { TestNow.Value = false; Blood.Test(); } };
            TestShapes = Config.Bind(G, "Test: shape chart where you look", false, "Switch on in a raid while looking at a wall 1-3 m away: puts a chart of this mod's long blood shapes on it (top row: 4 run pieces, round to 8:1 tall; bottom row: 5 blades, round to 16:1). Take a screenshot - it shows how the game draws them. Switches itself off.");
            TestShapes.SettingChanged += (_, __) => { if (TestShapes.Value) { TestShapes.Value = false; Blood.TestChart(); } };
            TestRuns = Config.Bind(G, "Test: runs where you look", false, "Switch on in a raid while looking at a wall 1-3 m away: 6 runs of different widths start there and grow down. Switches itself off.");
            TestRuns.SettingChanged += (_, __) => { if (TestRuns.Value) { TestRuns.Value = false; Blood.TestRuns(); } };
            TestPool = Config.Bind(G, "Test: pool where you look", false, "Switch on in a raid while looking at the floor 1-4 m away: a body-sized pool starts growing there, with drops and slashes round it. Switches itself off.");
            TestPool.SettingChanged += (_, __) => { if (TestPool.Value) { TestPool.Value = false; Blood.TestPool(); } };
            DebugBoxes = Config.Bind(G, "Debug: magenta boxes", false, "Draws every blood shape of this mod's own shaders (pools, drops, runs, wounds) as a solid magenta box: shows whether they are drawn at all. Switch off again after looking.");
            DebugBoxes.SettingChanged += (_, __) => Shader.SetGlobalFloat("_BloodFlowDebug", DebugBoxes.Value ? 1f : 0f);
            Shader.SetGlobalFloat("_BloodFlowDebug", DebugBoxes.Value ? 1f : 0f);
            Report = Config.Bind(G, "Log a summary every 30 seconds", true, "One line in the BepInEx log when anything happened: wounds, trickles, pools, stains, time used.");

            Wounds = Config.Bind(B, "Wounds on bodies", true, "Entry and exit wounds painted on the body and clothes, which keep bleeding.");
            WetWounds = Config.Bind(B, "Wet wounds (own shader)", true, "On: each wound is drawn by this mod's own shader on top of the body: a dark torn hole (an exit is bigger and ragged), blood soaking out into the cloth while it bleeds, and glossy trickles running down that dry later. Off: the old painted stains only. Next raid.");
            FleshWounds = Config.Bind(B, "Layered flesh wounds", true, "Dead Island 2 style: hits open the body in layers drawn on it (soaked cloth, torn skin, muscle, then ribs / gut / bone), wider and deeper with every hit in the same place. Nothing is cut out, so nothing is see-through. Next raid.");
            FleshAmount = Config.Bind(B, "Layered flesh wounds: how fast they open", 1f, new ConfigDescription("Higher = each hit opens the flesh wider and deeper.", new AcceptableValueRange<float>(0.4f, 2.5f)));
            WoundSize = Config.Bind(B, "Wound size", 1f, new ConfigDescription("", new AcceptableValueRange<float>(0.4f, 2.5f)));
            Trickles = Config.Bind(B, "Blood runs down bodies", true, "Blood trickles from bleeding wounds down the body, then drips to the ground.");
            ExitAlways = Config.Bind(B, "Exit on every hit", true, "Every hit that is not stopped by armour goes through: an exit wound and blood behind the body, also on ragdolls. Off: only strong rounds go through, sometimes.");
            WoundsByEnergy = Config.Bind(B, "Wounds follow the round energy", true, "Wound size and depth, and how big the exit wound is, follow the bullet's energy where it hit (a 5.45 rifle round stays as before; pistols smaller, full rifle rounds bigger, .338 / slugs blow out big exits). Off: calibre x speed as before.");
            Arterial = Config.Bind(B, "Arterial sprays", true, "A hit on the neck, a thigh, an upper arm (or now and then the upper chest) can open an artery: it throws a jet with every heartbeat, fading out after death.");
            ArterialChance = Config.Bind(B, "Arterial chance", 1f, new ConfigDescription("x the chance per body part (neck 75%, thigh 35%, upper arm 25%, upper chest 12%).", new AcceptableValueRange<float>(0f, 3f)));
            ArterialPower = Config.Bind(B, "Arterial power", 1f, new ConfigDescription("How far the jets reach.", new AcceptableValueRange<float>(0.3f, 2.5f)));
            Gushes = Config.Bind(B, "Gushes", true, "A head blown open (Atsuko's Gore) or a limb / head taken off (Visceral Combat) pumps a stream of blood that swings with the body and pools where it lands.");
            GushTime = Config.Bind(B, "Gush length (s)", 6f, new ConfigDescription("", new AcceptableValueRange<float>(2f, 15f)));
            SmoothStreams = Config.Bind(B, "Smooth liquid streams", true, "Gushes, spurts and the slow pour are drawn as one smooth wet tube that ripples, necks and breaks into drops (0.13). Off: the old chain of stretched drops.");
            Ooze = Config.Bind(B, "Slow pour after a gush", true, "Once the body lies still near the floor, the wound pours a thick slow strand of blood down to the floor (like molten chocolate), with a pool growing under it.");
            OozeTime = Config.Bind(B, "Slow pour length (s)", 30f, new ConfigDescription("", new AcceptableValueRange<float>(5f, 90f)));
            HeadWounds = Config.Bind(B, "Head wounds in layers", true, "Head hits get layered wounds like the body: torn scalp, then skull, then brain through the broken bone (never see-through). Turn off only if Atsuko's Gore is set back to its solid head.");
            BlastWounds = Config.Bind(B, "Explosion kills tear bodies open", true, "A body killed by a grenade, mine or shell gets big deep wounds in the belly / groin on the side facing the blast, and torn arms and legs.");
            BlastAmount = Config.Bind(B, "Explosion wounds amount", 1f, new ConfigDescription("How many places an explosion kill tears open (1 = belly / groin always, limbs often).", new AcceptableValueRange<float>(0.3f, 1.5f)));
            BlastWallBlood = Config.Bind(B, "Explosion: wall blood all round", 1f, new ConfigDescription("1.0.39 (user): an explosion kill throws unseen fast drops four ways round the body; where they land (walls close by: big, sometimes running down; far floor: smaller) they leave high-velocity splashes. Tight hallways get covered. Size; 0 = off.", new AcceptableValueRange<float>(0f, 2f)));
            BlastSplats = Config.Bind(B, "Explosion blood splats", 1f, new ConfigDescription("0.14.27: an explosion kill leaves big burst splats (rays thrown every way): a wide one on the floor under the body and more on the floor and walls on the far side from the blast. Size x this; 0 = off.", new AcceptableValueRange<float>(0f, 2f)));
            SquirtChance = Config.Bind(B, "Wound squirts", 0.5f, new ConfigDescription("The chance a hit on the living (or just killed) makes the wound squirt a few short pulses of blood (an artery is the strong, long version).", new AcceptableValueRange<float>(0f, 1f)));
            BleedTime = Config.Bind(B, "Bleeding time", 1f, new ConfigDescription("How long wounds keep bleeding (x).", new AcceptableValueRange<float>(0.25f, 4f)));
            BodyResolution = Config.Bind(B, "Body blood resolution", 1024, new ConfigDescription("Pixels of each body part's blood layer. Vanilla 256, HollywoodFX 1024. Next raid.", new AcceptableValueList<int>(256, 512, 1024, 2048)));

            VisibleDrops = Config.Bind(W, "Drops seen in the air", true, "The drops of every spray, squirt, jet and drip are drawn while they fly (small wet red drops, stretched by their speed), not only where they land.");
            DropSize = Config.Bind(W, "Drops seen in the air: size", 1f, new ConfigDescription("", new AcceptableValueRange<float>(0.3f, 3f)));
            Mist = Config.Bind(W, "Mist at hits", true, "A puff of fine blood mist out of every hit and exit (seen for a fraction of a second).");
            EdgeDrips = Config.Bind(W, "Drips off edges", true, "Blood that lands near the edge of a table, ledge, sill or step drips off it, drop by drop, onto the floor below (a small pool forms). Runs that reach the bottom of a wall drip too.");
            Pools = Config.Bind(W, "Pools under bodies", true, "A pool grows under the dead from their wounds.");
            HitPools = Config.Bind(W, "New pool for new hits on the dead", true, "A dead body shot again bleeds a new (smaller) pool on the floor under the new wound (not right beside an earlier one; a few per body).");
            AroundAmount = Config.Bind(W, "All-round drops", 1f, new ConfigDescription("Every hit also throws a few small drops in all directions (they land as small dots and slashes all round the body). 0 = none.", new AcceptableValueRange<float>(0f, 3f)));
            PoolSize = Config.Bind(W, "Pool size", 1f, new ConfigDescription("", new AcceptableValueRange<float>(0.3f, 2.5f)));
            PoolTime = Config.Bind(W, "Pool growth seconds", 20f, new ConfigDescription("How long a pool takes to reach its full size.", new AcceptableValueRange<float>(5f, 300f)));
            PoolsFollow = Config.Bind(W, "Pools follow dragged bodies", true, "A dead body that is moved (also slowly: dragged, pushed) leaves drag marks on the ground, wide and dark out of its pool and thinning over a few metres, kept going while it still bleeds; its pool stops growing and a new one grows where it comes to rest.");
            Behind = Config.Bind(W, "Blood behind hits", true, "A dense spatter where the blood behind a hit lands: wall, floor or ceiling, also behind ragdolls. Spatters on walls run down.");
            SpatterSize = Config.Bind(W, "Spatter size", 1f, new ConfigDescription("", new AcceptableValueRange<float>(0.3f, 2.5f)));
            SpatterShrink = Config.Bind(W, "Spatter shrinks with distance", 1f, new ConfigDescription("0.14.30: splats behind hits get smaller the farther the blood flew (full size at 0.3 m, 0.4x by 2.8 m). 0 = as before 0.14.30 (they grew up to 1.5 m, so walls 1.5-2 m behind got the biggest).", new AcceptableValueRange<float>(0f, 1f)));
            AngledSize = Config.Bind(W, "Angled drop size", 1.3f, new ConfigDescription("0.14.33: size of the angled drop pictures (drops of 1 cm and more landing at an angle, heavy drop with its tail) next to the round ones. 1 = as before.", new AcceptableValueRange<float>(0.5f, 2.5f)));
            Strands = Config.Bind(W, "Strands between drops", 0f, new ConfigDescription("0.14.41: drops thrown together (a head blowout, an exit spray) that land near each other get joined by thin wet strands, like the ropes of a real splash. 0 = off, 2 = about twice as many.", new AcceptableValueRange<float>(0f, 2f)));
            SplashPools = Config.Bind(W, "Heavy drops land as small pools", true, "0.14.41: the heavy drops of a head blowout land on the floor as small pools that spread out fast with a few arms and run together, and the small drops landing in them are taken in (fewer separate splats round a body). Off = impact pictures as before.");
            RoundAt = Config.Bind(W, "Drop lands round only when this square on", 0.93f, new ConfigDescription("1.0.4: how square a drop must hit a surface to leave a round splat (1 = dead on, 0.82 = within 35 degrees, the old value). Anything more slanted leaves a directional splat with its tail along the flight. Higher = more directional splats.", new AcceptableValueRange<float>(0.5f, 0.99f)));
            SlantAt = Config.Bind(W, "Spatter turns directional below this squareness", 0.85f, new ConfigDescription("1.0.4: a spatter cluster hitting more slanted than this (1 = dead on) uses the directional spray pictures instead of round drop clusters. 0 = never.", new AcceptableValueRange<float>(0f, 0.99f)));
            RoundVariety = Config.Bind(W, "Varied turn and size for floor splats", true, "0.14.41: round drop splats get any turn, floor impacts (heavy splats with spines) are turned up to 35 degrees off the way they flew, and both get a wider spread of sizes, so the floor round a body looks less repetitive. Off = old look.");
            FleshAmbient = Config.Bind(W, "Flesh wound ambient light", 1f, new ConfigDescription("0.14.41: how much of the scene ambient light (light probes) a flesh wound on a body gets. The wound now covers the light under it, so the face or cloth below no longer shows through. 0 = a plain grey ambient instead of the scene light.", new AcceptableValueRange<float>(0f, 3f)));
            SpurtSpeed = Config.Bind(W, "Head burst spurt speed", 1.8f, new ConfigDescription("0.14.36: how fast the short extra spurts out of a bursting head (Atsuko's Gore) are thrown, next to an arterial jet. Higher = a faster, harder flick (and the drops land farther).", new AcceptableValueRange<float>(0.2f, 4f)));
            SpurtTime = Config.Bind(W, "Head burst spurt length", 0.25f, new ConfigDescription("0.14.36: how long each of those spurts pumps (x the time Gore asks for, 0.3-0.7 s). 0.25 = a quick 0.08-0.18 s flick.", new AcceptableValueRange<float>(0.1f, 2f)));
            Spray = Config.Bind(W, "Exit spray", true, "Drops fly out behind a through-and-through hit and land as stains (stretched when they hit at an angle).");
            SprayAmount = Config.Bind(W, "Spray amount", 1f, new ConfigDescription("", new AcceptableValueRange<float>(0.2f, 3f)));
            SprayReach = Config.Bind(W, "Spray reach", 1f, new ConfigDescription("", new AcceptableValueRange<float>(0.3f, 2.5f)));
            BoxDepth = Config.Bind(W, "Decal depth (m)", 0.2f, new ConfigDescription("How far in front of / behind the surface each blood decal reaches (half). Too small and walls whose bullet collider is off the drawn wall show nothing; too big and blood bends round corners. The game uses 0.5.", new AcceptableValueRange<float>(0.03f, 0.6f)));
            HfxPictures = Config.Bind(W, "HollywoodFX pictures for stains and spatter", true, "With HollywoodFX installed: stains and spatter behind hits use HollywoodFX's blood pictures (the game's wall / drip blood it replaces). Drops, runs, blades, pools and smears keep this mod's shapes (they need long pictures). Off: this mod's own pictures everywhere.");
            OwnStamps = Config.Bind(W, "Own splat pictures", true, "0.14.0: the spatter behind hits uses this mod's own splat sheets (large wall splats, medium splats, drop clusters, fine spray) and wins over the HollywoodFX pictures setting above. Off: as before. Next raid.");
            MediumSplats = Config.Bind(W, "Medium splat pictures", false, "No effect since 1.0.5 (its atlas cells now hold the directional wall spray). Was 0.14.31 (user: the medium sheet looks dated): off = what used it gets the newer pictures (spatter 1.6-2.2 m: spray sheet; game wall blood replaced: large sheet; gush marks, gib hits, stream marks: drop impact pictures). On = the medium sheet as before.");
            FlipStamps = Config.Bind(W, "Flip splat tails", false, "Only if the long splats behind hits point back at the body instead of away from it: turns them round.");
            SpreadingSplats = Config.Bind(W, "Splats spread out", true, "0.14.6: splats from the sheets are drawn by this mod's own shader: they run out from where the blood hit over a tenth of a second, land wet and dry slowly, and drops that land leave impact splats (round or teardrop). Off: the game's decal draws them, at once, as in 0.14.5. Next raid.");
            Splashes = Config.Bind(W, "Splash on landing", false, "0.14.6: heavy drops that land on a floor splash: a small crown of blood rises and tears apart, throwing satellite drops; into one of our pools they make a ripple.");
            SplashSize = Config.Bind(W, "Splash size", 1f, new ConfigDescription("", new AcceptableValueRange<float>(0.3f, 2.5f)));
            HeadPourNeck = Config.Bind(W, "Head pour comes out of the neck", true, "1.0.6 (user: the slow pour from a burst head hung in the air): once the body lies still a head wound pours from deep inside the neck, out of its underside. Off = from the head opening as before.");
            HeadFountain = Config.Bind(W, "Head blowout drops round the body", 1f, new ConfigDescription("0.14.7, with Atsuko's Gore 0.8.10: drops thrown up out of a blown head that land on the floor in a ring round the body, more on the far side. 0 = none, 1 = about 25-38 drops.", new AcceptableValueRange<float>(0f, 3f)));
            HeadBigSplats = Config.Bind(W, "Head blowout big floor splats", 1f, new ConfigDescription("0.14.14: heavy drops thrown almost straight up out of a blown head that come down as big splats from the large sheet, round his feet. 0 = none, 1 = 3-5 of them.", new AcceptableValueRange<float>(0f, 3f)));
            UnderSplat = Config.Bind(W, "Big splat under every hit", 1f, new ConfigDescription("0.14.14: one heavy blob from every hit falls from the wound to the floor under him and lands as a splat from the large sheet. Size: 0 = none, 1 = about 16-30 cm across.", new AcceptableValueRange<float>(0f, 2f)));
            FloorImpacts = Config.Bind(W, "Floor impact pictures", true, "0.14.25: big blobs landing on the floor while still moving sideways (under hits, behind hits in the open, the main spatter close behind) use the floor impact pictures: a heavy pool where it hit and spines thrown on the way it went. Off: the radial large splats as before.");
            DripChance = Config.Bind(W, "Wall splats with painted drips", 0.5f, new ConfigDescription("Since 1.0.6 the main wall splat behind a hit never uses them (large or directional splat + own runs instead); only the lower wall spatter. Was 0.14.23: the chance a big wall splat behind a hit is one of the drip pictures (its drips run down at the wall run speed) instead of a splat with runs. The lower wall spatter and blobs hitting a wall always use them. 0 = never (the lower wall spatter then uses the other splats).", new AcceptableValueRange<float>(0f, 1f)));
            LowerWall = Config.Bind(W, "Spatter on the lower wall behind hits", 0f, new ConfigDescription("0.14.22: with a wall close behind a hit, clusters and drops thrown 12-40 degrees below the shot line, so the wall under the exit (down to the floor) gets blood too, not only the height of the wound. More the closer the wall. 0 = none, 1 = 2-4 clusters and 10-18 drops.", new AcceptableValueRange<float>(0f, 2f)));
            FloorSplatSize = Config.Bind(W, "Big floor splat size", 0.8f, new ConfigDescription("0.14.21: size of all the big floor splats (under hits, behind hits in the open, head blowout drops, head on the floor) next to their wall size. 0.8 = a little smaller than on walls, 1 = as 0.14.14-0.14.20.", new AcceptableValueRange<float>(0.3f, 1.5f)));
            OpenFloorSplats = Config.Bind(W, "Big floor splats behind hits in the open", 1f, new ConfigDescription("0.14.19: with no wall close behind a hit, a few heavy blobs drop 0.4-1.5 m behind him and land as big splats from the large sheet (fewer as a wall gets near: then the wall gets the blood). 0 = none, 1 = 2-4 per hit, about 18-48 cm across.", new AcceptableValueRange<float>(0f, 2f)));
            HeadFloorSplat = Config.Bind(W, "Big splat where the head hits the floor", 1f, new ConfigDescription("0.14.14: a body shot in the head: when the head hits the floor as he falls, a big splat from the large sheet there, drops thrown round it. Size: 0 = none, 1 = about 40-65 cm across.", new AcceptableValueRange<float>(0f, 2f)));
            HeadSpray = Config.Bind(W, "Head blowout spray", 1f, new ConfigDescription("0.14.7, with Atsuko's Gore 0.8.10: fast drops out of a blown head in a wide cone round the shot, some sideways and up: blood on near walls, door frames and furniture. 0 = none, 1 = about 18-28 drops.", new AcceptableValueRange<float>(0f, 3f)));
            Squibs = Config.Bind(W, "Wound bursts", true, "0.14.0: a short burst of liquid blood at the wound for half a second (grows, then tears into strands and drops), in place of HollywoodFX's squibs. Big rounds and exits bigger.");
            SquibSize = Config.Bind(W, "Wound burst size", 1f, new ConfigDescription("", new AcceptableValueRange<float>(0.3f, 2.5f)));
            MistClouds = Config.Bind(W, "Blood mist clouds", false, "0.14.2: a red cloud of blood mist hangs in the air for a second or two after a hit (exits and big rounds more), in place of HollywoodFX's red puffs.");
            MistSize = Config.Bind(W, "Blood mist size", 1f, new ConfigDescription("", new AcceptableValueRange<float>(0.3f, 2.5f)));
            MistBrightness = Config.Bind(W, "Blood mist brightness", 1f, new ConfigDescription("Lower if the mist glows in dark places, higher if it looks black in daylight.", new AcceptableValueRange<float>(0.2f, 2f)));
            ReplaceGameBlood = Config.Bind(W, "Replace the game blood", true, "0.14.13: the game puts none of its own blood in the world any more: behind a hit on a living target this mod puts one of its own splats instead (and its wall runs); the game's spots under bleeding players are left out (this mod's drip trails do that). Off: the game's blood as before (darkened, see below).");
            BloodDries = Config.Bind(W, "Blood dries and darkens", true, "1.0.65: on = blood on floors, walls and bodies dries over time: it turns darker and duller, pools get a dark rim and cracks. Off = it all stays fresh red and wet for the whole raid. Takes effect at once.");
            DarkenGameBlood = Config.Bind(W, "Darken the game blood", true, "0.14.12: the game's own wall blood (behind hits on living targets) is drawn pure red; this darkens it to match this mod's blood. Next raid.");
            GameWall = Config.Bind(W, "Game wall blood behind every hit", true, "The game's own wall blood (what a living target leaves on the wall behind it) also behind every hit through a body, corpses and ragdolls too.");
            StreakTurn = Config.Bind(W, "Turn streaks a quarter", false, "Only if runs and blades come out sideways (horizontal runs on walls): turns this mod's long blood pictures by 90 degrees.");
            Runs = Config.Bind(W, "Runs down walls", true, "Big stains on walls run down; stains on ceilings drip onto the floor.");
            EdgeRuns = Config.Bind(W, "Blood runs over edges", true, "0.14.8: blood that reaches the edge of a plank, step or crate also runs down its side face (not only drips off), ending in a small pool below. 0.14.9: where a pool goes over an edge, a sheet of blood over it with drips of different lengths hanging down. Needs Runs down walls.");
            CurvedRuns = Config.Bind(W, "Curved runs", false, "On: a drop that hits a wall moving sideways starts its run that way and bends down (the user found it odd: off by default).");
            ShaderRuns = Config.Bind(W, "Own shaders", true, "On: runs, pools and drops are drawn by this mod's own shaders (Atsuko.BloodFlow.bundle next to the DLL): runs grow down walls with a bead at the tip, pools spread as one wet liquid shape with a glossy rim and dry from the edge, drops land as splats or slashes with tails. Off: the old pictures. Next raid.");
            WallRunSpeed = Config.Bind(W, "Wall run speed", 0.1f, new ConfigDescription("0.14.15: how fast runs go down walls and other steep faces, times Flow speed. 1 = as before (18-45 cm/s), 0.35 = 6-16 cm/s. They still slow down as they run out.", new AcceptableValueRange<float>(0.1f, 1.5f)));
            RunLength = Config.Bind(W, "Run length", 1f, new ConfigDescription("", new AcceptableValueRange<float>(0.3f, 3f)));
            Drips = Config.Bind(W, "Drip trails", true, "The bleeding leave drops on the ground (more and bigger than the game's own).");
            DripsSelf = Config.Bind(W, "Drip trails from yourself", true, "Also under you when you bleed.");

            MaxDistance = Config.Bind(P, "Distance", 60f, new ConfigDescription("Metres. Hits and bodies farther from you get nothing from this mod.", new AcceptableValueRange<float>(15f, 200f)));
            StampsPerFrame = Config.Bind(P, "Body paints per frame", 8, new ConfigDescription("Most blood stamps painted on bodies in one frame (each is a few small GPU draws). The rest wait.", new AcceptableValueRange<int>(1, 12)));
            SprayFrameMs = Config.Bind(P, "Spray: work per frame (ms)", 2f, new ConfigDescription("1.0.52: time per frame for tracing flying drops and landing them (half each). A big burst past it carries on next frame (marks land a frame or a few later). 0 = counts only, as before.", new AcceptableValueRange<float>(0f, 20f)));
            PaintFrameMs = Config.Bind(P, "Body paint: work per frame (ms)", 1.5f, new ConfigDescription("1.0.52: time per frame for painting blood onto bodies; past it the rest wait for the next frame (at least one stamp a frame). Body paints per frame still caps the count. 0 = count only.", new AcceptableValueRange<float>(0f, 20f)));
            OffScreenSlow = Config.Bind(P, "Off-screen bodies update slowly", true, "1.0.52: bodies outside your view (and more than 3 m away) move their wounds 4 times a second instead of every frame, like far bodies. Drips and trickles go on as usual.");
            CorpseShadowFar = Config.Bind(P, "Corpse shadows up to (m)", 15f, new ConfigDescription("1.0.61: dead bodies farther than this cast no shadow (the game draws every corpse into the shadow map, also ones behind you). 0 = leave shadows alone.", new AcceptableValueRange<float>(0f, 200f)));
            SmallGearFar = Config.Bind(P, "Hide small gear on corpses beyond (m)", 25f, new ConfigDescription("1.0.61: on dead bodies farther than this, gear pieces smaller than Small gear size (pouches, attachments, patches) are not drawn; the body, clothes and hands always are. 0 = never hide.", new AcceptableValueRange<float>(0f, 200f)));
            SmallGearSize = Config.Bind(P, "Small gear size (m)", 0.25f, new ConfigDescription("1.0.61: the biggest size (longest side) a corpse gear piece may have to be hidden far away.", new AcceptableValueRange<float>(0.05f, 0.6f)));
            BehindWalls = Config.Bind(P, "Bodies behind walls count as out of view", true, "1.0.60: a body hidden from you by a wall (a few rays from your eye, 3 times a second) is treated like one out of view: its wounds move 4 times a second, it starts no new trickles, and the insides of its holes are not drawn. Walls do not stop the game drawing bodies, so this saves our share of the cost of bodies behind walls.");
            OffViewTrickles = Config.Bind(P, "Dead bodies out of view keep trickling", false, "1.0.58: off = a dead body outside your view (Off-screen angle) starts no new blood trickles down its skin until you look at it again (each trickle step repaints the body). On = as before.");
            OffScreenAngle = Config.Bind(P, "Off-screen angle (degrees)", 70f, new ConfigDescription("1.0.52: how far from where you look (the middle of the view) a body counts as on screen, plus a body-sized margin. Keep it wider than half the headset's view.", new AcceptableValueRange<float>(45f, 120f)));
            MaxStains = Config.Bind(P, "Stains kept", 1000, new ConfigDescription("Per kind (stains, drops). The oldest go first. Next raid.", new AcceptableValueRange<int>(50, 2000)));

            OwnShapes.SettingChanged += (_, __) => World.ApplyShapes();
            HfxPictures.SettingChanged += (_, __) => World.ApplyShapes();
            Brightness.SettingChanged += (_, __) => { Tex.Remake(); World.SetBrightness(); };
            LoadShader();

            var h = harmony = new Harmony("atsuko.bloodflow");
            Patch(h, typeof(EffectsCommutator), nameof(EffectsCommutator.PlayHitEffect), new[] { typeof(Shot), typeof(PlayerHitInfo) }, nameof(Hooks.Hit));
            Patch(h, typeof(EffectsCommutator), nameof(EffectsCommutator.PlayKnifeHitEffect), new[] { typeof(DamageInfo) }, nameof(Hooks.Knife));
            Patch(h, typeof(Effects), "Awake", Type.EmptyTypes, nameof(Hooks.EffectsAwake));
            Patch(h, typeof(DeferredDecalRenderer), nameof(DeferredDecalRenderer.EmitBloodOnEnvironment), new[] { typeof(Vector3), typeof(Vector3) }, nameof(Hooks.EnvBlood));
            // 0.14.13: the game's own world blood replaced (prefixes: skip the game's decal; the postfix above still runs)
            PatchPre(h, typeof(DeferredDecalRenderer), nameof(DeferredDecalRenderer.EmitBloodOnEnvironment), new[] { typeof(Vector3), typeof(Vector3) }, nameof(Hooks.EnvBloodPre));
            PatchPre(h, typeof(DeferredDecalRenderer), nameof(DeferredDecalRenderer.EmitBleeding), new[] { typeof(Vector3), typeof(Vector3) }, nameof(Hooks.BleedPre));
            Log.LogInfo("[BloodFlow] ready");
            // 1.0.0: the Gore part (was its own plugin, Atsuko's Gore): binds its settings into this file, patches, ticks
            try { gameObject.AddComponent<Atsuko.Gore.Plugin>(); }
            catch (Exception e) { Log.LogError("[Blood & Gore] Gore part did not start: " + e); }
            var copied = Config.Bind("Blood 0. About", "Settings copied from the old files", false, "1.0.0: set by the mod once it has copied your settings from the old Atsuko's Blood Flow and Atsuko's Gore files (atsuko.bloodflow.cfg, atsuko.gore.cfg). Switch off and restart to copy them again (overwrites the values here).");
            if (!copied.Value) { Migrate.FromOldFiles(Config); copied.Value = true; Config.Save(); }
            try { Presets.Init(Config); } catch (Exception e) { Log.LogError("[Blood & Gore] presets: " + e); }
        }

        private void LoadShader()
        {
            try
            {
                string path = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Info.Location), "Atsuko.BloodAndGore.bundle");
                if (!System.IO.File.Exists(path)) { Log.LogWarning("[BloodFlow] " + path + " missing: runs use the old pieces, no gore shaders"); return; }
                var bundle = AssetBundle.LoadFromFile(path);
                if (bundle == null) { Log.LogWarning("[BloodFlow] bundle could not be opened: old pieces"); return; }
                Bundle = bundle;
                World.RunShader = Load(bundle, "BloodRun");
                World.PoolShader = Load(bundle, "BloodPool");
                World.SplatShader = Load(bundle, "BloodSplat");
                World.WoundShader = Load(bundle, "BloodWound");
                World.FleshShader = Load(bundle, "BloodFlesh");
                World.CutEdgeShader = Load(bundle, "BloodCutEdge");
                World.SplatAtlas = bundle.LoadAsset<Texture2D>("Assets/Textures/SplatAtlas.png");
                Airborne.DropShader = Load(bundle, "BloodDrop");
                StreamTube.Shader = Load(bundle, "BloodStream");
                Squib.Shader = Load(bundle, "BloodSquib");
                Atsuko.BloodFlow.Mist.Shader = Load(bundle, "BloodMist");
                World.StampAtlas = bundle.LoadAsset<Texture2D>("Assets/Textures/StampAtlas.png");
                World.ImpactAtlas = bundle.LoadAsset<Texture2D>("Assets/Textures/ImpactAtlas.png");
                World.DripAtlas = bundle.LoadAsset<Texture2D>("Assets/Textures/DripAtlas.png");
                World.StampShader = Load(bundle, "BloodStamp");
                Crown.Shader = Load(bundle, "BloodCrown");
                World.GutTex = bundle.LoadAsset<Texture2D>("Assets/Textures/FleshGut.png");
                World.MuscleTex = bundle.LoadAsset<Texture2D>("Assets/Textures/FleshMuscle.png");
                World.RibTex = bundle.LoadAsset<Texture2D>("Assets/Textures/FleshRibs.png");
                World.LungTex = bundle.LoadAsset<Texture2D>("Assets/Textures/FleshLung.png");
                Log.LogInfo($"[BloodFlow] air drops {Airborne.DropShader != null}, smooth streams {StreamTube.Shader != null}, wound bursts {Squib.Shader != null}, mist clouds {Atsuko.BloodFlow.Mist.Shader != null}, splat sheets {World.StampAtlas != null}, impact sheets {World.ImpactAtlas != null}, wall drip sheet {World.DripAtlas != null}, spreading splats {World.StampShader != null}, landing splashes {Crown.Shader != null}; flesh pictures: gut {World.GutTex != null}, muscle {World.MuscleTex != null}, ribs {World.RibTex != null}, lung {World.LungTex != null}");
                Log.LogInfo($"[BloodFlow] shaders: runs {World.RunShader != null}, pools {World.PoolShader != null}, drops {World.SplatShader != null} (outlines {World.SplatAtlas != null}), wounds {World.WoundShader != null}, flesh {World.FleshShader != null}");
            }
            catch (Exception e) { Log.LogError("[BloodFlow] run shader not loaded: " + e.Message); }
        }

        private static Shader Load(AssetBundle b, string name)
        {
            var sh = b.LoadAsset<Shader>("Assets/Shaders/" + name + ".shader");
            if (sh == null || !sh.isSupported) { Log.LogWarning($"[BloodFlow] shader {name} {(sh == null ? "not in the bundle" : "not supported here")}"); return null; }
            return sh;
        }

        private static void PatchPre(Harmony h, Type t, string name, Type[] args, string pre)
        {
            try
            {
                var m = AccessTools.Method(t, name, args);
                if (m == null) { Log.LogError($"[BloodFlow] {t.Name}.{name} not found - that part is off"); return; }
                h.Patch(m, prefix: new HarmonyMethod(typeof(Hooks), pre));
            }
            catch (Exception e) { Log.LogError($"[BloodFlow] patching {t.Name}.{name} failed: {e}"); }
        }

        private static void Patch(Harmony h, Type t, string name, Type[] args, string post)
        {
            try
            {
                var m = AccessTools.Method(t, name, args);
                if (m == null) { Log.LogError($"[BloodFlow] {t.Name}.{name} not found - that part is off"); return; }
                h.Patch(m, postfix: new HarmonyMethod(typeof(Hooks), post));
            }
            catch (Exception e) { Log.LogError($"[BloodFlow] patching {t.Name}.{name} failed: {e}"); }
        }

        static Harmony harmony;
        bool vcTried;

        // Visceral Combat may load after this plugin: its dismemberment is patched a few seconds in
        void PatchVC()
        {
            vcTried = true;
            try
            {
                var t = AccessTools.TypeByName("VisceralCombat.Combined.Patches.KillPatch");
                var m = t != null ? AccessTools.Method(t, "DismemberLimb") : null;
                if (m == null) { Log.LogInfo("[BloodFlow] Visceral Combat dismemberment not found - no gushes from it"); return; }
                harmony.Patch(m, postfix: new HarmonyMethod(typeof(Hooks), nameof(Hooks.VCDismember)));
                Log.LogInfo("[BloodFlow] gushes hooked to Visceral Combat dismemberment");
            }
            catch (Exception e) { Log.LogError("[BloodFlow] Visceral Combat hook: " + e.Message); }
        }

        private void Update()
        {
            if (!vcTried && Time.realtimeSinceStartup > 8f) PatchVC();
            if (!Enabled.Value) return;
            Blood.Tick();
        }
    }

    internal static class Hooks
    {
        // Visceral Combat took a limb / the head off: the stump gushes (from the cut bone's place, out along it, on its parent)
        internal static void VCDismember(Player player, string bone)
        {
            try
            {
                if (player == null || string.IsNullOrEmpty(bone) || player.IsYourPlayer) return;
                Transform cut = null; int best = int.MaxValue;
                foreach (var t in player.Transform.Original.GetComponentsInChildren<Transform>(true))
                {
                    string n = t.name.ToLower();
                    if (!n.Contains(bone.ToLower()) || t.parent == null) continue;
                    int depth = 0; for (var q = t; q != null; q = q.parent) depth++;
                    if (!n.StartsWith("base human")) depth += 1000;
                    if (depth < best) { best = depth; cut = t; }
                }
                if (cut == null) { Plugin.Log.LogInfo($"[BloodFlow] gush: bone '{bone}' not found"); return; }
                var stump = cut.parent;
                Vector3 dir = cut.position - stump.position;
                if (dir.sqrMagnitude < 1e-6f) dir = Vector3.up;
                Gush.Begin(stump, cut.position, dir.normalized, 1f);
            }
            catch (Exception e) { Plugin.Log.LogWarning("[BloodFlow] gush on dismember: " + e.Message); }
        }

        internal static void Hit(Shot info, PlayerHitInfo playerHitInfo)
        {
            if (!Plugin.Enabled.Value) return;
            try { Blood.OnShot(info, playerHitInfo); }
            catch (Exception e) { Blood.Fault("hit", e); }
        }

        internal static void Knife(DamageInfo info)
        {
            if (!Plugin.Enabled.Value) return;
            try { Blood.OnKnife(info); }
            catch (Exception e) { Blood.Fault("knife", e); }
        }

        internal static void EffectsAwake(Effects __instance)
        {
            try
            {
                var p = __instance.TexDecals;
                if (p != null && (int)p._renderTexDimension < Plugin.BodyResolution.Value)
                {
                    p._renderTexDimension = (PowOfTwoDimensions)Plugin.BodyResolution.Value;
                    Plugin.Log.LogInfo($"[BloodFlow] body blood layers: {Plugin.BodyResolution.Value} px");
                }
            }
            catch (Exception e) { Plugin.Log.LogError("[BloodFlow] body resolution not set: " + e.Message); }
        }

        // the game's (and HollywoodFX's) blood on walls behind a hit: big ones on a wall run down
        // 0.14.13 "Replace the game blood": the game's wall blood behind a hit -> one of this mod's sheet splats (the splat's tail a random
        // way round: the call does not say where the shot went); returns false = the game's decal is not made
        internal static bool EnvBloodPre(Vector3 position, Vector3 normal)
        {
            if (!Plugin.Enabled.Value || !Plugin.ReplaceGameBlood.Value) return true;
            try
            {
                if (World.Ready && World.Stamps)
                {
                    World.Axes(normal, UnityEngine.Random.Range(0f, 360f), out _, out var along);
                    bool big = UnityEngine.Random.value < 0.6f;
                    World.Stamp(position, normal, along, (big ? UnityEngine.Random.Range(0.14f, 0.26f) : UnityEngine.Random.Range(0.08f, 0.14f)) * Plugin.SpatterSize.Value, big || !Plugin.MediumSplats.Value ? World.StampLarge : World.StampMedium);
                    GameReplaced++;
                }
            }
            catch (Exception e) { Blood.Fault("wall blood (own)", e); }
            return false;
        }
        // the game's spots under bleeding players: left out (this mod's drip trails)
        internal static bool BleedPre() => !Plugin.Enabled.Value || !Plugin.ReplaceGameBlood.Value;
        internal static int GameReplaced;

        internal static void EnvBlood(Vector3 position, Vector3 normal)
        {
            if (!Plugin.Enabled.Value || !Plugin.Runs.Value) return;
            try { Spray.OnStain(position, normal, UnityEngine.Random.Range(0.06f, 0.12f), 0.7f); }
            catch (Exception e) { Blood.Fault("wall blood", e); }
        }
    }
}
