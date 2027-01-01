using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using KeyboardShortcut = BepInEx.Unity.IL2CPP.Configuration.KeyboardShortcut;
using DeferredDecals;
using EFT;
using EFT.Ballistics;
using HarmonyLib;
using Il2CppSystems.Effects;
using UnityEngine;

namespace Atsuko.BloodFlow
{
    [BepInPlugin("atsuko.bloodandgore", "AtsukoK-BloodAndGore", "5.11.5")]
    public class Plugin : BasePlugin
    {
        internal new static ManualLogSource Log;
        internal static Plugin Instance;
        internal static GameObject Host;
        float sortAt = -1f;

        public override void Load()
        {
            Log = base.Log; Instance = this;
            SPTushonka.Reflection.Il2Cpp.Il2CppInjection.RegisterAll(typeof(Plugin).Assembly, Log);
            Host = new GameObject("Atsuko Blood and Gore"); UnityEngine.Object.DontDestroyOnLoad(Host); Host.hideFlags = HideFlags.HideAndDontSave;
            AwakeBody();
            Host.AddComponent<Runner>();
            FramePhases.Hook();
        }

        public class Runner : MonoBehaviour
        {
            public Runner(IntPtr p) : base(p) { }
            void Start() { Instance.DoStart(); }
            void FixedUpdate() { FramePhases.Fixed(); }
            void Update() { FramePhases.UpdateStart(); Atsuko.Gore.GpuMesh.Frame(); Atsuko.Gore.Steps.Main = System.Environment.CurrentManagedThreadId; Il2CppAsync.Pump(); try { SelfTest.Tick(); } catch { } try { World.CheckViewports(); } catch { } var i = Instance; if (i.sortAt > 0 && Time.realtimeSinceStartup >= i.sortAt) { i.sortAt = -1f; i.SortLater(); } i.DoUpdate(); }
            void OnGUI() { Instance.DoOnGUI(); }
            void LateUpdate() { try { Instance.DoLateUpdate(); } finally { FramePhases.LateEnd(); } }
        }
        internal static ConfigEntry<bool> HeadTestRun, DetailLog;
        internal static ConfigEntry<bool> RangeImpacts;
        internal static ConfigEntry<bool> EntrySquirtOwn, WarmShaders, ScopeOn, SimDistant;
        internal static ConfigEntry<float> ScopeDistance, ScopeKeep;
        internal static bool ForceDetail;
        internal static void Detail(string s) { if (ForceDetail || (DetailLog != null && DetailLog.Value)) Log.LogInfo(s); }
        internal static BepInEx.Configuration.ConfigFile Cfg;
        internal static AssetBundle Bundle;
        internal static ConfigEntry<float> BoxDepth, LeftoverSmall;
        internal static ConfigEntry<int> LeftoverCap;
        internal static ConfigEntry<bool> ShortRuns;
        internal static ConfigEntry<float> OpeningPaintCut;
        internal static ConfigEntry<bool> OffScreenSlow, CurvedRuns, ShaderRuns, TestRuns, TestPool, WetWounds, DebugBoxes, KeepWoundsRoundOpenings;
        internal static ConfigEntry<bool> HeadNoSkull;
        static float headBrainSet = -1f;
        internal static ConfigEntry<bool> RainWash, RainTest, Footprints, DragStreaks;
        internal static ConfigEntry<bool> NewFlow, NewSpill;
        internal static ConfigEntry<string> BotShotMode; internal static ConfigEntry<float> BotShotNear, BotShotWait;
        internal static ConfigEntry<float> FlowFar, FlowJoin, SpillAmount, SpillSpeed, SpillWidth, SpillLines;
        internal static ConfigEntry<bool> DarkFlesh, SmoothStreams, WoundsByEnergy, Gushes, Ooze, HeadWounds, BlastWounds, VisibleDrops, Mist, EdgeDrips, FleshWounds, HitPools, Enabled, Wounds, Trickles, Pools, Spray, Runs, Drips, DripsSelf, FloorImpacts, OwnShapes, Report, ExitAlways, Behind, PoolsFollow, Arterial, TestNow, TestShapes, GameWall, StreakTurn, HfxPictures, HfxDecalsOff, Squibs, OwnStamps, MediumSplats, FlipStamps, MistClouds, SpreadingSplats, Splashes, EdgeRuns, DarkenGameBlood, ReplaceGameBlood, LightMode, SizeByPower, HeadPourNeck, BloodDries, OpenPlumeMist, OpenBigSplat, FeetRose, HeadWallSplat, HeadKeepSize, CollarSoak, HeadSideSplats;
        internal static ConfigEntry<float> DryTime, OldLighter, ExitSpread, DripRate, DripSize, DripSpread;
        internal static ConfigEntry<bool> BatchFlights;
        internal static ConfigEntry<float> DarkFleshAmount, BodyBloodMatch, FleshWidth, PaintFrameMs, SprayFrameMs, OffScreenAngle, BlastWallBlood, GushTime, OozeTime, BlastAmount, DropSize, SquirtChance, WoundSize, PoolSize, PoolTime, SprayAmount, SprayReach, EntrySquirtAmount, EntrySquirtReach, RunLength, BleedTime, MaxDistance, SpatterSize, Brightness, FlowSpeed, ArterialPower, ArterialChance, AroundAmount, FleshAmount, SquibSize, MistSize, MistBrightness, SplashSize, HeadFountain, HeadSpray, UnderSplat, LowerWall, DripChance, FloorSplatSize, OpenFloorSplats, HeadFloorSplat, HeadBigSplats, BlastSplats, WallRunSpeed, LightFar, MinPunch, AllSize, SpatterShrink, SpatterFarSize, SpatterFarAt, BigSplatReach, DropFarSize, OpenPlume, OpenPlumeExits, OpenFan, AngledSize, SpurtSpeed, SpurtTime, FleshAmbient, NeckSoakAmount, HeadWallReach;
        internal static ConfigEntry<bool> KillDirOnly;
        internal static ConfigEntry<KeyboardShortcut> HitDesignerKey;
        internal static ConfigEntry<KeyboardShortcut> RangeWeaponKey, RangeCleanKey, RangeDummyKey, RangeKillKey, RangeScavKey;
        internal static ConfigEntry<string> RangeClickWhat;
        internal static ConfigEntry<bool> RangeMenuButton, RangeWeaponOnArrive, RangeStripDummy, RangeWorldMarks, RangePictureBody, RangeClickFire, RangeEvenLight, RangeRightClick;
        internal static ConfigEntry<float> RangeAutoClean;
        internal static ConfigEntry<bool> RangeAutoCleanOn;
        internal static ConfigEntry<bool> RangeLinesDummy, RangeOwnClothes;
        internal static ConfigEntry<string> RangeLineColours;
        internal static ConfigEntry<float> RangeWallDist;
        internal static ConfigEntry<float> RangeSpacing, RangeHall; internal static ConfigEntry<bool> RangeDivider;
        internal static ConfigEntry<string> RangeWallBehind, RangeExplosive, RangeRoom, RangeWalls, RangeFloor, RangeCeiling;
        internal static ConfigEntry<KeyboardShortcut> RangeWallCloserKey, RangeWallFurtherKey;
        internal static ConfigEntry<float> RangeDummyTurn, ShotSide, ShotAbove, ShotDist;
        internal static ConfigEntry<float> RangeFarDist;
        internal static ConfigEntry<bool> NewMenu;
        internal static ConfigEntry<bool> RangeHint;
        internal static ConfigEntry<KeyboardShortcut> RangeTurnLeftKey, RangeTurnRightKey;
        internal static ConfigEntry<string> FlightPathsCfg;
        internal static ConfigEntry<float> PoolArms, PoolArmLen, PoolArmWidth, PoolVary, SplashArms, RunWidth, RunsPerSplat, RunChance, RunVary, RunMinSize, ExitChance, StreakChance, StreakLen, StreakWidth, DragStrength, DragWidth, DragLength, RainWashMin, RainBodyFloor, RainMin, FootSteps, FootRange, FootSize, CeilDrips, CeilDripSize, CeilDripTime, CeilSize;
        internal static ConfigEntry<string> CalibreCfg;
        internal static ConfigEntry<string> CalibreOwnCfg;
        internal static ConfigEntry<string> DecalPicks;
        internal static ConfigEntry<string> ImpactLib, ImpactUses;
        internal static ConfigEntry<float> CurveVariety, CurveOutward, CurveStraight, RunFork, CurveLen, CurveLenVary;
        internal static ConfigEntry<float> RangeFreeMemGB;
        internal static ConfigEntry<float> DesignerOpacity;
        internal static ConfigEntry<float> ForkMax, ForkAt, ForkAtVary, ForkLen, ForkLenVary, ForkAngle, ForkAngleVary, ForkWidth, SplitContact, SplitStrands, SplitSpread, SplitLen, SplitLenVary, RangeStretch;
        internal static ConfigEntry<bool> SlashHead;
        internal static ConfigEntry<float> SlashUpLen, SlashUpDripLen, SlashBend, SlashUpShare, SlashUpFrom, SlashUpSplit, SlashUpDrip, SlashShare, SlashFrom, SlashLen, SlashWidth, SlashSplit, SlashDrip, SlashFromSource;
        internal static ConfigEntry<KeyboardShortcut> PathDrawKey;
        internal static ConfigEntry<bool> RangeLeftMortal, RangeRightMortal;
        internal static ConfigEntry<bool> RoundVariety,SplashPools, OffViewTrickles, BehindWalls;
        internal static ConfigEntry<float> CorpseShadowFar, SmallGearFar, SmallGearSize;
        internal static ConfigEntry<bool> HideOccluded;
        internal static ConfigEntry<float> HideMinDist, HideLookAhead, HideDelay, HideSideReach;
        internal static ConfigEntry<float> RoundAt, SlantAt, FloorDirectional, FloorAmount;
        internal static ConfigEntry<float> Strands;
        internal static ConfigEntry<int> BodyResolution, StampsPerFrame, MaxStains, CrowdLimit;
        internal static ConfigEntry<bool> CrowdCombine, SlimBoxes, TightStamps, PerfCheckRun;
        internal static ConfigEntry<float> SlimMin;
        internal static ConfigEntry<float> RangePictureFps;
        internal static ConfigEntry<bool> RangeModderTools;

        internal void DoStart() { HfxDecals(); ModFind.Warm(false); if (!Atsuko.Gore.GoreSync.Headless) QuickF12.Make(Config); ConfigOrder.Sort(Config); sortAt = Time.realtimeSinceStartup + 10f; }
        private void SortLater() { ModFind.Warm(true); if (!Atsuko.Gore.GoreSync.Headless) QuickF12.Make(Config); ConfigOrder.Sort(Config); }
        internal static void HfxDecals()
        {
            try
            {
                if (HfxDecalsOff == null || !Atsuko.BloodFlow.Spt5.TryPlugin("com.janky.hollywoodfx", out var info) || info?.Instance == null) return;
                bool on = !(HfxDecalsOff.Value && Enabled.Value);
                var cfg = Atsuko.BloodFlow.Spt5.ConfigOf(info);
                foreach (var key in new[] { "Wound Decals on Bodies", "Blood Splatter on Environment" })
                    if (cfg.TryGetEntry<bool>(new ConfigDefinition("07. Gore Decals", key), out var e) && e.Value != on)
                    {
                        e.Value = on;
                        Log.LogInfo($"[BloodFlow] HollywoodFX \"{key}\" {(on ? "on" : "off")} (from the next raid)");
                    }
            }
            catch (Exception e) { Log.LogWarning("[BloodFlow] HollywoodFX decal setting: " + e.Message); }
        }

        private void AwakeBody()
        {
            DetailLog = Config.Bind("0. Presets", "Detailed log", false, new ConfigDescription(
                "Writes a line to the BepInEx log for every gore and blood event (each hole, cut, gush, blast...). Only needed when reporting a problem: " +
                "it makes the log much longer. Startup lines, warnings, errors and the 30-second summaries are always written.",
                null, new Presets.ConfigurationManagerAttributes { Order = 60 }));
            Cfg = Config;
            if (Atsuko.Gore.GoreSync.Headless)
            {
                try { Atsuko.Gore.Plugin.HeadlessInit(); } catch (Exception e) { Log.LogError("[Blood & Gore] headless init: " + e); }
                return;
            }
            const string G = "Blood 1. General", B = "Blood 2. Bodies", W = "Blood 3. World", P = "Blood 4. Performance";
            Enabled = Config.Bind(Layout.S(G, "Enabled"), "Enabled", true, "Everything this mod adds. Can be switched in a raid.");
            OwnShapes = Config.Bind(Layout.S(G, "Own blood shapes"), "Own blood shapes", true, "On: pools, runs, stains and wounds use this mod's own shapes (coloured like the game's blood). Off: the game's (or HollywoodFX's) blood pictures stretched to fit. Switch it if the blood looks wrong.");
            Brightness = Config.Bind(Layout.S(G, "Blood brightness"), "Blood brightness", 1f, new ConfigDescription("Colour of this mod's own blood (1 = a deep red). Next raid.", new AcceptableValueRange<float>(0.4f, 2f)));
            AllSize = Config.Bind(Layout.S(G, "Blood size (everything)"), "Blood size (everything)", 1f, new ConfigDescription("One size for all the blood on top of every other size setting: splats, drops, pools, runs, wet wounds, mist, wound bursts, splash crowns, drops in the air. Live: new blood takes it at once, blood already there keeps its size. (Flesh wound holes keep their own Wound size.)", new AcceptableValueRange<float>(0.3f, 2.5f)));
            SizeByPower = Config.Bind(Layout.S(G, "Splat size follows the round power"), "Splat size follows the round power", true, "Spray, drops and the splats behind a hit grow with the round power where it hit (a 5.45 as before, 7.62x54R about the same, .338 a bit bigger; pistols count as the weakest round setting), not with the bullet width. Off: by width as before (9x19 1.65x, .45 ACP 2.1x, .50 AE 2.24x the drops of a 5.45). Live.");
            MinPunch = Config.Bind(Layout.S(G, "Weakest round counts as"), "Weakest round counts as", 1f, new ConfigDescription("How hard the weakest rounds hit, next to a 5.45 rifle round (1). Weaker rounds (pistols) count as this: wound size, exit wounds, spray and splats like a rifle round; stronger rounds still go up from there. 0.4 = pistols clearly weaker (9x19 about 0.7).", new AcceptableValueRange<float>(0.4f, 1.5f)));
            LightMode = Config.Bind(Layout.S(G, "Light mode"), "Light mode", false, "Less work on the main thread, nearly the same look: fewer drops traced per frame (big bursts spread over a few more frames: marks land a few hundredths of a second later), coarser drop flights (about 40 percent fewer raycasts: a drop may now and then miss a very thin thing such as a wire), and blood farther than Light mode distance gets no small runs, splash crowns, edge drips or body trickles, and half the spray drops. The 30 s log line shows the time by part either way.");
            LightFar = Config.Bind(Layout.S(G, "Light mode distance (m)"), "Light mode distance (m)", 40f, new ConfigDescription("In Light mode, blood farther than this from you is kept simple.", new AcceptableValueRange<float>(10f, 150f)));
            FlowSpeed = Config.Bind(Layout.S(G, "Flow speed"), "Flow speed", 1f, new ConfigDescription("How fast blood runs: trickles on bodies, runs down walls, pools spreading.", new AcceptableValueRange<float>(0.3f, 3f)));
            TestNow = Config.Bind(Layout.S(G, "Test: splatter where you look"), "Test: splatter where you look", false, "Switch on in a raid: one hit's blood flies at the wall / floor you look at (from 0.6 m in front of it). Switches itself off.");
            TestNow.SettingChanged += (_, __) => { if (TestNow.Value) { TestNow.Value = false; Blood.Test(); } };
            TestShapes = Config.Bind(Layout.S(G, "Test: shape chart where you look"), "Test: shape chart where you look", false, "Switch on in a raid while looking at a wall 1-3 m away: puts a chart of this mod's long blood shapes on it (top row: 4 run pieces, round to 8:1 tall; bottom row: 5 blades, round to 16:1). Take a screenshot - it shows how the game draws them. Switches itself off.");
            TestShapes.SettingChanged += (_, __) => { if (TestShapes.Value) { TestShapes.Value = false; Blood.TestChart(); } };
            TestRuns = Config.Bind(Layout.S(G, "Test: runs where you look"), "Test: runs where you look", false, "Switch on in a raid while looking at a wall 1-3 m away: 6 runs of different widths start there and grow down. Switches itself off.");
            TestRuns.SettingChanged += (_, __) => { if (TestRuns.Value) { TestRuns.Value = false; Blood.TestRuns(); } };
            TestPool = Config.Bind(Layout.S(G, "Test: pool where you look"), "Test: pool where you look", false, "Switch on in a raid while looking at the floor 1-4 m away: a body-sized pool starts growing there, with drops and slashes round it. Switches itself off.");
            TestPool.SettingChanged += (_, __) => { if (TestPool.Value) { TestPool.Value = false; Blood.TestPool(); } };
            DebugBoxes = Config.Bind(Layout.S(G, "Debug: magenta boxes"), "Debug: magenta boxes", false, "Draws every blood shape of this mod's own shaders (pools, drops, runs, wounds) as a solid magenta box: shows whether they are drawn at all. Switch off again after looking.");
            DebugBoxes.SettingChanged += (_, __) => Shader.SetGlobalFloat("_BloodFlowDebug", DebugBoxes.Value ? 1f : 0f);
            Shader.SetGlobalFloat("_BloodFlowDebug", DebugBoxes.Value ? 1f : 0f);
            Report = Config.Bind(Layout.S(G, "Log a summary every 30 seconds"), "Log a summary every 30 seconds", true, "One line in the BepInEx log when anything happened: wounds, trickles, pools, stains, time used.");

            Wounds = Config.Bind(Layout.S(B, "Wounds on bodies"), "Wounds on bodies", true, "Entry and exit wounds painted on the body and clothes, which keep bleeding.");
            KeepWoundsRoundOpenings = Config.Bind(Layout.S(B, "Keep painted wounds round openings"), "Keep painted wounds round openings", true, "When the body is torn open, the painted flesh wounds round it stay (only the part inside the opening is left out, so the ribs and organs show clean). Off = they are cleared.");
            OpeningPaintCut = Config.Bind(Layout.S(B, "Paint left out of a shader hole (share)"), "Paint left out of a shader hole (share)", 0.42f, new ConfigDescription("With shader holes, how much of an opening the painted wounds leave out (for the real ribs and guts inside), as a share of the opening. Higher = cleaner insides but painted damage on the cloth round a small hole goes. 0.8 was the old value (wiped the paint off a ring round the hole).", new AcceptableValueRange<float>(0.1f, 1f)));
            WetWounds = Config.Bind(Layout.S(B, "Wet wounds (own shader)"), "Wet wounds (own shader)", true, "On: each wound is drawn by this mod's own shader on top of the body: a dark torn hole (an exit is bigger and ragged), blood soaking out into the cloth while it bleeds, and glossy trickles running down that dry later. Off: the old painted stains only. Next raid.");
            FleshWounds = Config.Bind(Layout.S(B, "Layered flesh wounds"), "Layered flesh wounds", true, "Dead Island 2 style: hits open the body in layers drawn on it (soaked cloth, torn skin, muscle, then ribs / gut / bone), wider and deeper with every hit in the same place. Nothing is cut out, so nothing is see-through. Next raid.");
            FleshAmount = Config.Bind(Layout.S(B, "Layered flesh wounds: how fast they open"), "Layered flesh wounds: how fast they open", 0.4f, new ConfigDescription("Higher = each hit opens the flesh wider and deeper.", new AcceptableValueRange<float>(0.4f, 2.5f)));
            WoundSize = Config.Bind(Layout.S(B, "Wound size"), "Wound size", 0.6f, new ConfigDescription("How big everything painted on a body for a wound is: entry and exit wounds, the soak round them, the wet wound hole, the dots and trickles from it, the neck soak. Holes and openings (gore) keep their own sizes. Bigger rounds still paint bigger wounds on top of this.", new AcceptableValueRange<float>(0.4f, 2.5f)));
            FleshWidth = Config.Bind(Layout.S(B, "Painted wound width"), "Painted wound width", 1f, new ConfigDescription("How wide the painted layered flesh wounds and the soaked cloth round them are, without changing how soon they are cut open. 1 = as before, 0.6 = clearly smaller. Live.", new AcceptableValueRange<float>(0.3f, 1.2f)));
            FleshWidth.SettingChanged += (_, __) => World.FleshLook();
            BodyBloodMatch = Config.Bind(Layout.S(B, "Blood on bodies: match wall blood"), "Blood on bodies: match wall blood", 1f, new ConfigDescription("1 = the running blood on bodies has the walls' colour and the soaked cloth is a little darker than that; 0 = the dark blood of before. Live.", new AcceptableValueRange<float>(0f, 1f)));
            BodyBloodMatch.SettingChanged += (_, __) => World.FleshLook();
            DarkFlesh = Config.Bind(Layout.S(B, "Dark flesh look"), "Dark flesh look", false, "A darker, older-blood look for the painted wounds and the layered flesh wounds (the torn rim round openings has its own switch, Dark rim look): a darker muscle picture (deep maroon, rust fat), and the skin, blood, ribs, gut and bone darker and browner (Dark flesh: darkness). Off: the normal look. Live; painted entry / exit wounds change from the next raid.");
            DarkFleshAmount = Config.Bind(Layout.S(B, "Dark flesh: darkness"), "Dark flesh: darkness", 0.3f, new ConfigDescription("How dark the dark flesh look is (only with Dark flesh look or Dark rim look on). 1 = only the darker muscle picture, colours as normal; 0.7 = the muscle picture as it is, everything else matched to it; 0.3 = very dark. Live.", new AcceptableValueRange<float>(0.3f, 1f)));
            DarkFlesh.SettingChanged += (_, __) => { Tex.Remake(); World.FleshLook(); };
            DarkFleshAmount.SettingChanged += (_, __) => { Tex.Remake(); World.FleshLook(); };
            Trickles = Config.Bind(Layout.S(B, "Blood runs down bodies"), "Blood runs down bodies", true, "Blood trickles from bleeding wounds down the body, then drips to the ground.");
            ExitAlways = Config.Bind(Layout.S(B, "Exit on every hit"), "Exit on every hit", false, "Every hit that is not stopped by armour goes through: an exit wound and blood behind the body, also on ragdolls. Off: only strong rounds go through, sometimes.");
            ExitChance = Config.Bind(Layout.S(B, "Exit chance (x)"), "Exit chance (x)", 1f, new ConfigDescription("How often a hit goes through (an exit wound and blood behind the body). With Exit on every hit OFF the chance comes from the round: AP and fast rifle rounds go through often, HP and soft pistol rounds rarely; this scales it (0.3 = exits are rare, 2-3 = most rounds go through, 0 = never). With Exit on every hit ON every hit starts at full chance and this scales it the same way (0.5 = about every other hit). 1 = as before. Per-calibre Exit chance (hit designer) still works on top. Live.", new AcceptableValueRange<float>(0f, 3f)));
            WoundsByEnergy = Config.Bind(Layout.S(B, "Wounds follow the round energy"), "Wounds follow the round energy", true, "Wound size and depth, and how big the exit wound is, follow the bullet's energy where it hit (a 5.45 rifle round stays as before; pistols smaller, full rifle rounds bigger, .338 / slugs blow out big exits). Off: calibre x speed as before.");
            Arterial = Config.Bind(Layout.S(B, "Arterial sprays"), "Arterial sprays", true, "A hit on the neck, a thigh, an upper arm (or now and then the upper chest) can open an artery: it throws a jet with every heartbeat, fading out after death.");
            ArterialChance = Config.Bind(Layout.S(B, "Arterial chance"), "Arterial chance", 1f, new ConfigDescription("x the chance per body part (neck 75%, thigh 35%, upper arm 25%, upper chest 12%).", new AcceptableValueRange<float>(0f, 3f)));
            ArterialPower = Config.Bind(Layout.S(B, "Arterial power"), "Arterial power", 1f, new ConfigDescription("How far the jets reach.", new AcceptableValueRange<float>(0.3f, 2.5f)));
            Gushes = Config.Bind(Layout.S(B, "Gushes"), "Gushes", true, "A head blown open or a limb / head taken off pumps a stream of blood that swings with the body and pools where it lands.");
            GushTime = Config.Bind(Layout.S(B, "Gush length (s)"), "Gush length (s)", 6f, new ConfigDescription("", new AcceptableValueRange<float>(2f, 15f)));
            SmoothStreams = Config.Bind(Layout.S(B, "Smooth liquid streams"), "Smooth liquid streams", true, "Gushes, spurts and the slow pour are drawn as one smooth wet tube that ripples, necks and breaks into drops (0.13). Off: the old chain of stretched drops.");
            Ooze = Config.Bind(Layout.S(B, "Slow pour after a gush"), "Slow pour after a gush", true, "Once the body lies still near the floor, the wound pours a thick slow strand of blood down to the floor (like molten chocolate), with a pool growing under it.");
            OozeTime = Config.Bind(Layout.S(B, "Slow pour length (s)"), "Slow pour length (s)", 30f, new ConfigDescription("", new AcceptableValueRange<float>(5f, 90f)));
            HeadNoSkull = Config.Bind(Layout.S(B, "Head wounds: brain under the scalp (no skull layer)"), "Head wounds: brain under the scalp (no skull layer)", true, "The layered head wounds skip the pale skull layer: under the torn scalp the brain shows. Off = scalp, skull, then brain (as before). Live.");
            HeadWounds = Config.Bind(Layout.S(B, "Head wounds in layers"), "Head wounds in layers", true, "Head hits get layered wounds like the body: torn scalp, then skull, then brain through the broken bone (never see-through). Turn off only if Atsuko's Gore is set back to its solid head.");
            BlastWounds = Config.Bind(Layout.S(B, "Explosion kills tear bodies open"), "Explosion kills tear bodies open", true, "A body killed by a grenade, mine or shell gets big deep wounds in the belly / groin on the side facing the blast, and torn arms and legs.");
            BlastAmount = Config.Bind(Layout.S(B, "Explosion wounds amount"), "Explosion wounds amount", 1f, new ConfigDescription("How many places an explosion kill tears open (1 = belly / groin always, limbs often).", new AcceptableValueRange<float>(0.3f, 1.5f)));
            BlastWallBlood = Config.Bind(Layout.S(B, "Explosion: wall blood all round"), "Explosion: wall blood all round", 1f, new ConfigDescription("An explosion kill throws unseen fast drops four ways round the body; where they land (walls close by: big, sometimes running down; far floor: smaller) they leave high-velocity splashes. Tight hallways get covered. Size; 0 = off.", new AcceptableValueRange<float>(0f, 2f)));
            BlastSplats = Config.Bind(Layout.S(B, "Explosion blood splats"), "Explosion blood splats", 1f, new ConfigDescription("An explosion kill leaves big burst splats (rays thrown every way): a wide one on the floor under the body and more on the floor and walls on the far side from the blast. Size x this; 0 = off.", new AcceptableValueRange<float>(0f, 2f)));
            SquirtChance = Config.Bind(Layout.S(B, "Wound squirts"), "Wound squirts", 0.5f, new ConfigDescription("The chance a hit on the living (or just killed) makes the wound squirt a few short pulses of blood (an artery is the strong, long version).", new AcceptableValueRange<float>(0f, 1f)));
            BleedTime = Config.Bind(Layout.S(B, "Bleeding time"), "Bleeding time", 1f, new ConfigDescription("How long wounds keep bleeding (x).", new AcceptableValueRange<float>(0.25f, 4f)));
            BodyResolution = Config.Bind(Layout.S(B, "Body blood resolution"), "Body blood resolution", 256, new ConfigDescription("Pixels of each body part's blood layer. Vanilla 256, HollywoodFX 1024. Next raid.", new AcceptableValueList<int>(256, 512, 1024, 2048)));

            VisibleDrops = Config.Bind(Layout.S(W, "Drops seen in the air"), "Drops seen in the air", true, "The drops of every spray, squirt, jet and drip are drawn while they fly (small wet red drops, stretched by their speed), not only where they land.");
            DropSize = Config.Bind(Layout.S(W, "Drops seen in the air: size"), "Drops seen in the air: size", 1f, new ConfigDescription("", new AcceptableValueRange<float>(0.3f, 3f)));
            Mist = Config.Bind(Layout.S(W, "Mist at hits"), "Mist at hits", false, "A puff of fine blood mist out of every hit and exit (seen for a fraction of a second).");
            EdgeDrips = Config.Bind(Layout.S(W, "Drips off edges"), "Drips off edges", true, "Blood that lands near the edge of a table, ledge, sill or step drips off it, drop by drop, onto the floor below (a small pool forms). Runs that reach the bottom of a wall drip too.");
            Pools = Config.Bind(Layout.S(W, "Pools under bodies"), "Pools under bodies", true, "A pool grows under the dead from their wounds.");
            HitPools = Config.Bind(Layout.S(W, "New pool for new hits on the dead"), "New pool for new hits on the dead", true, "A dead body shot again bleeds a new (smaller) pool on the floor under the new wound (not right beside an earlier one; a few per body).");
            AroundAmount = Config.Bind(Layout.S(W, "All-round drops"), "All-round drops", 1f, new ConfigDescription("Every hit also throws a few small drops in all directions (they land as small dots and slashes all round the body). 0 = none.", new AcceptableValueRange<float>(0f, 3f)));
            PoolSize = Config.Bind(Layout.S(W, "Pool size"), "Pool size", 1f, new ConfigDescription("", new AcceptableValueRange<float>(0.3f, 2.5f)));
            PoolArms = Config.Bind(Layout.S(W, "Pool streaks: how many"), "Pool streaks: how many", 4.5f, new ConfigDescription("About how many streaks run out of a pool under a body (each pool varies a little round this). The pool shader draws the 4 longest, so above 4 you get the longest of more tries. 0 = round pools with no streaks. Live for new pools.", new AcceptableValueRange<float>(0f, 8f)));
            PoolArmLen = Config.Bind(Layout.S(W, "Pool streaks: length"), "Pool streaks: length", 1f, new ConfigDescription("How far the streaks run out of a pool (x; 1 = as before, 0.7-1.7 x the pool's size). They still stop at walls, steps up and edges. Live for new pools.", new AcceptableValueRange<float>(0.2f, 4f)));
            PoolArmWidth = Config.Bind(Layout.S(W, "Pool streaks: width"), "Pool streaks: width", 1f, new ConfigDescription("How wide the pool streaks are (x). Live for new pools.", new AcceptableValueRange<float>(0.3f, 3f)));
            PoolVary = Config.Bind(Layout.S(W, "Pool size variation"), "Pool size variation", 0f, new ConfigDescription("Pools differ in size by up to this share either way (0.3 = 70-130 percent of their size). 0 = as before. Live for new pools.", new AcceptableValueRange<float>(0f, 0.8f)));
            SplashArms = Config.Bind(Layout.S(W, "Small splash pools: streaks"), "Small splash pools: streaks", 1f, new ConfigDescription("The small pools heavy drops make where they land (Heavy drops land as small pools): how many streaks and how long they fling out (x). 0 = round. Live.", new AcceptableValueRange<float>(0f, 3f)));
            RunWidth = Config.Bind(Layout.S(W, "Wall runs: thickness"), "Wall runs: thickness", 1f, new ConfigDescription("How thick the runs down walls are (x; 1 = thin lines of 3.5-8 mm). Live for new runs.", new AcceptableValueRange<float>(0.3f, 4f)));
            RunsPerSplat = Config.Bind(Layout.S(W, "Wall runs: how many per big splat"), "Wall runs: how many per big splat", 1f, new ConfigDescription("Big wall splats get 4-8 runs over them; this many times that. 0 = none from big splats. Live.", new AcceptableValueRange<float>(0f, 3f)));
            RunChance = Config.Bind(Layout.S(W, "Wall runs: how often drops start one"), "Wall runs: how often drops start one", 1f, new ConfigDescription("The chance that a drop or stain on a wall starts a run (x; 3 = three times as often, at most always). Live.", new AcceptableValueRange<float>(0f, 3f)));
            RunMinSize = Config.Bind(Layout.S(W, "Wall runs: smallest stain that runs (cm)"), "Wall runs: smallest stain that runs (cm)", 0f, new ConfigDescription("Only blood on a wall at least this big (cm across) runs down; smaller drops and spatter stay as dots. 0 = as before (any stain may run). About 5 = only bigger drops, 10-15 = only the big splats. Live.", new AcceptableValueRange<float>(0f, 40f)));
            StreakChance = Config.Bind(Layout.S(W, "Wall runs: small drops: thin streak chance"), "Wall runs: small drops: thin streak chance", 0f, new ConfigDescription("A drop smaller than Wall runs: smallest stain that runs leaves a thin short streak under it this often (0.3 = about one in three). 0 (default) = small drops stay plain dots. Only matters when the smallest size is above 0. Live.", new AcceptableValueRange<float>(0f, 1f)));
            StreakLen = Config.Bind(Layout.S(W, "Wall runs: small drops: streak length (cm)"), "Wall runs: small drops: streak length (cm)", 4f, new ConfigDescription("About how long the thin streaks of small drops are (each one 0.5x to 1.5x this). Live.", new AcceptableValueRange<float>(0.5f, 30f)));
            StreakWidth = Config.Bind(Layout.S(W, "Wall runs: small drops: streak thickness (x)"), "Wall runs: small drops: streak thickness (x)", 0.4f, new ConfigDescription("How thick the thin streaks are against a normal run (0.4 = less than half; Wall runs: thickness still applies on top). Live.", new AcceptableValueRange<float>(0.1f, 1.5f)));
            RainWash = Config.Bind(Layout.S(W, "Rain washes blood away"), "Rain washes blood away", false, "In rain, blood out in the open (open sky above it; not under a roof or on ceilings) slowly shrinks and is washed away: pools, splats, wall runs and stains. The blood on bodies out in the rain fades too. Heavier rain = faster. Off = blood stays as before. Live.");
            RainWashMin = Config.Bind(Layout.S(W, "Rain: minutes to wash away"), "Rain: minutes to wash away", 6f, new ConfigDescription("In full rain, blood out in the open is gone after about this many minutes (light rain takes longer: rain 0.3 = about 3x as long). Live.", new AcceptableValueRange<float>(0.5f, 60f)));
            RainBodyFloor = Config.Bind(Layout.S(W, "Rain: body blood washes down to"), "Rain: body blood washes down to", 0.35f, new ConfigDescription("How much of the blood soaked into bodies and clothes stays in the rain (0.35 = a third; 0 = all of it washes off, wounds too; 1 = none washes off). Live.", new AcceptableValueRange<float>(0f, 1f)));
            RainMin = Config.Bind(Layout.S(W, "Rain: weakest rain that washes"), "Rain: weakest rain that washes", 0.1f, new ConfigDescription("Rain weaker than this (0 = dry, 1 = the heaviest) washes nothing. Live.", new AcceptableValueRange<float>(0f, 1f)));
            RainTest = Config.Bind(Layout.S(W, "Rain: test as if it rains"), "Rain: test as if it rains", false, "For trying it out: washes as in the heaviest rain, whatever the weather (still only blood out in the open). Switch off after.");
            Footprints = Config.Bind(Layout.S(W, "Bloody footprints"), "Bloody footprints", true, "Someone who walks through a wet blood pool (you, bots, other players near you) leaves a short trail of bloody prints, each one fainter. Live.");
            FootSteps = Config.Bind(Layout.S(W, "Footprints: steps after a pool"), "Footprints: steps after a pool", 6f, new ConfigDescription("How many prints after stepping out of a pool. Live.", new AcceptableValueRange<float>(1f, 20f)));
            FootRange = Config.Bind(Layout.S(W, "Footprints: range (m)"), "Footprints: range (m)", 30f, new ConfigDescription("Only people within this distance of you leave prints (less work). Live.", new AcceptableValueRange<float>(5f, 150f)));
            BotShotMode = Config.Bind(Layout.S(P, "Blood and gore from bot shots"), "Blood and gore from bot shots", BotShots.Names[0], new ConfigDescription("What the shots of bots do, for smoother bot fights. Your own shots and those of other players always get everything; explosions are not changed. Full = everything. Spread out = the same, but it waits for calm frames, one hit at a time, after the hits of players. Simple = a wound, a splat behind the body and one below it, and the normal pool: no cutting, no flying drops. Off = no blood or gore from this mod. Live.", new AcceptableValueList<string>(BotShots.Names)));
            BotShotNear = Config.Bind(Layout.S(P, "Bot shots: at once within (m)"), "Bot shots: at once within (m)", 12f, new ConfigDescription("Only with Spread out: hits this close to you, and in view, do not wait. 0 = all of them wait. Live.", new AcceptableValueRange<float>(0f, 50f)));
            BotShotWait = Config.Bind(Layout.S(P, "Bot shots: longest wait (s)"), "Bot shots: longest wait (s)", 1f, new ConfigDescription("Only with Spread out: a hit waits this long for a calm frame at most, then it takes the next free turn. Live.", new AcceptableValueRange<float>(0.1f, 2f)));
            NewFlow = Config.Bind(Layout.S(W, "Blood flows on over objects"), "Blood flows on over objects", true, "Blood running down something goes on where it used to stop: over ledges and round corners, into runs next to it, and down to the floor, where it feeds one puddle.");
            FlowFar = Config.Bind(Layout.S(W, "Flowing blood: how far it runs"), "Flowing blood: how far it runs", 4f, new ConfigDescription("How much further one run can go than an ordinary run (x). Live for new blood.", new AcceptableValueRange<float>(1f, 8f)));
            FlowJoin = Config.Bind(Layout.S(W, "Flowing blood: runs join within (cm)"), "Flowing blood: runs join within (cm)", 2.2f, new ConfigDescription("Runs this close together flow into one. 0 = they never join. Live for new blood.", new AcceptableValueRange<float>(0f, 5f)));
            NewSpill = Config.Bind(Layout.S(W, "Pools spill over edges"), "Pools spill over edges", true, "A pool that reaches the edge of a step, bench or table goes over it along the whole width it reaches, and makes the next pool below: down a staircase, step by step. Off = a few runs and drips over the edge.");
            SpillAmount = Config.Bind(Layout.S(W, "Spilling pools: how much goes over"), "Spilling pools: how much goes over", 1f, new ConfigDescription("How much blood goes over an edge (x): how far down it runs and how big the pools below get. Live for new pools.", new AcceptableValueRange<float>(0.2f, 3f)));
            SpillSpeed = Config.Bind(Layout.S(W, "Spilling pools: speed"), "Spilling pools: speed", 1f, new ConfigDescription("How fast it runs down the side (x). Live for new pools.", new AcceptableValueRange<float>(0.2f, 4f)));
            SpillLines = Config.Bind(Layout.S(W, "Spilling pools: falling lines"), "Spilling pools: falling lines", 1f, new ConfigDescription("Where blood falls off a table or bench: how thick the lines of blood are that hang from the edge down to the floor (x). 0 = only drops. Live for new pools.", new AcceptableValueRange<float>(0f, 2.5f)));
            SpillWidth = Config.Bind(Layout.S(W, "Spilling pools: strand width"), "Spilling pools: strand width", 1f, new ConfigDescription("How wide the strands are that make up the sheet (x). Live for new pools.", new AcceptableValueRange<float>(0.5f, 2.5f)));
            FootSize = Config.Bind(Layout.S(W, "Footprints: size (x)"), "Footprints: size (x)", 1f, new ConfigDescription("Size of the prints (1 = about a boot, 25 cm). Live.", new AcceptableValueRange<float>(0.4f, 2f)));
            RunVary = Config.Bind(Layout.S(W, "Wall runs: length variation"), "Wall runs: length variation", 1f, new ConfigDescription("How different the run lengths are. 1 = as before (mostly short, a few long); 0 = all about the same length (about 10 cm x Run length); 2 = more very short and more very long. Live.", new AcceptableValueRange<float>(0f, 2f)));
            CeilDrips = Config.Bind(Layout.S(W, "Ceiling drips: how many"), "Ceiling drips: how many", 1f, new ConfigDescription("Blood on a ceiling drips onto the floor below: 1-3 drops per stain (x). 0 = none. Live.", new AcceptableValueRange<float>(0f, 4f)));
            CeilDripSize = Config.Bind(Layout.S(W, "Ceiling drips: drop size"), "Ceiling drips: drop size", 1f, new ConfigDescription("Size of the drops falling from the ceiling (x). Live.", new AcceptableValueRange<float>(0.3f, 3f)));
            CeilDripTime = Config.Bind(Layout.S(W, "Ceiling drips: keep dripping for (s)"), "Ceiling drips: keep dripping for (s)", 6f, new ConfigDescription("Drops fall from 0.8 s after the blood lands up to this long after. Longer = drips keep coming for a while. Live.", new AcceptableValueRange<float>(1f, 30f)));
            CeilSize = Config.Bind(Layout.S(W, "Ceiling splat size"), "Ceiling splat size", 1f, new ConfigDescription("Size of the splats and drops that land on ceilings (x; walls and floors keep theirs). Live.", new AcceptableValueRange<float>(0.3f, 3f)));
            PoolTime = Config.Bind(Layout.S(W, "Pool growth seconds"), "Pool growth seconds", 20f, new ConfigDescription("How long a pool takes to reach its full size.", new AcceptableValueRange<float>(5f, 300f)));
            PoolsFollow = Config.Bind(Layout.S(W, "Pools follow dragged bodies"), "Pools follow dragged bodies", true, "A dead body that is moved (also slowly: dragged, pushed) leaves drag marks on the ground, wide and dark out of its pool and thinning over a few metres, kept going while it still bleeds; its pool stops growing and a new one grows where it comes to rest.");
            DragStreaks = Config.Bind(Layout.S(W, "Drag marks: long streaks"), "Drag marks: long streaks", true, "A dragged body leaves long faint streaks the way it was dragged, dense where it left its pool, thinning into a few broken lines as the blood runs out (own shader). Off = the old drag marks. Needs a new raid.");
            DragStrength = Config.Bind(Layout.S(W, "Drag marks: strength"), "Drag marks: strength", 1f, new ConfigDescription("How dark / solid the drag streaks are (0.5 = fainter, 2 = much darker). Live for new marks.", new AcceptableValueRange<float>(0.1f, 2f)));
            DragWidth = Config.Bind(Layout.S(W, "Drag marks: width (x)"), "Drag marks: width (x)", 1f, new ConfigDescription("How wide the drag trail is (1 = about a body, 20-45 cm). Live for new marks.", new AcceptableValueRange<float>(0.4f, 2f)));
            DragLength = Config.Bind(Layout.S(W, "Drag marks: trail length (x)"), "Drag marks: trail length (x)", 1.5f, new ConfigDescription("How far a body drags blood before it runs out (1 = as before, about 6 m from a soaked body; 1.5 = longer, fading slower). Bleeding wounds keep it going. Live.", new AcceptableValueRange<float>(0.5f, 4f)));
            Behind = Config.Bind(Layout.S(W, "Blood behind hits"), "Blood behind hits", true, "A dense spatter where the blood behind a hit lands: wall, floor or ceiling, also behind ragdolls. Spatters on walls run down.");
            SpatterSize = Config.Bind(Layout.S(W, "Spatter size"), "Spatter size", 1f, new ConfigDescription("", new AcceptableValueRange<float>(0.3f, 2.5f)));
            SpatterShrink = Config.Bind(Layout.S(W, "Spatter shrinks with distance"), "Spatter shrinks with distance", 1f, new ConfigDescription("Splats behind hits get smaller the farther the blood flew (full size at 0.3 m, 0.4x by 2.8 m). 0 = no shrinking (walls 1.5-2 m behind get the biggest).", new AcceptableValueRange<float>(0f, 1f)));
            SpatterFarSize = Config.Bind(Layout.S(W, "Spatter size far away"), "Spatter size far away", 0.7f, new ConfigDescription("The smallest the splats behind a hit get with distance (share of their close-up size), reached at 'Spatter far away from (m)'. Lower = smaller far splats.", new AcceptableValueRange<float>(0.2f, 1f)));
            SpatterFarAt = Config.Bind(Layout.S(W, "Spatter far away from (m)"), "Spatter far away from (m)", 4f, new ConfigDescription("The distance (wound to wall, straight) at which the splats behind a hit reach their far-away size; they shrink evenly from 0.3 m to there. Higher = big splats reach farther.", new AcceptableValueRange<float>(1f, 8f)));
            BigSplatReach = Config.Bind(Layout.S(W, "Big wall splat reach (m)"), "Big wall splat reach (m)", 3f, new ConfigDescription("The main splat behind a hit uses the big wall-splat picture up to this far. The scattered drop picture starts 0.6 m past this.", new AcceptableValueRange<float>(1f, 6f)));
            DropFarSize = Config.Bind(Layout.S(W, "Flying drops size far away"), "Flying drops size far away", 0.6f, new ConfigDescription("The smallest that flying drops (head blowout spray, exit spray) land with distance, reached 4.2 m from where they started (full size up to 0.7 m). Lower = smaller far drops.", new AcceptableValueRange<float>(0.2f, 1f)));
            OpenPlume = Config.Bind(Layout.S(W, "Open area: blood plume"), "Open area: blood plume", 1f, new ConfigDescription("With no wall within about 2.5 m behind, a head blowout throws a dense plume of blood back along the shot (60-100 drops you see fly, in a narrow cone, with a red mist cloud), landing as a long trail behind him. 0 = off.", new AcceptableValueRange<float>(0f, 2f)));
            OpenFan = Config.Bind(Layout.S(W, "Open area: floor fan"), "Open area: floor fan", 1f, new ConfigDescription("With no wall close behind, heavy blobs thrown low along the shot land 1-3 m behind as streaky floor splats pointing away (the open floor version of the big wall splat). Size x this; 0 = off.", new AcceptableValueRange<float>(0f, 2f)));
            HeadSideSplats = Config.Bind(Layout.S(W, "Head explode: big splats on side walls"), "Head explode: big splats on side walls", true, "Every head burst / explode also throws the big wall splat at the walls left and right of him (a little back along the shot), sometimes a second one further along.");
            HeadWallReach = Config.Bind(Layout.S(W, "Head explode: wall splat reach (m)"), "Head explode: wall splat reach (m)", 6f, new ConfigDescription("How far away a wall (behind or beside him) still gets a big head splat; they stay big that far (a little smaller past 2 m). Never less than Big wall splat reach.", new AcceptableValueRange<float>(1f, 12f)));
            CollarSoak = Config.Bind(Layout.S(W, "Head explode: collar soaks"), "Head explode: collar soaks", true, "After a whole head explode the collar soaks (a ring of soak round the stump that spreads for a few seconds) and heavy runs flow from it down the body with gravity as he falls and lies.");
            NeckSoakAmount = Config.Bind(Layout.S(W, "Head explode: collar soak amount"), "Head explode: collar soak amount", 1f, new ConfigDescription("Size of the collar soak and its runs (1 = normal).", new AcceptableValueRange<float>(0.3f, 2.5f)));
            HeadKeepSize = Config.Bind(Layout.S(W, "Head explode: blood keeps its size far out"), "Head explode: blood keeps its size far out", false, "Optional, off by default: head burst / explode blood does not shrink with distance, and its big clusters land as big wall splats however far they fly (others shrink past Spatter far away from and turn to drops past Big wall splat reach). Off = shrinks like the rest.");
            HeadWallSplat = Config.Bind(Layout.S(W, "Head explode: big wall splat behind every time"), "Head explode: big wall splat behind every time", true, "Every head burst / whole head explode throws one big splat on the wall behind along the shot, when a wall is within Big wall splat reach (it came only sometimes: not at all when a helmet stopped the round). Off = as before.");
            FeetRose = Config.Bind(Layout.S(W, "Whole head explode: splats round the feet"), "Whole head explode: splats round the feet", true, "A whole head explode also drops five big splats round the body, wall or no wall: one under him, one toward the shooter, one each side and one behind his feet (spines pointing outward).");
            OpenBigSplat = Config.Bind(Layout.S(W, "Open area: one big floor splat"), "Open area: one big floor splat", true, "The floor fan also gets one big directional splat (about 0.6-0.8 m across on a head blowout) 1-1.6 m behind, its spines pointing away along the shot.");
            OpenPlumeExits = Config.Bind(Layout.S(W, "Open area: plume and fan on body exits"), "Open area: plume and fan on body exits", 0.35f, new ConfigDescription("The same plume and floor fan for ordinary exit wounds (not head blowouts), this much of it. 0 = head blowouts only.", new AcceptableValueRange<float>(0f, 1f)));
            OpenPlumeMist = Config.Bind(Layout.S(W, "Open area: plume mist cloud"), "Open area: plume mist cloud", false, "Off by default. On: the plume brings a red mist cloud that hangs a moment, even with 'Blood mist clouds' off.");
            AngledSize = Config.Bind(Layout.S(W, "Angled drop size"), "Angled drop size", 1.3f, new ConfigDescription("Size of the angled drop pictures (drops of 1 cm and more landing at an angle, heavy drop with its tail) next to the round ones. 1 = as before.", new AcceptableValueRange<float>(0.5f, 2.5f)));
            Strands = Config.Bind(Layout.S(W, "Strands between drops"), "Strands between drops", 0f, new ConfigDescription("Drops thrown together (a head blowout, an exit spray) that land near each other get joined by thin wet strands, like the ropes of a real splash. 0 = off, 2 = about twice as many.", new AcceptableValueRange<float>(0f, 2f)));
            SplashPools = Config.Bind(Layout.S(W, "Heavy drops land as small pools"), "Heavy drops land as small pools", true, "The heavy drops of a head blowout land on the floor as small pools that spread out fast with a few arms and run together, and the small drops landing in them are taken in (fewer separate splats round a body). Off = impact pictures as before.");
            RoundAt = Config.Bind(Layout.S(W, "Drop lands round only when this square on"), "Drop lands round only when this square on", 0.93f, new ConfigDescription("How square a drop must hit a surface to leave a round splat (1 = dead on, 0.82 = within 35 degrees, the old value). Anything more slanted leaves a directional splat with its tail along the flight. Higher = more directional splats.", new AcceptableValueRange<float>(0.5f, 0.99f)));
            SlantAt = Config.Bind(Layout.S(W, "Spatter turns directional below this squareness"), "Spatter turns directional below this squareness", 0.85f, new ConfigDescription("A spatter cluster hitting more slanted than this (1 = dead on) uses the directional spray pictures instead of round drop clusters. 0 = never.", new AcceptableValueRange<float>(0f, 0.99f)));
            FloorDirectional = Config.Bind(Layout.S(W, "Directional splats on the floor"), "Directional splats on the floor", 1f, new ConfigDescription("The share of floor blood that may land directional (tails, spines and streaks along the way it flew: floor impact pictures, directional spray, angled drops, slashes). The rest lands as round splats and round drops. 1 = as before, 0 = every splat and drop on the floor is round. Walls keep theirs. Live.", new AcceptableValueRange<float>(0f, 1f)));
            FloorAmount = Config.Bind(Layout.S(W, "Floor blood from hits (amount)"), "Floor blood from hits (amount)", 1f, new ConfigDescription("The share of the splats and drops thrown by hits (and head bursts) that are kept when they land on a floor. 1 = all (as before), 0.5 = half, 0 = none. Pools, drips and gushes are not touched; walls keep all theirs. Live.", new AcceptableValueRange<float>(0f, 1f)));
            HitDesignerKey = Config.Bind(Layout.S(W, "Hit designer key (test room)"), "Hit designer key (test room)", new KeyboardShortcut(KeyCode.F7, KeyCode.LeftShift), "Opens the hit designer: every Blood & Gore setting sorted by what happens on a hit. In the test range (main menu: BLOOD TEST RANGE, or the button in this window while in the hideout) it also has a live picture, test hits and the dummy. In a raid it shows the settings only. Game controls are off while it is open. None = off.");
            RangeMenuButton = Config.Bind(Layout.S(W, "Test range button in the main menu"), "Test range button in the main menu", true, "A BLOOD TEST RANGE button under HIDEOUT in the main menu: opens the hideout and takes you to the test range (a walled, lit room under the hideout with a dummy that does not die). Your inventory and stash work there like in the hideout. Needs a game restart.");
            RangeWeaponKey = Config.Bind(Layout.S(W, "Test range weapon key"), "Test range weapon key", new KeyboardShortcut(KeyCode.F8, KeyCode.LeftShift), "In the test range, takes your weapon out (shooting mode, like the hideout shooting range: a copy of your gear, ammo is not used up) or puts it away. To change gear: put it away, change it in the inventory, take it out again. None = off.");
            RangeCleanKey = Config.Bind(Layout.S(W, "Test range clean up key"), "Test range clean up key", new KeyboardShortcut(KeyCode.F9, KeyCode.LeftShift), "In the test range, wipes all blood and gore in the room and puts up a fresh dummy if the old one is hurt. None = off.");
            RangeDummyKey = Config.Bind(Layout.S(W, "Test range new dummy key"), "Test range new dummy key", new KeyboardShortcut(KeyCode.F10, KeyCode.LeftShift), "In the test range, puts up a fresh dummy (the old one goes). None = off.");
            RangeScavKey = Config.Bind(Layout.S(W, "Test range random scav key"), "Test range random scav key", new KeyboardShortcut(KeyCode.F5, KeyCode.LeftShift), "In the test range, gets another random scav from the server (other clothes) for the dummies. Also a button in the hit designer. None = off.");
            RangeOwnClothes = Config.Bind(Layout.S(W, "Test range dummies wear different clothes"), "Test range dummies wear different clothes", false, "The two dummies get their own clothes: a random scav each, and the clothes arrows in the hit designer change only the dummy the tests go to. Off: both the same.");
            KillTest.Bind(Config, Layout.S(W, "Test range next hit kills key"));
            Log.LogInfo($"[Blood & Gore] .NET setting DOTNET_TC_QuickJitForLoops = {System.Environment.GetEnvironmentVariable("DOTNET_TC_QuickJitForLoops") ?? "(not set)"} (0 = loop methods compiled optimized at once: no recompiles mid-raid)");
            RangeKillKey = Config.Bind(Layout.S(W, "Test range next hit kills key"), "Test range next hit kills key", new KeyboardShortcut(KeyCode.F11, KeyCode.LeftShift), "In the test range the dummy does not die; press this and your next hit on it kills it (to see killing blows, head blowouts, falling bodies). Press again to cancel. None = off.");
            RangeAutoCleanOn = Config.Bind(Layout.S(W, "Test range clean up by itself"), "Test range clean up by itself", false, "On = the room cleans itself (blood, gore, a fresh dummy if hurt) the set seconds after the last hit (not while the hit designer window is open). Off (default) = only when you clean up yourself: the clean up key, or Clear / New dummy in the hit designer. Live.");
            RangeAutoClean = Config.Bind(Layout.S(W, "Test range clean up by itself after (s)"), "Test range clean up by itself after (s)", 20f, new ConfigDescription("This many seconds after the last hit the room cleans itself (blood, gore, a fresh dummy if hurt), so you can test again. Not while the hit designer window is open. 0 = never (use the clean up key).", new AcceptableValueRange<float>(0f, 120f)));
            RangeWeaponOnArrive = Config.Bind(Layout.S(W, "Test range weapon out on arrival"), "Test range weapon out on arrival", true, "Your weapon comes out when you arrive in the test range.");
            RangeStripDummy = Config.Bind(Layout.S(W, "Test range dummy wears only clothes"), "Test range dummy wears only clothes", true, "The dummy has no armour, helmet, rig or backpack, so every hit reaches the body. Off: it keeps the gear it came with. Next dummy.");
            RangeLinesDummy = Config.Bind(Layout.S(W, "Test range lines dummy"), "Test range lines dummy", true, "A second dummy stands on the right of the range. Every drop thrown from it draws a coloured line along its real flight (from where it left the body to where it landed, the same flight the mod works out), with a small cross where it landed. A key on the screen says which colour is what. The dummy on the left stays plain (only the blood). Off: one dummy in the middle.");
            HeadTestRun = Config.Bind(Layout.S(W, "Test range: automatic head blowout test"), "Test range: automatic head blowout test", false, "In the test range, tick it and stand still looking at the dummies (about 2.5 minutes). It brings fresh dummies, measures, blows their heads open with a .338, measures the minute after, then does it again and switches each part a blowout adds off for a moment (heads, blood in the air, gore, wounds, wall blood). The result is a message and a [Head test] line in the log.");
            RangeLineColours = Config.Bind(Layout.S(W, "Test range line colours"), "Test range line colours", "What it leaves", new ConfigDescription("The lines of the lines dummy coloured by what the drop leaves where it lands (spatter, small drop, heavy drop, big splat, spatter with runs, gush) or by where it came from (entry squirt, exit spray, exit burst, under the hit, all-round drops, head blowout, ...). Live.", new AcceptableValueList<string>("What it leaves", "Where it came from")));
RangeSpacing = Config.Bind(Layout.S(W, "Test range dummies apart (m)"), "Test range dummies apart (m)", 2.6f, new ConfigDescription("How far apart the two dummies stand (they walk to their new spots at once). Live.", new AcceptableValueRange<float>(1f, 6f)));
            RangeHall = Config.Bind(Layout.S(W, "Test range hallway width (m)"), "Test range hallway width (m)", 0f, new ConfigDescription("Side walls this far apart round each dummy, from 4 m in front of it to the back of the room. When the two hallways would overlap they become one. 0 = off (the room is 7 m wide). Live.", new AcceptableValueRange<float>(0f, 6f)));
            RangeDivider = Config.Bind(Layout.S(W, "Test range wall between the dummies"), "Test range wall between the dummies", false, "A wall down the middle between the two dummies, from 4 m in front of them to the back of the room (blood of one cannot reach the other). Live.");
            RangeWallDist = Config.Bind(Layout.S(W, "Test range wall behind the dummies (m)"), "Test range wall behind the dummies (m)", 1.5f, new ConfigDescription("A movable wall this far behind the dummies (to see how the blood behind a hit lands at different distances). 0 = no movable wall: the far wall of the range is 6.6 m behind them. Moving it wipes the blood in the room. Live; also with the wall keys in the range.", new AcceptableValueRange<float>(0f, 6f)));
            RangeExplosive = Config.Bind(Layout.S(W, "Test range explosive"), "Test range explosive", "", "The item id of the grenade / explosive round the hit designer's Explosion test sets off (picked in the window). Empty = the strongest hand grenade.");
            RangeWallBehind = Config.Bind(Layout.S(W, "Test range wall behind which dummy"), "Test range wall behind which dummy", "Both dummies", new ConfigDescription("The movable wall goes across the whole range, or only behind one dummy (the other then has the far wall 6.6 m behind, to compare both at once). Live.", new AcceptableValueList<string>("Both dummies", "Left dummy only", "Right dummy only")));
            RangeRoom = Config.Bind(Layout.S(W, "Test range: room"), "Test range: room", "Plain", new ConfigDescription("What the test range looks like, with textures the game has for its own hideout (Labs, Factory and others) and fitting light. Live.", new AcceptableValueList<string>(RoomLook.RoomNames)));
            RangeWalls = Config.Bind(Layout.S(W, "Test range: walls"), "Test range: walls", "As the room", new ConfigDescription("Other walls than the chosen room has. Live.", new AcceptableValueList<string>(RoomLook.WallNames)));
            RangeFloor = Config.Bind(Layout.S(W, "Test range: floor"), "Test range: floor", "As the room", new ConfigDescription("Another floor than the chosen room has. Live.", new AcceptableValueList<string>(RoomLook.FloorNames)));
            RangeCeiling = Config.Bind(Layout.S(W, "Test range: ceiling"), "Test range: ceiling", "As the room", new ConfigDescription("Another ceiling than the chosen room has. Live.", new AcceptableValueList<string>(RoomLook.CeilingNames)));
            RangeImpacts = Config.Bind(Layout.S(W, "Test range: bullet impacts on the room"), "Test range: bullet impacts on the room", true, "Rounds that hit the walls, floor and ceiling of the test range give the game's own dust, chips, sound and bullet holes, fitting what the room is made of (concrete, brick, tiles, wood). Clean up and moving a wall take the holes away. Off = as before, nothing. Live.");
            RangeWallCloserKey = Config.Bind(Layout.S(W, "Test range wall closer key"), "Test range wall closer key", new KeyboardShortcut(KeyCode.PageDown), "In the test range, the movable wall 25 cm closer to the dummies (down to none). None = off.");
            RangeWallFurtherKey = Config.Bind(Layout.S(W, "Test range wall further key"), "Test range wall further key", new KeyboardShortcut(KeyCode.PageUp), "In the test range, the movable wall 25 cm further from the dummies (up to 6 m). None = off.");
            RangeDummyTurn = Config.Bind(Layout.S(W, "Test range dummy turn (degrees)"), "Test range dummy turn (degrees)", 0f, new ConfigDescription("How the dummies stand: 0 = facing you, 90 = their right side to you, 180 = their back to you. Live; also with the turn keys in the range.", new AcceptableValueRange<float>(-180f, 180f)));
            RangeTurnLeftKey = Config.Bind(Layout.S(W, "Test range turn dummy left key"), "Test range turn dummy left key", new KeyboardShortcut(KeyCode.Home), "In the test range, turns the dummies 15 degrees one way. None = off.");
            RangeTurnRightKey = Config.Bind(Layout.S(W, "Test range turn dummy right key"), "Test range turn dummy right key", new KeyboardShortcut(KeyCode.End), "In the test range, turns the dummies 15 degrees the other way. None = off.");
            ShotSide = Config.Bind(Layout.S(W, "Test shot from the side (degrees)"), "Test shot from the side (degrees)", 0f, new ConfigDescription("Where the hit designer's test rounds come from, round the dummy: 0 = from the front (your side of the range), 90 / -90 = from its sides, 180 = from behind. Your own shots come from wherever you stand.", new AcceptableValueRange<float>(-180f, 180f)));
            ShotAbove = Config.Bind(Layout.S(W, "Test shot from above (degrees)"), "Test shot from above (degrees)", 0f, new ConfigDescription("The test rounds come down at this angle (0 = level, 45 = from high up, negative = from below).", new AcceptableValueRange<float>(-40f, 75f)));
            NewMenu = Config.Bind(Layout.S(W, "Test range: new menu"), "Test range: new menu", true, "The test range menu with pages, plain words and live previews. Off = the classic hit designer window with every setting in lists. Both change the same settings. Each menu also has a button to go to the other.");
            RangeHint = Config.Bind(Layout.S(W, "Test range: big hit designer hint"), "Test range: big hit designer hint", true, "In the test range, a big line at the bottom of the screen says how to open the hit designer (right click with no weapon, or its key). Off = only the small key list at the top left.");
            RangeFarDist = Config.Bind(Layout.S(W, "Test range: simulated distance (m)"), "Test range: simulated distance (m)", 0f, new ConfigDescription("In the test range, every round (yours and the test shots) reaches the dummy as if it had flown this many metres further: slowed by the game's own drag for that round, so its energy, wounds, head blowout odds and the 'big rounds still blow heads' check follow. Penetration stays. Only blood and gore; the game's damage is not changed. 0 = off (the real few metres). Also on the hit designer's test page.", new AcceptableValueRange<float>(0f, 1000f)));
            ShotDist = Config.Bind(Layout.S(W, "Test shot distance (m)"), "Test shot distance (m)", 2.6f, new ConfigDescription("How far from the dummy the test rounds start (they start closer when a wall is in the way).", new AcceptableValueRange<float>(0.5f, 8f)));
DesignerOpacity = Config.Bind(Layout.S(W, "Hit designer window opacity"), "Hit designer window opacity", 0.95f, new ConfigDescription("How solid the hit designer window's background is (the text stays solid). Also on the window's top bar.", new AcceptableValueRange<float>(0.2f, 1f)));
RangeFreeMemGB = Config.Bind(Layout.S(W, "Test range memory clean-up past (GB)"), "Test range memory clean-up past (GB)", 4f, new ConfigDescription("The game turns its garbage collector off in raids and the range counts as one, so memory only grows there. Once it has grown this much since you came in, one clean-up is forced (a short pause), and one when you leave the range. 0 = never.", new AcceptableValueRange<float>(0f, 20f)));
ForkMax = Config.Bind(Layout.S(W, "Wall runs: fork: branches per run (most)"), "Wall runs: fork: branches per run (most)", 1f, new ConfigDescription("How many branches one run can have (each still needs its share roll). Live.", new AcceptableValueRange<float>(1f, 4f)));
ForkAt = Config.Bind(Layout.S(W, "Wall runs: fork: where it splits (share down the run)"), "Wall runs: fork: where it splits (share down the run)", 0.4f, new ConfigDescription("How far down the run a branch leaves it (0.4 = 40% of the way). Live.", new AcceptableValueRange<float>(0.05f, 0.95f)));
ForkAtVary = Config.Bind(Layout.S(W, "Wall runs: fork: where, variation"), "Wall runs: fork: where, variation", 0.5f, new ConfigDescription("0 = always at the same place, 1 = anywhere round it. Live.", new AcceptableValueRange<float>(0f, 1f)));
ForkLen = Config.Bind(Layout.S(W, "Wall runs: fork: branch length (share of the rest)"), "Wall runs: fork: branch length (share of the rest)", 0.55f, new ConfigDescription("A branch runs this share of what is left of the run below the split. Live.", new AcceptableValueRange<float>(0.05f, 2f)));
ForkLenVary = Config.Bind(Layout.S(W, "Wall runs: fork: branch length variation"), "Wall runs: fork: branch length variation", 0.5f, new ConfigDescription("0 = every branch the same length, 1 = much shorter to much longer. Live.", new AcceptableValueRange<float>(0f, 1f)));
ForkAngle = Config.Bind(Layout.S(W, "Wall runs: fork: branch angle"), "Wall runs: fork: branch angle", 0.45f, new ConfigDescription("How far a branch leans out (sideways per down: 0.45 = about 24 degrees, 1 = 45). Live.", new AcceptableValueRange<float>(0f, 2f)));
ForkAngleVary = Config.Bind(Layout.S(W, "Wall runs: fork: branch angle variation"), "Wall runs: fork: branch angle variation", 0.5f, new ConfigDescription("0 = all at the same angle. Live.", new AcceptableValueRange<float>(0f, 1f)));
ForkWidth = Config.Bind(Layout.S(W, "Wall runs: fork: branch width (x the run)"), "Wall runs: fork: branch width (x the run)", 0.62f, new ConfigDescription("How thick a branch is against its run. Live.", new AcceptableValueRange<float>(0.1f, 1.5f)));
SlashHead = Config.Bind(Layout.S(W, "Wall slashes: drop splat at the start"), "Wall slashes: drop splat at the start", false, "Each slash starts with an angled drop splat pointing its way (the drop's head; without it a slash is only a thin line). Live.");
            SlashBend = Config.Bind(Layout.S(W, "Wall slashes: gravity bend"), "Wall slashes: gravity bend", 0f, new ConfigDescription("How much gravity bends a slash down as it slows (sideways ones curve down; straight up / down ones stay straight). 0 = straight lines. Live.", new AcceptableValueRange<float>(0f, 3f)));
            SlashUpLen = Config.Bind(Layout.S(W, "Wall slashes going up: length"), "Wall slashes going up: length", 0.1f, new ConfigDescription("x the length of the upward slashes (from their speed; at 1 at most about 22 cm, at 0.1 a couple of cm). Default 0.1. Live.", new AcceptableValueRange<float>(0.1f, 5f)));
            SlashUpDripLen = Config.Bind(Layout.S(W, "Wall slashes going up: streak down length"), "Wall slashes going up: streak down length", 0.1f, new ConfigDescription("x the length of the streak running down from where an upward slash stopped (at 1: a quarter to two thirds of a normal run). Live.", new AcceptableValueRange<float>(0.1f, 5f)));
            SlashUpShare = Config.Bind(Layout.S(W, "Wall slashes going up: share"), "Wall slashes going up: share", 0f, new ConfigDescription("Drops still going UP the wall when they land (the high ones) slash on upwards, short (gravity slows them), and their run starts from the slash end instead of curving off sideways: this share of them. Works also with the other slashes off. 0 = none. Live.", new AcceptableValueRange<float>(0f, 1f)));
            SlashUpFrom = Config.Bind(Layout.S(W, "Wall slashes going up: from upward speed (m/s)"), "Wall slashes going up: from upward speed (m/s)", 1f, new ConfigDescription("How fast a drop must still be going up the wall to slash up. Live.", new AcceptableValueRange<float>(0.2f, 10f)));
            SlashUpSplit = Config.Bind(Layout.S(W, "Wall slashes going up: fork (share)"), "Wall slashes going up: fork (share)", 0.5f, new ConfigDescription("This share of the upward slashes forks into 2-3 thinner ones. Live.", new AcceptableValueRange<float>(0f, 1f)));
            SlashUpDrip = Config.Bind(Layout.S(W, "Wall slashes going up: streak down from the end (share)"), "Wall slashes going up: streak down from the end (share)", 0.22f, new ConfigDescription("This share of the upward slashes has a short run down from where the slash stopped. Live.", new AcceptableValueRange<float>(0f, 1f)));
            SlashShare = Config.Bind(Layout.S(W, "Wall slashes: share"), "Wall slashes: share", 0f, new ConfigDescription("Fast drops hitting a wall slide on along their way (up, sideways, down) as a thin slash: this share of them. 0 = none. Live.", new AcceptableValueRange<float>(0f, 1f)));
SlashFrom = Config.Bind(Layout.S(W, "Wall slashes: from speed (m/s)"), "Wall slashes: from speed (m/s)", 0.5f, new ConfigDescription("A drop needs this much speed along the wall to slash. Live.", new AcceptableValueRange<float>(0.5f, 15f)));
SlashLen = Config.Bind(Layout.S(W, "Wall slashes: length"), "Wall slashes: length", 0.2f, new ConfigDescription("Sideways / downward slashes only (the upward ones: Wall slashes going up: length). x the length from its speed (fast = longer; going up, gravity makes them shorter). Live.", new AcceptableValueRange<float>(0.1f, 4f)));
SlashWidth = Config.Bind(Layout.S(W, "Wall slashes: width"), "Wall slashes: width", 0.2f, new ConfigDescription("How thick a slash is. Live.", new AcceptableValueRange<float>(0.2f, 4f)));
SlashSplit = Config.Bind(Layout.S(W, "Wall slashes: split into a feather (share)"), "Wall slashes: split into a feather (share)", 0.74f, new ConfigDescription("This share of slashes splits into 2-3 thinner slashes fanning out from the same spot. Live.", new AcceptableValueRange<float>(0f, 1f)));
SlashDrip = Config.Bind(Layout.S(W, "Wall slashes: drip down from the end (share)"), "Wall slashes: drip down from the end (share)", 0.5f, new ConfigDescription("This share of slashes has a run dripping down from where it ended. Live.", new AcceptableValueRange<float>(0f, 1f)));
SlashFromSource = Config.Bind(Layout.S(W, "Wall slashes: point away from where the blood came from"), "Wall slashes: point away from where the blood came from", 0.5f, new ConfigDescription("0 = along the drop's own way as it hit (gravity bends it down), 1 = straight away from the spot on the wall in front of where it was thrown from (the head, the wound). Live.", new AcceptableValueRange<float>(0f, 1f)));
SplitContact = Config.Bind(Layout.S(W, "Wall runs: split on contact (share)"), "Wall runs: split on contact (share)", 0f, new ConfigDescription("This share of runs splits into strands right where the blood hit the wall. 0 = none. Live.", new AcceptableValueRange<float>(0f, 1f)));
SplitStrands = Config.Bind(Layout.S(W, "Wall runs: split on contact: strands (most)"), "Wall runs: split on contact: strands (most)", 3f, new ConfigDescription("Up to this many strands from one contact (2 to this, the run is one of them). Live.", new AcceptableValueRange<float>(2f, 6f)));
SplitSpread = Config.Bind(Layout.S(W, "Wall runs: split on contact: spread"), "Wall runs: split on contact: spread", 0.5f, new ConfigDescription("How far apart the strands lean (sideways per down). Live.", new AcceptableValueRange<float>(0f, 2f)));
SplitLen = Config.Bind(Layout.S(W, "Wall runs: split on contact: strand length (x the run)"), "Wall runs: split on contact: strand length (x the run)", 0.8f, new ConfigDescription("How long the extra strands are against the run. Live.", new AcceptableValueRange<float>(0.1f, 2f)));
SplitLenVary = Config.Bind(Layout.S(W, "Wall runs: split on contact: strand length variation"), "Wall runs: split on contact: strand length variation", 0.5f, new ConfigDescription("0 = all as long, 1 = very different lengths. Live.", new AcceptableValueRange<float>(0f, 1f)));
RangeStretch = Config.Bind(Layout.S(W, "Setting ranges stretched (x)"), "Setting ranges stretched (x)", 4f, new ConfigDescription("The top of the slider of blood and gore size / amount / length / width / speed settings is this many times its old top (chances, shares, counts, caps and the general / performance / test settings keep theirs). 1 = the old ranges. Needs a game restart.", new AcceptableValueRange<float>(1f, 10f)));
RunFork = Config.Bind(Layout.S(W, "Wall runs: share that fork"), "Wall runs: share that fork", 0f, new ConfigDescription("This share of wall runs splits partway down: a thinner branch leaves at an angle. 0 = none. Live.", new AcceptableValueRange<float>(0f, 1f)));
CurveLen = Config.Bind(Layout.S(W, "Curved runs: length"), "Curved runs: length", 1f, new ConfigDescription("x the length of runs that come out curved (on top of the run length). Live.", new AcceptableValueRange<float>(0.05f, 4f)));
            CurveLenVary = Config.Bind(Layout.S(W, "Curved runs: length variety"), "Curved runs: length variety", 0f, new ConfigDescription("How much curved runs differ in length from each other: 0 = as the normal runs, 1 = each from 0.2x to 2x. Live.", new AcceptableValueRange<float>(0f, 1f)));
            CurveVariety = Config.Bind(Layout.S(W, "Curved runs: bend variety"), "Curved runs: bend variety", 0.7f, new ConfigDescription("How different each curved run is: its start angle, how sharp it turns (tight hook to long sweeping line). 0 = all the same shape (as before). Needs Curved runs on. Live.", new AcceptableValueRange<float>(0f, 1f)));
CurveOutward = Config.Bind(Layout.S(W, "Curved runs: point away from the splat centre"), "Curved runs: point away from the splat centre", 0.7f, new ConfigDescription("Curved runs start out away from the middle of their splat (a fan), instead of only along the drop's flight (all one way). 0 = the flight only (as before), 1 = straight out from the middle. Live.", new AcceptableValueRange<float>(0f, 1f)));
CurveStraight = Config.Bind(Layout.S(W, "Curved runs: share that run straight down"), "Curved runs: share that run straight down", 0.15f, new ConfigDescription("This share of the runs that would curve runs straight down instead. Live.", new AcceptableValueRange<float>(0f, 1f)));
ImpactLib = Config.Bind(Layout.S(W, "Impact builder impacts (made in the hit designer)"), "Impact builder impacts (made in the hit designer)", "Custom%20Impact:0,,1,1,0.2,0.35,0,1,1,0;3,,1,3,0.1,0.22,0.2,1,1,0;1,,4,9,0.04,0.09,0.45,0,1,0;4,,6,14,0.02,0.03,0.6,0,1,0;6,,1,1,0.12,0.3,0.15,1,0.35,0|Atsuko%20effect:", "Your own impacts (lists of splats) from the hit designer's Impact builder. One library for every calibre. Saved with the main presets.");
ImpactUses = Config.Bind(Layout.S(W, "Impact builder in use (made in the hit designer)"), "Impact builder in use (made in the hit designer)", "", "Where your own impacts are used (a body is hit, blood lands on the floor / a wall / the ceiling). Empty = nowhere. A calibre can use other ones (PER CALIBRE).");
DecalPicks = Config.Bind(Layout.S(W, "Splat pictures allowed (made in the hit designer)"), "Splat pictures allowed (made in the hit designer)", "", "Which pictures of the splat sheets each kind of splat may use. Written by the hit designer window (Splat picture sheets); empty = the built-in choice. A calibre can have its own (PER CALIBRE).");
CalibreOwnCfg = Config.Bind(Layout.S(W, "Calibre own settings (made in the hit designer)"), "Calibre own settings (made in the hit designer)", "", "Per calibre, its own values for any blood or gore setting (the rest follow the master settings). Written by the hit designer window (PER CALIBRE); empty = every calibre follows the master settings. Saved with the main presets and the calibre presets.");
CalibreCfg = Config.Bind(Layout.S(W, "Calibre multipliers (made in the hit designer)"), "Calibre multipliers (made in the hit designer)", "", "Per calibre, how much of the master settings it gets (x1 = same as master). Written by the hit designer window (PER CALIBRE); empty = every calibre follows the master settings. Saved with the main presets; calibre presets are files in BepInEx/config/Atsuko.BloodAndGore calibre presets.");
FlightPathsCfg = Config.Bind(Layout.S(W, "Flight paths (made in the flight path editor)"), "Flight paths (made in the flight path editor)", "", "Your own launch paths for the kinds of spray, drawn in the test range (hit designer window, Flight paths). Written by the editor; empty = the built-in flights everywhere. Saved with the profiles.");
            PathDrawKey = Config.Bind(Layout.S(W, "Test range path drawing key"), "Test range path drawing key", new KeyboardShortcut(KeyCode.F6, KeyCode.LeftShift), "In the test range, starts / stops drawing flight paths: aim where the drops should land, click to add a path (wheel = speed, shift + wheel = scatter, Backspace = last one off). The kind of spray is picked in the hit designer window (Flight paths). None = off.");
            ShiftKeys();
RangeLeftMortal = Config.Bind(Layout.S(W, "Test range left dummy dies from hits"), "Test range left dummy dies from hits", false, "On = the left (plain) dummy takes the real damage of every hit and dies like a scav would (head shot, enough body hits). Off = it does not die unless 'next hit kills' or a killing blow test. A dead one is replaced on clean up. Live.".Replace("'", ""));
            RangeRightMortal = Config.Bind(Layout.S(W, "Test range right dummy dies from hits"), "Test range right dummy dies from hits", false, "The same for the right (lines) dummy. Live.");
            RangeEvenLight = Config.Bind(Layout.S(W, "Test range: light every corner"), "Test range: light every corner", false, "A second set of lights in every corner and along the walls, plus low lights round the dummies from both sides and behind, so the whole range and the body are evenly lit. Off = the usual 5 lights. Live.");
            RangeEvenLight.SettingChanged += (_, __) => { try { TestRoom.EvenLight(); } catch { } };
            RangePictureFps = Config.Bind(Layout.S(W, "Hit designer picture: pictures per second"), "Hit designer picture: pictures per second", 15f, new ConfigDescription("While the hit designer is open in the test range, its picture draws the whole room and all its blood a second time, this many times a second (was always 30). Lower = less work for the graphics card; 0 = the picture stops (frozen). Live.", new AcceptableValueRange<float>(0f, 30f)));
            RangeModderTools = Config.Bind(Layout.S(W, "Hit designer: tools for mod makers"), "Hit designer: tools for mod makers", false, "Shows the 'Planted corpse' row in the hit designer's test page (a corpse laid down the way another mod would, wounded through the GoreApi). Only useful when making a mod that uses Blood & Gore. Live.");
            RangePictureBody = Config.Bind(Layout.S(W, "Test range picture shows your whole body"), "Test range picture shows your whole body", true, "The hit designer's picture draws you as the full third-person model (head, body, gear) instead of the first-person arms and legs. Your own view is unchanged. Live.");
            PictureBody.Hook();
            RangeRightClick = Config.Bind(Layout.S(W, "Test range right click opens the hit designer"), "Test range right click opens the hit designer", true, "In the test range with no weapon in hand, a right click opens the hit designer, and a right click closes it again (same as its key). Live.");
            RangeClickWhat = Config.Bind(Layout.S(W, "Test range left click does"), "Test range left click does", "Aim with the laser", new ConfigDescription("In the test range with no weapon in hand and the menu closed. Aim with the laser = a laser shows where you point, a left click fires the chosen bullet there. Run a test = no laser, a left click runs one of the ready made tests on the dummy; the mouse wheel picks which. The B key switches between the two. Only for the new menu, not in VR. Needs 'Test range left click fires a test'. Live.", new AcceptableValueList<string>("Aim with the laser", "Run a test")));
            RangeClickFire = Config.Bind(Layout.S(W, "Test range left click fires a test"), "Test range left click fires a test", true, "In the test range with no weapon in hand, a left click does the hit designer's Fire test (cleans up first), so the window need not be opened. Live.");
            RangeWorldMarks = Config.Bind(Layout.S(W, "Test range marks in the world"), "Test range marks in the world", false, "The coloured landing marks and flight paths of the hit designer are also drawn in the room itself (you see them while walking), not only in the window picture. Live.");
            KillDirOnly = Config.Bind(Layout.S(W, "Directional floor splats only from the killing blow"), "Directional floor splats only from the killing blow", false, "On = only blood from the shot that kills (and head blowouts) lands directional on the floor; every other hit leaves round splats and round drops there. Walls keep theirs. In Fika as a client the kill can be known up to a second late, so the floor blood of a hit may appear a little later. Works together with 'Directional splats on the floor'. Live.");
            RoundVariety = Config.Bind(Layout.S(W, "Varied turn and size for floor splats"), "Varied turn and size for floor splats", true, "Round drop splats get any turn, floor impacts (heavy splats with spines) are turned up to 35 degrees off the way they flew, and both get a wider spread of sizes, so the floor round a body looks less repetitive. Off = old look.");
            FleshAmbient = Config.Bind(Layout.S(W, "Flesh wound ambient light"), "Flesh wound ambient light", 1f, new ConfigDescription("How much of the scene ambient light (light probes) a flesh wound on a body gets. The wound now covers the light under it, so the face or cloth below no longer shows through. 0 = a plain grey ambient instead of the scene light.", new AcceptableValueRange<float>(0f, 3f)));
            SpurtSpeed = Config.Bind(Layout.S(W, "Head burst spurt speed"), "Head burst spurt speed", 1.8f, new ConfigDescription("How fast the short extra spurts out of a bursting head (Atsuko's Gore) are thrown, next to an arterial jet. Higher = a faster, harder flick (and the drops land farther).", new AcceptableValueRange<float>(0.2f, 4f)));
            SpurtTime = Config.Bind(Layout.S(W, "Head burst spurt length"), "Head burst spurt length", 0.25f, new ConfigDescription("How long each of those spurts pumps (x the time Gore asks for, 0.3-0.7 s). 0.25 = a quick 0.08-0.18 s flick.", new AcceptableValueRange<float>(0.1f, 2f)));
            Spray = Config.Bind(Layout.S(W, "Exit spray"), "Exit spray", true, "Drops fly out behind a through-and-through hit and land as stains (stretched when they hit at an angle).");
            SprayAmount = Config.Bind(Layout.S(W, "Spray amount"), "Spray amount", 1f, new ConfigDescription("", new AcceptableValueRange<float>(0.2f, 3f)));
            SprayReach = Config.Bind(Layout.S(W, "Spray reach"), "Spray reach", 1f, new ConfigDescription("", new AcceptableValueRange<float>(0.3f, 2.5f)));
            EntrySquirtOwn = Config.Bind(Layout.S(W, "Entry squirt: own amount and reach"), "Entry squirt: own amount and reach", false, "The small squirt out of the entry wound, back towards the shooter, gets its own two settings below (for every round; the per-calibre Quick scale still multiplies them). Off: it uses Spray amount and its built-in speed, as before.");
            EntrySquirtAmount = Config.Bind(Layout.S(W, "Entry squirt amount"), "Entry squirt amount", 1f, new ConfigDescription("x the drops of the entry squirt (needs 'Entry squirt: own amount and reach'). 0 = no entry squirt.", new AcceptableValueRange<float>(0f, 3f)));
            EntrySquirtReach = Config.Bind(Layout.S(W, "Entry squirt reach"), "Entry squirt reach", 1f, new ConfigDescription("x how fast and far the entry squirt drops fly back towards the shooter (needs 'Entry squirt: own amount and reach').", new AcceptableValueRange<float>(0.3f, 3f)));
            BoxDepth = Config.Bind(Layout.S(W, "Decal depth (m)"), "Decal depth (m)", 0.2f, new ConfigDescription("How far in front of / behind the surface each blood decal reaches (half). Too small and walls whose bullet collider is off the drawn wall show nothing; too big and blood bends round corners. The game uses 0.5.", new AcceptableValueRange<float>(0.03f, 0.6f)));
            HfxPictures = Config.Bind(Layout.S(W, "HollywoodFX pictures for stains and spatter"), "HollywoodFX pictures for stains and spatter", false, "Off by default (this mod's own blood pictures everywhere; HollywoodFX keeps its other effects). With HollywoodFX installed: stains and spatter behind hits use HollywoodFX's blood pictures (the game's wall / drip blood it replaces). Drops, runs, blades, pools and smears keep this mod's shapes (they need long pictures). Off: this mod's own pictures everywhere.");
            HfxDecalsOff = Config.Bind(Layout.S(W, "Turn off HollywoodFX stains and splatter"), "Turn off HollywoodFX stains and splatter", true, "With HollywoodFX installed and this mod on, HollywoodFX's own blood decals (its \"Wound Decals on Bodies\" and \"Blood Splatter on Environment\") are switched off, so the blood left on bodies and walls is only this mod's. HollywoodFX's sprays, squirts and arterial bleeds stay. Off: both are put back on. Next raid.");
            OwnStamps = Config.Bind(Layout.S(W, "Own splat pictures"), "Own splat pictures", true, "The spatter behind hits uses this mod's own splat sheets (large wall splats, medium splats, drop clusters, fine spray) and wins over the HollywoodFX pictures setting above. Off: as before. Next raid.");
            MediumSplats = Config.Bind(Layout.S(W, "Medium splat pictures"), "Medium splat pictures", false, "No effect any more (the newer pictures are always used).");
            FlipStamps = Config.Bind(Layout.S(W, "Flip splat tails"), "Flip splat tails", false, "Only if the long splats behind hits point back at the body instead of away from it: turns them round.");
            SpreadingSplats = Config.Bind(Layout.S(W, "Splats spread out"), "Splats spread out", true, "Splats from the sheets are drawn by this mod's own shader: they run out from where the blood hit over a tenth of a second, land wet and dry slowly, and drops that land leave impact splats (round or teardrop). Off: the game's decal draws them, at once. Next raid.");
            Splashes = Config.Bind(Layout.S(W, "Splash on landing"), "Splash on landing", false, "Heavy drops that land on a floor splash: a small crown of blood rises and tears apart, throwing satellite drops; into one of our pools they make a ripple.");
            SplashSize = Config.Bind(Layout.S(W, "Splash size"), "Splash size", 1f, new ConfigDescription("", new AcceptableValueRange<float>(0.3f, 2.5f)));
            HeadPourNeck = Config.Bind(Layout.S(W, "Head pour comes out of the neck"), "Head pour comes out of the neck", true, "Once the body lies still a head wound pours from deep inside the neck, out of its underside. Off = from the head opening as before.");
            HeadFountain = Config.Bind(Layout.S(W, "Head blowout drops round the body"), "Head blowout drops round the body", 1f, new ConfigDescription("Drops thrown up out of a blown head that land on the floor in a ring round the body, more on the far side. 0 = none, 1 = about 25-38 drops.", new AcceptableValueRange<float>(0f, 3f)));
            HeadBigSplats = Config.Bind(Layout.S(W, "Head blowout big floor splats"), "Head blowout big floor splats", 1f, new ConfigDescription("Heavy drops thrown almost straight up out of a blown head that come down as big splats from the large sheet, round his feet. 0 = none, 1 = 3-5 of them.", new AcceptableValueRange<float>(0f, 3f)));
            UnderSplat = Config.Bind(Layout.S(W, "Big splat under every hit"), "Big splat under every hit", 1f, new ConfigDescription("One heavy blob from every hit falls from the wound to the floor under him and lands as a splat from the large sheet. Size: 0 = none, 1 = about 16-30 cm across.", new AcceptableValueRange<float>(0f, 2f)));
            FloorImpacts = Config.Bind(Layout.S(W, "Floor impact pictures"), "Floor impact pictures", true, "Big blobs landing on the floor while still moving sideways (under hits, behind hits in the open, the main spatter close behind) use the floor impact pictures: a heavy pool where it hit and spines thrown on the way it went. Off: the radial large splats as before.");
            DripChance = Config.Bind(Layout.S(W, "Wall splats with painted drips"), "Wall splats with painted drips", 0.5f, new ConfigDescription("The drip pictures (their drips run down at the wall run speed) are used by the lower wall spatter and blobs hitting a wall; the main wall splat behind a hit never uses them. 0 = never (the lower wall spatter then uses the other splats).", new AcceptableValueRange<float>(0f, 1f)));
            LowerWall = Config.Bind(Layout.S(W, "Spatter on the lower wall behind hits"), "Spatter on the lower wall behind hits", 0f, new ConfigDescription("With a wall close behind a hit, clusters and drops thrown 12-40 degrees below the shot line, so the wall under the exit (down to the floor) gets blood too, not only the height of the wound. More the closer the wall. 0 = none, 1 = 2-4 clusters and 10-18 drops.", new AcceptableValueRange<float>(0f, 2f)));
            FloorSplatSize = Config.Bind(Layout.S(W, "Big floor splat size"), "Big floor splat size", 0.8f, new ConfigDescription("Size of all the big floor splats (under hits, behind hits in the open, head blowout drops, head on the floor) next to their wall size. 0.8 = a little smaller than on walls, 1 = the same size as on walls.", new AcceptableValueRange<float>(0.3f, 1.5f)));
            OpenFloorSplats = Config.Bind(Layout.S(W, "Big floor splats behind hits in the open"), "Big floor splats behind hits in the open", 1f, new ConfigDescription("With no wall close behind a hit, a few heavy blobs drop 0.4-1.5 m behind him and land as big splats from the large sheet (fewer as a wall gets near: then the wall gets the blood). 0 = none, 1 = 2-4 per hit, about 18-48 cm across.", new AcceptableValueRange<float>(0f, 2f)));
            HeadFloorSplat = Config.Bind(Layout.S(W, "Big splat where the head hits the floor"), "Big splat where the head hits the floor", 1f, new ConfigDescription("A body shot in the head: when the head hits the floor as he falls, a big splat from the large sheet there, drops thrown round it. Size: 0 = none, 1 = about 40-65 cm across.", new AcceptableValueRange<float>(0f, 2f)));
            HeadSpray = Config.Bind(Layout.S(W, "Head blowout spray"), "Head blowout spray", 1f, new ConfigDescription("Fast drops out of a blown head in a wide cone round the shot, some sideways and up: blood on near walls, door frames and furniture. 0 = none, 1 = about 18-28 drops.", new AcceptableValueRange<float>(0f, 3f)));
            ExitSpread = Config.Bind(Layout.S(W, "Exit spray spread"), "Exit spray spread", 1f, new ConfigDescription("How wide the blood out of an exit fans out round the shot line (exit spray, exit burst, open area plume). 1 = as before, 0.5 = a tight group, 2 = a wide fan. Each calibre can scale it (per-calibre settings: Spread). How far it flies: per-calibre Speed / reach.", new AcceptableValueRange<float>(0.1f, 3f)));
            Squibs = Config.Bind(Layout.S(W, "Wound bursts"), "Wound bursts", false, "A short burst of liquid blood at the wound for half a second (grows, then tears into strands and drops), in place of HollywoodFX's squibs. Big rounds and exits bigger.");
            SquibSize = Config.Bind(Layout.S(W, "Wound burst size"), "Wound burst size", 1f, new ConfigDescription("", new AcceptableValueRange<float>(0.3f, 2.5f)));
            MistClouds = Config.Bind(Layout.S(W, "Blood mist clouds"), "Blood mist clouds", false, "A red cloud of blood mist hangs in the air for a second or two after a hit (exits and big rounds more), in place of HollywoodFX's red puffs.");
            MistSize = Config.Bind(Layout.S(W, "Blood mist size"), "Blood mist size", 1f, new ConfigDescription("", new AcceptableValueRange<float>(0.3f, 2.5f)));
            MistBrightness = Config.Bind(Layout.S(W, "Blood mist brightness"), "Blood mist brightness", 1f, new ConfigDescription("Lower if the mist glows in dark places, higher if it looks black in daylight.", new AcceptableValueRange<float>(0.2f, 2f)));
            ReplaceGameBlood = Config.Bind(Layout.S(W, "Replace the game blood"), "Replace the game blood", true, "The game puts none of its own blood in the world any more: behind a hit on a living target this mod puts one of its own splats instead (and its wall runs); the game's spots under bleeding players are left out (this mod's drip trails do that). Off: the game's blood as before (darkened, see below).");
            BloodDries = Config.Bind(Layout.S(W, "Blood dries and darkens"), "Blood dries and darkens", false, "On = blood on floors, walls and bodies dries over time: it turns darker and duller, pools get a dark rim and cracks. Off = it all stays fresh red and wet for the whole raid. Takes effect at once.");
            DryTime = Config.Bind(Layout.S(W, "Drying time (x)"), "Drying time (x)", 1f, new ConfigDescription("How long blood takes to dry and darken. 1 = as before (drops about 1.5 min, runs 2 min, wounds and bodies 4 min, pools 5 min), 2 = twice as long, 0.5 = twice as fast. Takes effect at once, also on blood already there.", new AcceptableValueRange<float>(0.25f, 10f)));
            OldLighter = Config.Bind(Layout.S(W, "Old blood turns lighter"), "Old blood turns lighter", 0f, new ConfigDescription("As blood dries it turns paler and lighter (on the same clock as Drying time), on top of darkening or instead of it (with Blood dries and darkens off). 0 = off, 1 = fully light when dry.", new AcceptableValueRange<float>(0f, 1f)));
            DarkenGameBlood = Config.Bind(Layout.S(W, "Darken the game blood"), "Darken the game blood", true, "The game's own wall blood (behind hits on living targets) is drawn pure red; this darkens it to match this mod's blood. Next raid.");
            GameWall = Config.Bind(Layout.S(W, "Game wall blood behind every hit"), "Game wall blood behind every hit", true, "The game's own wall blood (what a living target leaves on the wall behind it) also behind every hit through a body, corpses and ragdolls too.");
            StreakTurn = Config.Bind(Layout.S(W, "Turn streaks a quarter"), "Turn streaks a quarter", false, "Only if runs and blades come out sideways (horizontal runs on walls): turns this mod's long blood pictures by 90 degrees.");
            Runs = Config.Bind(Layout.S(W, "Runs down walls"), "Runs down walls", true, "Big stains on walls run down; stains on ceilings drip onto the floor.");
            EdgeRuns = Config.Bind(Layout.S(W, "Blood runs over edges"), "Blood runs over edges", true, "Blood that reaches the edge of a plank, step or crate also runs down its side face (not only drips off), ending in a small pool below. Where a pool goes over an edge, a sheet of blood over it with drips of different lengths hanging down. Needs Runs down walls.");
            CurvedRuns = Config.Bind(Layout.S(W, "Curved runs"), "Curved runs", false, "On: a drop that hits a wall moving sideways starts its run that way and bends down (off by default).");
            ShaderRuns = Config.Bind(Layout.S(W, "Own shaders"), "Own shaders", true, "On: runs, pools and drops are drawn by this mod's own shaders (Atsuko.BloodFlow.bundle next to the DLL): runs grow down walls with a bead at the tip, pools spread as one wet liquid shape with a glossy rim and dry from the edge, drops land as splats or slashes with tails. Off: the old pictures. Next raid.");
            WallRunSpeed = Config.Bind(Layout.S(W, "Wall run speed"), "Wall run speed", 0.1f, new ConfigDescription("How fast runs go down walls and other steep faces, times Flow speed. 1 = as before (18-45 cm/s), 0.35 = 6-16 cm/s. They still slow down as they run out.", new AcceptableValueRange<float>(0.1f, 1.5f)));
            ShortRuns = Config.Bind(Layout.S(W, "Wall runs: mostly short"), "Wall runs: mostly short", true, "Most runs are short (2.5-8 cm almost half of them, 8-20 cm a third), long ones are rare (45-90 cm: 7 in 100). Run length still scales all of them. Off = 25-90 cm evenly as before.");
            RunLength = Config.Bind(Layout.S(W, "Run length"), "Run length", 1f, new ConfigDescription("", new AcceptableValueRange<float>(0.3f, 3f)));
            Drips = Config.Bind(Layout.S(W, "Drip trails"), "Drip trails", true, "The bleeding leave drops on the ground (more and bigger than the game's own).");
            DripsSelf = Config.Bind(Layout.S(W, "Drip trails from yourself"), "Drip trails from yourself", true, "Also under you when you bleed.");
            DripRate = Config.Bind(Layout.S(W, "Drip trail: how many drops"), "Drip trail: how many drops", 1f, new ConfigDescription("How often the bleeding drip (x). 1 = as before (heavy bleed a drop every 0.25-0.6 s, light every 0.6-1.4 s), 2 = twice as many = a thicker trail to follow, 0.3 = only now and then. 0 = no drips.", new AcceptableValueRange<float>(0f, 5f)));
            DripSize = Config.Bind(Layout.S(W, "Drip trail: drop size"), "Drip trail: drop size", 1f, new ConfigDescription("Size of the drops from bleeding (x). 1 = as before (about 1-2.5 cm).", new AcceptableValueRange<float>(0.3f, 3f)));
            DripSpread = Config.Bind(Layout.S(W, "Drip trail: spread"), "Drip trail: spread", 0f, new ConfigDescription("Trail drops land up to this far (m) round the spot under the wound instead of right under it: a wider, more scattered trail. 0 = as before.", new AcceptableValueRange<float>(0f, 0.4f)));

            MaxDistance = Config.Bind(Layout.S(P, "Distance"), "Distance", 60f, new ConfigDescription("Metres. Hits and bodies farther from you get nothing from this mod.", new AcceptableValueRange<float>(15f, 200f)));
            ScopeOn = Config.Bind(Layout.S(P, "Longer distance in scopes"), "Longer distance in scopes", true, "While you look through a magnified scope, hits and bodies inside the scope picture get blood up to Distance in scopes. Places that got it keep it for Scope distance kept (s) after you lower the scope. Everything outside the scope stays at Distance.");
            ScopeDistance = Config.Bind(Layout.S(P, "Distance in scopes"), "Distance in scopes", 300f, new ConfigDescription("Metres, only inside a magnified scope picture.", new AcceptableValueRange<float>(60f, 1000f)));
            ScopeKeep = Config.Bind(Layout.S(P, "Scope distance kept (s)"), "Scope distance kept (s)", 30f, new ConfigDescription("How long a scoped place keeps the longer distance after you stop scoping (pools, gushes go on).", new AcceptableValueRange<float>(0f, 120f)));
            SimDistant = Config.Bind(Layout.S(P, "Simulated distant blood"), "Simulated distant blood", true, "Hits farther than Distance (fights between bots far away) only have their wounds written down, which costs almost nothing. When you come within Distance the bodies get those wounds, bleed and make pools. Blood that would have sprayed onto walls during the fight is not made.");
            WarmShaders = Config.Bind(Layout.S(P, "Warm up shaders while loading"), "Warm up shaders while loading", true, "While the raid loads, every blood and gore material is drawn once off screen, so the graphics card sets its shaders up then and not on the first kill. Adds a fraction of a second to the loading.");
            StampsPerFrame = Config.Bind(Layout.S(P, "Body paints per frame"), "Body paints per frame", 8, new ConfigDescription("Most blood stamps painted on bodies in one frame (each is a few small GPU draws). The rest wait.", new AcceptableValueRange<int>(1, 12)));
            SprayFrameMs = Config.Bind(Layout.S(P, "Spray: work per frame (ms)"), "Spray: work per frame (ms)", 2f, new ConfigDescription("Time per frame for tracing flying drops and landing them (half each). A big burst past it carries on next frame (marks land a frame or a few later). 0 = counts only, as before.", new AcceptableValueRange<float>(0f, 20f)));
            BatchFlights = Config.Bind(Layout.S(P, "Spray: trace drops on worker threads"), "Spray: trace drops on worker threads", true, "Perf: the rays of flying drops are cast in one batch on other CPU cores (sent after the mod's update, read the same frame), instead of one by one on the main thread. Same landings. Off = one by one, as before.");
            PaintFrameMs = Config.Bind(Layout.S(P, "Body paint: work per frame (ms)"), "Body paint: work per frame (ms)", 1.5f, new ConfigDescription("Time per frame for painting blood onto bodies; past it the rest wait for the next frame (at least one stamp a frame). Body paints per frame still caps the count. 0 = count only.", new AcceptableValueRange<float>(0f, 20f)));
            OffScreenSlow = Config.Bind(Layout.S(P, "Off-screen bodies update slowly"), "Off-screen bodies update slowly", true, "Bodies outside your view (and more than 3 m away) move their wounds 4 times a second instead of every frame, like far bodies. Drips and trickles go on as usual.");
            CorpseShadowFar = Config.Bind(Layout.S(P, "Corpse shadows up to (m)"), "Corpse shadows up to (m)", 15f, new ConfigDescription("Dead bodies farther than this cast no shadow (the game draws every corpse into the shadow map, also ones behind you). 0 = leave shadows alone.", new AcceptableValueRange<float>(0f, 200f)));
            SmallGearFar = Config.Bind(Layout.S(P, "Hide small gear on corpses beyond (m)"), "Hide small gear on corpses beyond (m)", 25f, new ConfigDescription("On dead bodies farther than this, gear pieces smaller than Small gear size (pouches, attachments, patches) are not drawn; the body, clothes and hands always are. 0 = never hide.", new AcceptableValueRange<float>(0f, 200f)));
            SmallGearSize = Config.Bind(Layout.S(P, "Small gear size (m)"), "Small gear size (m)", 0.25f, new ConfigDescription("The biggest size (longest side) a corpse gear piece may have to be hidden far away.", new AcceptableValueRange<float>(0.05f, 0.6f)));
            HideOccluded = Config.Bind(Layout.S(P, "Hide dead bodies behind walls"), "Hide dead bodies behind walls", true, "Performance: a dead body that no ray can reach from where you are, where you are about to be (Look ahead) or where you could lean / peek (Peek reach) is not drawn at all (body, clothes, gear, its gore). It is shown again the moment any ray sees it. The game draws every body in the view cone even behind walls; with many corpses this is the biggest cost. Shadows of hidden bodies go too.");
            HideMinDist = Config.Bind(Layout.S(P, "Hide behind walls: not closer than (m)"), "Hide behind walls: not closer than (m)", 8f, new ConfigDescription("Bodies nearer than this are never hidden.", new AcceptableValueRange<float>(3f, 40f)));
            HideLookAhead = Config.Bind(Layout.S(P, "Hide behind walls: look ahead (s)"), "Hide behind walls: look ahead (s)", 0.5f, new ConfigDescription("Also looks from where you will be this long from now at your current speed (rounding a corner shows the bodies early). 0 = off.", new AcceptableValueRange<float>(0f, 1.5f)));
            HideDelay = Config.Bind(Layout.S(P, "Hide behind walls: hide after (s)"), "Hide behind walls: hide after (s)", 1f, new ConfigDescription("A body must stay out of sight this long before it is hidden (shown at once).", new AcceptableValueRange<float>(0.2f, 5f)));
            HideSideReach = Config.Bind(Layout.S(P, "Hide behind walls: peek reach (m)"), "Hide behind walls: peek reach (m)", 0.6f, new ConfigDescription("Also looks from this far left, right and a bit above your eye (leaning, peeking, head moves).", new AcceptableValueRange<float>(0f, 1.5f)));
            BehindWalls = Config.Bind(Layout.S(P, "Bodies behind walls count as out of view"), "Bodies behind walls count as out of view", true, "A body hidden from you by a wall (a few rays from your eye, 3 times a second) is treated like one out of view: its wounds move 4 times a second, it starts no new trickles, and the insides of its holes are not drawn. Walls do not stop the game drawing bodies, so this saves our share of the cost of bodies behind walls.");
            OffViewTrickles = Config.Bind(Layout.S(P, "Dead bodies out of view keep trickling"), "Dead bodies out of view keep trickling", false, "Off = a dead body outside your view (Off-screen angle) starts no new blood trickles down its skin until you look at it again (each trickle step repaints the body). On = as before.");
            OffScreenAngle = Config.Bind(Layout.S(P, "Off-screen angle (degrees)"), "Off-screen angle (degrees)", 70f, new ConfigDescription("How far from where you look (the middle of the view) a body counts as on screen, plus a body-sized margin. Keep it wider than half the headset's view.", new AcceptableValueRange<float>(45f, 120f)));
            LeftoverCap = Config.Bind(Layout.S(P, "Leftover stains kept"), "Leftover stains kept", 2000, new ConfigDescription("When a splat is overwritten (the oldest go first) a plain cheap stain is left where it was, so places you come back to still look bloody. How many are kept (the oldest go first). 0 = none. Next raid.", new AcceptableValueRange<int>(0, 30000)));
            LeftoverSmall = Config.Bind(Layout.S(P, "Leftover stains: share of small drops"), "Leftover stains: share of small drops", 0.125f, new ConfigDescription("Big wall / floor splats always leave a leftover stain; small drops only this share of them (so a cluster keeps a few marks).", new AcceptableValueRange<float>(0f, 1f)));
            CrowdLimit = Config.Bind(Layout.S(P, "Blood layers on one spot"), "Blood layers on one spot", 100, new ConfigDescription("At most this many blood decals (splats, stains, drops, runs, smears...) are drawn on one 25 cm spot; more on the same spot are left out (it is soaked already). Hundreds of shots on one place stacked hundreds, and up close the graphics card drew every pixel there hundreds of times. Body blood and pools are not limited. 0 = no limit (as before). New blood.", new AcceptableValueRange<int>(0, 100)));
            Atsuko.Gore.Plugin.MergeInsides = Config.Bind(Layout.S(P, "Merge the insides of still bodies"), "Merge the insides of still bodies", true, "Performance: an opened chest holds about 45 rib and organ pieces, each drawn on its own with a shadow; 50 blown open bodies cost about two thirds of the frame rate. On: once such a body is left alone for a moment its pieces are drawn as a few merged meshes without shadows (same look); the real pieces come back at once when it is hit, blasted, cut or wobbles. Off: always the separate pieces.");
            Atsuko.Gore.Plugin.MergePieces = Config.Bind(Layout.S(P, "Merge stumps and cut faces of still bodies"), "Merge stumps and cut faces of still bodies", true, "Performance: every stump, cut face and the bone in it is drawn on its own (about 1,000 separate pieces with 50 blown-up bodies). On: once they have lain still for 2 s, the ones close together are drawn as a few merged meshes (same look); a piece that moves, is cut again or removed brings the real pieces back at once. Off: always the separate pieces.");
            Atsuko.Gore.Plugin.GoreShadows = Config.Bind(Layout.S(P, "Gore pieces cast shadows"), "Gore pieces cast shadows", false, "Performance: hanging guts, heads, head chunks, flying pieces and severed limbs with their clothes cast a shadow. Off: none of them does (with many blown-up bodies about 3 ms a frame less on a test PC; their shadows on the floor are gone). Switched on again, every piece gets its shadow back.");
            Atsuko.Gore.Plugin.HoledBodyShadows = Config.Bind(Layout.S(P, "Bodies with holes cast shadows"), "Bodies with holes cast shadows", true, "Performance: bodies with shader holes (the ones the holes are cut into) cast a shadow as always. Off: they cast none (with many shot bodies about 3 ms a frame less on a test PC; the bodies then have no shadow on the floor). Bodies without holes keep theirs.");
            Atsuko.Gore.Plugin.FreezeBodies = Config.Bind(Layout.S(P, "Freeze still bodies"), "Freeze still bodies", true, "Performance: a dead body that has lain still for 2 s is drawn from a frozen copy of its skinned meshes instead of being skinned again every frame. It looks the same; it wakes at once when it moves, is hit, cut or looted. Costs graphics memory (about 2-4 MB a body). Off: every body skinned every frame, as before. Live.");
            Atsuko.Gore.Plugin.FreezeMax = Config.Bind(Layout.S(P, "Freeze still bodies: most bodies"), "Freeze still bodies: most bodies", 60, new ConfigDescription("How many still bodies are frozen at once at most (graphics memory: about 2-4 MB each). Bodies past 150 m are not frozen.", new AcceptableValueRange<int>(5, 200)));
            PerfCheckRun = Config.Bind(Layout.S(P, "Performance check: run now"), "Performance check: run now", false, "Tick it where the game feels slow, then stand still and look the same way for about 55 s. Blood & Gore switches its wall / floor blood, its body shader (shader holes), the blood paint on bodies, the solid insides and its gore pieces off in turn for a few seconds each and measures the frame time, then puts everything back. The result shows as a message and in the log. It unticks itself.");
            CrowdCombine = Config.Bind(Layout.S(P, "Soaked spots: new blood erases older layers (old way)"), "Soaked spots: new blood erases older layers (old way)", false, "Off = a spot that already has 'Blood layers on one spot' keeps all of its blood; a new big splat there is left out and a few small drops land instead (up to 6 more per spot), and nothing elsewhere disappears for it. On = the new blood erases the oldest layer it covers (that blood visibly vanished, as the new picture is ragged).");
            SlimBoxes = Config.Bind(Layout.S(P, "Slim decal boxes"), "Slim decal boxes", true, "Each blood decal is a box the graphics card shades everywhere it covers on screen, even where the picture is empty. Before, a 5 cm drop had a box reaching 'Decal depth' (20 cm) in front of and behind the wall: up close a tall column many times its spot. Now a box is about as deep as the decal is wide (at least 'Slim decal boxes: least depth'). Turn off if blood goes missing on some walls. New blood.");
            SlimMin = Config.Bind(Layout.S(P, "Slim decal boxes: least depth (m)"), "Slim decal boxes: least depth (m)", 0.06f, new ConfigDescription("The shallowest a slim box gets (half depth, m). Raise it if small drops go missing on some walls or floors (the wall you hit can sit a few cm off the wall you see).", new AcceptableValueRange<float>(0.02f, 0.3f)));
            TightStamps = Config.Bind(Layout.S(P, "Tight splat boxes"), "Tight splat boxes", true, "A splat picture fills only about a tenth of its square; its decal box now covers only the part with blood in it (plus a small margin), so the graphics card shades 25-43% less around each splat. Looks the same. Turn off if splat edges look cut. New blood.");
            MaxStains = Config.Bind(Layout.S(P, "Stains kept"), "Stains kept", 1000, new ConfigDescription("Per kind (stains, drops). The oldest go first. Next raid.", new AcceptableValueRange<int>(50, 2000)));

            OwnShapes.SettingChanged += (_, __) => World.ApplyShapes();
            HfxPictures.SettingChanged += (_, __) => World.ApplyShapes();
            HfxDecalsOff.SettingChanged += (_, __) => HfxDecals();
            Enabled.SettingChanged += (_, __) => HfxDecals();
            Brightness.SettingChanged += (_, __) => { Tex.Remake(); World.SetBrightness(); };
            LoadShader();

            var h = harmony = new Harmony("atsuko.bloodflow");
            Patch(h, typeof(EffectsCommutator), nameof(EffectsCommutator.PlayHitEffect), new[] { typeof(Shot), typeof(PlayerHitInfo) }, nameof(Hooks.Hit));
            Patch(h, typeof(EffectsCommutator), nameof(EffectsCommutator.PlayKnifeHitEffect), new[] { typeof(DamageInfo) }, nameof(Hooks.Knife));
            Patch(h, typeof(Effects), "Awake", Type.EmptyTypes, nameof(Hooks.EffectsAwake));
            Patch(h, typeof(DeferredDecalRenderer), nameof(DeferredDecalRenderer.EmitBloodOnEnvironment), new[] { typeof(UnityEngine.Vector3), typeof(UnityEngine.Vector3) }, nameof(Hooks.EnvBlood));
            PatchPre(h, typeof(DeferredDecalRenderer), nameof(DeferredDecalRenderer.EmitBloodOnEnvironment), new[] { typeof(UnityEngine.Vector3), typeof(UnityEngine.Vector3) }, nameof(Hooks.EnvBloodPre));
            PatchPre(h, typeof(DeferredDecalRenderer), nameof(DeferredDecalRenderer.EmitBleeding), new[] { typeof(UnityEngine.Vector3), typeof(UnityEngine.Vector3) }, nameof(Hooks.BleedPre));
            try { h.Patch(AccessTools.Method(typeof(DeferredDecals.DeferredDecalRenderer), "DrawStaticDecals"), prefix: new HarmonyMethod(typeof(World), nameof(World.DrawStaticPre))); } catch (Exception e) { Log.LogWarning("[BloodFlow] empty decal meshes are still drawn (small cost): " + e.Message); }
            try
            {
                var dm = AccessTools.Method(typeof(EFT.InputSystem.InputManager), "DeliverInput");
                if (dm != null) h.Patch(dm, prefix: new HarmonyMethod(typeof(TestRoom), nameof(TestRoom.DeliverPre))); else Log.LogWarning("[Blood & Gore] InputManager.DispatchInput not found: the hit designer window cannot block game controls");
                var ad = AccessTools.Method(typeof(EFT.HealthSystem.ActiveHealthController), "ApplyDamage", new[] { typeof(EBodyPart), typeof(float), typeof(DamageInfo) });
                if (ad != null) h.Patch(ad, prefix: new HarmonyMethod(typeof(Dummy), nameof(Dummy.DamagePre))); else Log.LogWarning("[Blood & Gore] ActiveHealthController.ApplyDamage not found: the hit designer dummy can die");
                var kb = AccessTools.Method(typeof(EFT.Player), "OnBeenKilledByAggressor");
                if (kb != null) h.Patch(kb, prefix: new HarmonyMethod(typeof(Dummy), nameof(Dummy.KilledByPre)));
                var od = AccessTools.Method(typeof(EFT.Player), "OnDead", new[] { typeof(EDamageType) });
                if (od != null) h.Patch(od, finalizer: new HarmonyMethod(typeof(Dummy), nameof(Dummy.OnDeadFinalizer)));
                foreach (var spn in new[] { "PlaySpeechFromTime", "Say" })
                    foreach (var spm in AccessTools.GetDeclaredMethods(typeof(EFT.Player)))
                        if (spm.Name == spn) { try { h.Patch(spm, prefix: new HarmonyMethod(typeof(Dummy), nameof(Dummy.SpeechPre))); } catch (Exception e) { Log.LogWarning("[Blood & Gore] dummy voice hook " + spn + ": " + e.Message); } }
                if (Dummy.Voice) { var ps = AccessTools.Method(typeof(EFT.Player), "PlaySpeechFromTime"); if (ps != null) h.Patch(ps, postfix: new HarmonyMethod(typeof(Dummy), nameof(Dummy.VoicePost))); }
                var vp = AccessTools.Method(typeof(EFT.Player), "VisualPass");
                if (vp != null) try { h.Patch(vp, finalizer: new HarmonyMethod(typeof(VisualPassGuard), nameof(VisualPassGuard.Fin))); } catch (Exception e) { Log.LogWarning("[Blood & Gore] VisualPass guard: " + e.Message); }
                var sd = AccessTools.Method(typeof(EFT.ClientGameWorld), "ShotDelegate");
                if (sd != null) h.Patch(sd, finalizer: new HarmonyMethod(typeof(Dummy), nameof(Dummy.ShotFinalizer)));
                var ma = AccessTools.Method(typeof(EFT.UI.MenuScreen), "Awake");
                if (ma != null) h.Patch(ma, postfix: new HarmonyMethod(typeof(Range), nameof(Range.MenuAwakePost))); else Log.LogWarning("[Blood & Gore] MenuScreen.Awake not found: no test range button in the main menu");
                var se = AccessTools.Method(typeof(EFT.HideoutPlayer), "OnGameSessionEnd");
                if (se != null) h.Patch(se, prefix: new HarmonyMethod(typeof(Range), nameof(Range.SessionEndPre))); else Log.LogWarning("[Blood & Gore] HideoutPlayer.OnGameSessionEnd not found");
                var dps = AccessTools.Method(typeof(EFT.HideoutPlayerOwner), "DecidePatrolStatus");
                if (dps != null) h.Patch(dps, prefix: new HarmonyMethod(typeof(Range), nameof(Range.PatrolPre))); else Log.LogWarning("[Blood & Gore] HideoutPlayerOwner.DecidePatrolStatus not found");
            }
            catch (Exception e) { Log.LogWarning("[Blood & Gore] input block patch: " + e.Message); }
            Log.LogInfo("[BloodFlow] ready");
            Quit.Init();
            Warmup.Start();
            try { Host.AddComponent<Atsuko.Gore.Plugin>(); }
            catch (Exception e) { Log.LogError("[Blood & Gore] Gore part did not start: " + e); }
            var copied = Config.Bind(Layout.S("Blood 0. About", "Settings copied from the old files"), "Settings copied from the old files", false, "Set by the mod once it has copied your settings from the old Atsuko's Blood Flow and Atsuko's Gore files (atsuko.bloodflow.cfg, atsuko.gore.cfg). Switch off and restart to copy them again (overwrites the values here).");
            if (!copied.Value) { Migrate.FromOldFiles(Config); copied.Value = true; Config.Save(); }
            NewDefaults.Apply(Config);
            try { Presets.Init(Config); } catch (Exception e) { Log.LogError("[Blood & Gore] presets: " + e); }
            ConfigOrder.Sort(Config);
        }

        private void LoadShader()
        {
            try
            {
                string path = System.IO.Path.Combine(Atsuko.BloodFlow.Spt5.PluginDir, "Atsuko.BloodAndGore.bundle");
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
                World.SplatAtlas = bundle.LoadAs<Texture2D>("Assets/Textures/SplatAtlas.png");
                Airborne.DropShader = Load(bundle, "BloodDrop");
                StreamTube.Shader = Load(bundle, "BloodStream");
                Squib.Shader = Load(bundle, "BloodSquib");
                Atsuko.BloodFlow.Mist.Shader = Load(bundle, "BloodMist");
                World.StampAtlas = bundle.LoadAs<Texture2D>("Assets/Textures/StampAtlas.png");
                World.ImpactAtlas = bundle.LoadAs<Texture2D>("Assets/Textures/ImpactAtlas.png");
                World.DripAtlas = bundle.LoadAs<Texture2D>("Assets/Textures/DripAtlas.png");
                World.StampShader = Load(bundle, "BloodStamp");
                World.RillShader = Load(bundle, "BloodRill");
                World.DragShader = Load(bundle, "BloodDrag");
                Crown.Shader = Load(bundle, "BloodCrown");
                World.GutTex = bundle.LoadAs<Texture2D>("Assets/Textures/FleshGut.png");
                World.MuscleTex = bundle.LoadAs<Texture2D>("Assets/Textures/FleshMuscle.png");
                World.RibTex = bundle.LoadAs<Texture2D>("Assets/Textures/FleshRibs.png");
                World.LungTex = bundle.LoadAs<Texture2D>("Assets/Textures/FleshLung.png");
                World.MuscleDarkTex = bundle.LoadAs<Texture2D>("Assets/Textures/FleshMuscleDark.png");
                World.RimTex = bundle.LoadAs<Texture2D>("Assets/Textures/RimTorn.png");
                World.RimPhotoTex = bundle.LoadAs<Texture2D>("Assets/Textures/RimPhoto.png");
                World.BootTex = bundle.LoadAs<Texture2D>("Assets/Textures/BootPrints.png");
                Log.LogInfo($"[BloodFlow] boot prints {World.BootTex != null}; flesh look pictures: dark muscle {World.MuscleDarkTex != null}, torn rim {World.RimTex != null}, photo rims {World.RimPhotoTex != null}");
                Log.LogInfo($"[BloodFlow] air drops {Airborne.DropShader != null}, smooth streams {StreamTube.Shader != null}, wound bursts {Squib.Shader != null}, mist clouds {Atsuko.BloodFlow.Mist.Shader != null}, splat sheets {World.StampAtlas != null}, impact sheets {World.ImpactAtlas != null}, wall drip sheet {World.DripAtlas != null}, spreading splats {World.StampShader != null}, landing splashes {Crown.Shader != null}; flesh pictures: gut {World.GutTex != null}, muscle {World.MuscleTex != null}, ribs {World.RibTex != null}, lung {World.LungTex != null}");
                Log.LogInfo($"[BloodFlow] shaders: runs {World.RunShader != null}, pools {World.PoolShader != null}, drops {World.SplatShader != null} (outlines {World.SplatAtlas != null}), wounds {World.WoundShader != null}, flesh {World.FleshShader != null}");
            }
            catch (Exception e) { Log.LogError("[BloodFlow] run shader not loaded: " + e.Message); }
        }

        private static Shader Load(AssetBundle b, string name)
        {
            var sh = b.LoadAs<Shader>("Assets/Shaders/" + name + ".shader");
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
        internal void DoUpdate() { long a = AllocMeter.Now(); long ah = AllocMeter.H(); try { UpdateInner(); } finally { AllocMeter.End(AllocMeter.PUpdate, a); AllocMeter.HEnd(AllocMeter.PUpdate, ah); } if (Enabled != null) AllocMeter.Tick(); }
        private void UpdateInner()
        {
            if (Enabled == null) return;
            CalOwn.Off();
            RangeWiden.Apply();
            { float hb = HeadNoSkull.Value ? 1f : 0f; if (hb != headBrainSet) { headBrainSet = hb; Shader.SetGlobalFloat("_FleshHeadBrain", hb); } }
            if (!Enabled.Value) { try { CorpseLod.RestoreAll(); } catch { } return; }
            try { HeadTest.Tick(); } catch (Exception e) { Log.LogWarning("[Head test] " + e.Message); }
            try { PerfCheck.Tick(); } catch (Exception e) { Log.LogWarning("[Blood & Gore] performance check: " + e.Message); PerfCheck.Abort(); }
            Blood.Tick();
        }

        internal void DoOnGUI() { CalOwn.Off(); long a = AllocMeter.Now(); long ah = AllocMeter.H(); if (Enabled != null && Enabled.Value) try { Range.OnGUI(); Designer.OnGUI(); } catch (Exception e) { Log.LogWarning("[Blood & Gore] hit designer window: " + e.Message); } AllocMeter.End(AllocMeter.PGui, a); AllocMeter.HEnd(AllocMeter.PGui, ah); }

        internal void DoLateUpdate() { long a = AllocMeter.Now(); long ah = AllocMeter.H(); try { LateInner(); } finally { AllocMeter.End(AllocMeter.PLate, a); AllocMeter.HEnd(AllocMeter.PLate, ah); } }
        private void LateInner()
        {
            if (Enabled == null) return;
            try { CorpseLod.Late(); } catch (Exception e) { Log.LogWarning("[BloodFlow] wall check batch: " + e.Message); }
            try { Airborne.Finish(); } catch (Exception e) { Log.LogWarning("[BloodFlow] drops in the air: " + e.Message); }
            KillTest.AirTest();
            try { Atsuko.BloodFlow.Spray.Late(); } catch (Exception e) { Log.LogWarning("[BloodFlow] drop ray batch: " + e.Message); }
        }

        static void ShiftKeys()
        {
            try
            {
                string mark = System.IO.Path.Combine(BepInEx.Paths.ConfigPath, "Atsuko.BloodAndGore.keys-shift.done");
                if (System.IO.File.Exists(mark)) return;
                int moved = 0;
                void One(ConfigEntry<KeyboardShortcut> e, KeyCode old)
                {
                    if (e == null) return;
                    var v = e.Value;
                    if (v.MainKey != old) return;
                    foreach (var _ in v.Modifiers) return;
                    e.Value = new KeyboardShortcut(old, KeyCode.LeftShift); moved++;
                }
                One(HitDesignerKey, KeyCode.F7); One(RangeWeaponKey, KeyCode.F8); One(RangeCleanKey, KeyCode.F9);
                One(RangeDummyKey, KeyCode.F10); One(RangeKillKey, KeyCode.F11); One(PathDrawKey, KeyCode.F6);
                System.IO.File.WriteAllText(mark, "Blood & Gore: plain F6-F11 keys moved to Shift+F6-F11 once (" + moved + " moved). Delete this file to run it again.");
                if (moved > 0) Log.LogInfo($"[Keys] {moved} hotkey(s) moved from plain F keys to Shift+F (F6 clashed with SAIN)");
            }
            catch (Exception e) { Log.LogWarning("[Keys] could not move the hotkeys to Shift: " + e.Message); }
        }
    }

    internal static class Hooks
    {
        internal static void Hit(Shot info, PlayerHitInfo playerHitInfo)
        {
            if (!Plugin.Enabled.Value || KillTest.Bare || KillTest.NoBlood) return;
            long am = AllocMeter.Now(); long amh = AllocMeter.H(); long ht = HookTime.Start();
            try { CalMods.ForShot(info); Blood.OnShot(info, playerHitInfo); }
            catch (Exception e) { Blood.Fault("hit", e); }
            try { Atsuko.Gore.GoreOps.MaybeSendBlood(info); }
            catch (Exception e) { Blood.Fault("hit sync", e); }
            try { if (info != null && BotShots.Of(info) < BotShots.Mode.Simple && info.HittedBallisticCollider.Is<BodyPartCollider>()) ImpactBuilder.OnBodyHit(info.HitPoint, info.Direction); }
            catch (Exception e) { Blood.Fault("hit", e); }
            finally { Spray.HitBody = null; Spray.ShotDir = UnityEngine.Vector3.zero; CalMods.Done(); AllocMeter.End(AllocMeter.PHits, am); AllocMeter.HEnd(AllocMeter.PHits, amh); HookTime.End("blood on hit", ht); }
        }

        internal static void Knife(DamageInfo info)
        {
            if (!Plugin.Enabled.Value) return;
            try { Blood.OnKnife(info); }
            catch (Exception e) { Blood.Fault("knife", e); }
            finally { Spray.HitBody = null; Spray.ShotDir = UnityEngine.Vector3.zero; CalMods.Done(); }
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

        internal static bool EnvBloodPre(UnityEngine.Vector3 position, UnityEngine.Vector3 normal)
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
        internal static bool BleedPre() => !Plugin.Enabled.Value || !Plugin.ReplaceGameBlood.Value;
        internal static int GameReplaced;

        internal static void EnvBlood(UnityEngine.Vector3 position, UnityEngine.Vector3 normal)
        {
            if (!Plugin.Enabled.Value || !Plugin.Runs.Value) return;
            try { Spray.OnStain(position, normal, UnityEngine.Random.Range(0.06f, 0.12f), 0.7f); }
            catch (Exception e) { Blood.Fault("wall blood", e); }
        }
    }
}
