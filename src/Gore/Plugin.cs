using System;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using Systems.Effects;
using UnityEngine;

namespace Atsuko.Gore
{
    // Atsuko's Gore (probe 0.1): holes torn out of bodies and limbs cut off, made from the characters' own meshes (a copy per body
    // with triangles taken out) plus flesh of this mod's own shader (gore.bundle: Atsuko/Gore/Flesh). No shader of the game's is replaced.
    // 0.1 has only the F12 tests; shots do nothing yet.
    public enum LaserShot { Hole, Cut, Pool, Open, BlowHead, HeadThrough }

    // 1.0.0: merged into Atsuko's Blood & Gore: no plugin of its own any more, a component the main plugin adds (its settings in the
    // same file, sections "Gore ...", the shared bundle)
    public class Plugin : MonoBehaviour
    {
        internal static ManualLogSource Log;
        internal static void Detail(string s) => Atsuko.BloodFlow.Plugin.Detail(s);
        internal static HarmonyLib.Harmony H;
        internal static ConfigEntry<bool> CutEdgePaint, HeadExplodeSkull;
        internal static ConfigEntry<float> HeadExplodePieces, InsideFar, WobbleAmt, WobbleTime, WobbleSpeed;
        internal static ConfigEntry<float> CutRunLength, CutEdgeWidth;
        internal static ConfigEntry<float> LimbSpotHits, LimbSpotSize, BigCutPunch, BigCutChance, BlastLimbChance;
        internal static ConfigEntry<int> BlastLimbMax;
        internal static ConfigEntry<bool> BlastLimbs, RagdollsOn, EspSupport;
        internal static ConfigEntry<int> RagdollMaxMoving;
        internal static ConfigEntry<float> RagdollAwake, RagdollShot, RagdollBlast, RagdollSettle, DismemberEase, ArmEase, LegEase, KillLimbChance, LimbKeep, BlastThrow;
        internal static ConfigEntry<bool> LimbPhysics, LimbAfterCut;
        internal static ConfigEntry<bool> HeadBurstByRound, HeadBlowOff, HeadGearOff, HeadChunks, TestHole, TestCut, LaserAim;
        internal static ConfigEntry<LaserShot> LaserDoes;
        internal static ConfigEntry<int> LightBuffer;
        internal static ConfigEntry<bool> CutLivingBig;
        internal static ConfigEntry<float> LimbFling, LimbFlingTime;
        internal static ConfigEntry<float> MinPunch, HeadBlowSize, HeadSnap, HeadExplodePush, HeadKillBurst, HeadShell, HeadKeep, HeadDepth, HeadPopDamage, HoleSize, BowlDepth, TestDelay, ShotHole, HeadOpenMin, HeadHole, LimbChance, GibLife, SkullScale, SkullUp, SkullForward, TorsoOpenMin, TorsoHole, PitStep, TorsoScale, TorsoUp, TorsoForward, CutEase, HelmetOffChance, FirstOpening, CutRough, PaintCutLevel, LimbCutLevel, LimbPaintReach, CutAtOnce, PaintMaxLevel, HeadFullFrom, HeadFullChance, LimbGashMin, LimbGashHits, LimbGashSize, BlastOpenChance, BlastOpenSize, BlastGibCount, RibBloodAmt, InsideSize, CutScale, PiecesEvery, PiecesMax, BlastPiecesMax, HalfChance, HalfWithin, HalfDirect, UpperWithin, UpperChance, GoreFrameMs;
        internal enum WoundMode { PaintOnly, CutOnly, PaintThenCut }
        internal static ConfigEntry<WoundMode> Wounds;
        internal static bool Cutting => Wounds != null && Wounds.Value != WoundMode.PaintOnly;
        internal static bool PaintFirst => Wounds != null && Wounds.Value == WoundMode.PaintThenCut;
        internal static ConfigEntry<bool> GearThrough;
        internal static ConfigEntry<bool> GearLater, GearThread, SkinThread;
        internal static ConfigEntry<float> PrepareRange;
        internal static ConfigEntry<bool> ReadAhead;   // perf branch
        internal static ConfigEntry<bool> KeepCutData;
        internal static ConfigEntry<float> GearReach;
        internal static ConfigEntry<bool> FullInsides, FromShots, Dismember, SolidHead, HoleRim, InsidePaint, InsidesWhole, MoreGuts, RibMeat, CleanCuts, HeadFull, SyncGore, HelmetShootOff, SyncRagdolls, SyncDeathFalls, SyncBlood, HalfOn, HalfRagdoll, UpperOn, DeadBlasts, LimbInsides, LimbGashes, BlastOpens, BlastGibs, HeadPop, CutThrough;
        internal static ConfigEntry<int> LimbGashMax, ChestOpenings, LobeMax, HoleExtMax;
        internal static ConfigEntry<bool> WoundLobes;
        internal static ConfigEntry<float> LobeEdge;
        internal static ConfigEntry<bool> HeadThrough;
        internal static ConfigEntry<float> HeadThroughChance, ThroughSize;
        internal static ConfigEntry<int> HeadFlaps, HeadSpurts, MaxHoles, MaxGibs, TorsoHits, RibHits, LimbHits;
        internal static Shader Flesh, BoneShader, HeadShader;
        internal static Shader BodyShader;   // 1.1.11 prototype: copy of the game's SMap_Decal body shader with shader holes (BodyCopy.cs)
        internal static ConfigEntry<bool> HeadShaderCuts;   // 1.1.24
        internal static ConfigEntry<bool> BodyCopyTest, ShaderHoles, MergeShaderHoles, PaintOutOfShaderHoles, GrowShaderHoles;
        float holeAt = -1f, cutAt = -1f;

        static BepInEx.Configuration.ConfigFile Config => Atsuko.BloodFlow.Plugin.Cfg;
        static ManualLogSource Logger => Atsuko.BloodFlow.Plugin.Log;

        // 1.0.33: the Fika headless host (no screen): no gore, no blood; only the gore sync relay and the helmet shoot-off (bots live here)
        internal static void HeadlessInit()
        {
            Log = Logger;
            const string S = "Gore 3. Shots";
            SyncGore = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Sync gore in Fika"), "Sync gore in Fika", true, "1.0.33: see the client's setting. On the headless host: passes the gore packets on.");
            SyncRagdolls = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Sync ragdolls in Fika"), "Sync ragdolls in Fika", true, "1.2.47 (user: ragdolls desynced after torso splits): in a Fika raid the machine that acts on a dead body (its player's shot push, a mod weapon cut, an explosion) sends the body's pose 10 times a second until it lies still; the other players' bodies follow it. Explosion gore on bodies (openings, limbs off, cut in half) is decided by one player and sent. Needs Sync gore in Fika, and this version on every player.");
            SyncDeathFalls = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Sync every death fall"), "Sync every death fall", true, "1.2.47: every body's fall after death is also sent (from one player, the first by profile id), so bodies lie in the same place for everyone. Off = only bodies someone shoots, cuts or blasts are synced.");
            SyncBlood = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Sync mod weapon blood in Fika"), "Sync mod weapon blood in Fika", true, "1.2.47 (user: no blood drops from the other player's hits): hits from mod weapons that make their own shots on one machine only (stakes, blades, beams) send their blood to the other players.");
            HelmetShootOff = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Helmets can be shot off"), "Helmets can be shot off", true, "1.0.33: a hit on a bot's helmet can knock it off (the host decides).");
            HelmetOffChance = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Helmet shot off chance"), "Helmet shot off chance", 0.15f, new ConfigDescription("1.0.33", new AcceptableValueRange<float>(0f, 1f)));
            var h = new HarmonyLib.Harmony("atsuko.gore");
            H = h;
            try { Atsuko.Gore.Helmets.Patch(h); } catch (System.Exception e) { Log.LogWarning("[Gore] helmets: " + e.Message); }
            InitFika();
            Log.LogInfo("[Blood & Gore] headless host: gore sync relay + helmet shoot-off only");
        }

        static void InitFika()
        {
            if (!BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("com.fika.core")) return;
            try { InitFikaInner(); } catch (System.Exception e) { Log.LogWarning("[Gore] Fika sync did not start: " + e.Message); }
        }
        static void InitFikaInner() { GoreNet.Init(); GoreSync.Fika = true; }

        private void Awake()
        {
            Log = Logger;
            const string T = "Gore 1. Tests";
            TestHole = Config.Bind(Atsuko.BloodFlow.Layout.S(T, "Test: hole where you look"), "Test: hole where you look", false, "Switch on, then look at a bot's body (alive or dead, 1-15 m away; closer is easier): after the delay below a hole is torn out where you look. Switches itself off.");
            TestCut = Config.Bind(Atsuko.BloodFlow.Layout.S(T, "Test: cut limb where you look"), "Test: cut limb where you look", false, "Switch on, then look at a bot's arm, leg or head: after the delay below it comes off there (the piece falls). Switches itself off.");
            TestDelay = Config.Bind(Atsuko.BloodFlow.Layout.S(T, "Test delay (s)"), "Test delay (s)", 3f, new ConfigDescription("Time to look away from this menu and at the body before a test happens.", new AcceptableValueRange<float>(0f, 10f)));
            HoleSize = Config.Bind(Atsuko.BloodFlow.Layout.S(T, "Hole size (m)"), "Hole size (m)", 0.05f, new ConfigDescription("Radius of the test hole.", new AcceptableValueRange<float>(0.02f, 0.15f)));
            BowlDepth = Config.Bind(Atsuko.BloodFlow.Layout.S(T, "Hole depth (share of its size)"), "Hole depth (share of its size)", 1.0f, new ConfigDescription("", new AcceptableValueRange<float>(0.3f, 2f)));
            LaserAim = Config.Bind(Atsuko.BloodFlow.Layout.S(T, "Laser aim (off hand)"), "Laser aim (off hand)", false, "A laser from your off hand: point it at a bot (alive or dead) and pull the off-hand trigger to make the test below there. The laser turns green on a body.");
            LaserDoes = Config.Bind(Atsuko.BloodFlow.Layout.S(T, "Laser trigger does"), "Laser trigger does", LaserShot.Open, "What the off-hand trigger makes where the laser points: a hole (size below), a cut limb, (Pool) a Blood Flow blood pool on the floor, (Open) what a big round does: the head or chest / belly torn open, an arm or leg off, or (BlowHead) the full head burst on the head pointed at (once per body), or (HeadThrough, 1.0.76) a clean hole through the head pointed at.");
            BodyCopyTest = Config.Bind(Atsuko.BloodFlow.Layout.S(T, "Test: own body shader (look check)"), "Test: own body shader (look check)", false, "1.1.11 PROTOTYPE: bodies, clothes and gear drawn with this mod's copy of the game's body shader. Switch on and off while looking at a body: it must look the same. Off gives the game material back.");
            ShaderHoles = Config.Bind(Atsuko.BloodFlow.Layout.S(T, "Test: shader holes instead of cuts"), "Test: shader holes instead of cuts", false, "1.1.11 PROTOTYPE (1.1.12: works on its own): holes on bodies and clothes are left out by the shader instead of cut into the mesh (no stutter). Since 1.1.14 limbs off, neck and head cuts and the half-head blow are done by the shader too.");
            HeadShaderCuts = Config.Bind(Atsuko.BloodFlow.Layout.S(T, "Shader holes: heads too"), "Shader holes: heads too", false, "1.1.24 (user: the head shader cutting does not work as intended): off = heads and necks are never cut by the shader; they keep paint wounds, the half-head blow and the whole head explode done the old way (mesh), also while shader holes are on. On = as 1.1.14-1.1.23 (head holes, half-head blow and head / neck cuts by the shader).");
            GrowShaderHoles = Config.Bind(Atsuko.BloodFlow.Layout.S(T, "Shots inside a shader hole grow it"), "Shots inside a shader hole grow it", true, "1.1.17: a shot inside an opening already there makes no new hole; that opening grows to cover the new tear (one hole, one outline, no holes stacked on each other). Was part of Join shader holes that touch in 1.1.15.");
            MergeShaderHoles = Config.Bind(Atsuko.BloodFlow.Layout.S(T, "Join shader holes that touch"), "Join shader holes that touch", true, "1.1.15 (on again: the user likes the stretching; the see-through trouble was the paint changes, not this; since 1.1.17 only the joining, growing is its own switch): a shot touching holes next to it stretches toward them, so they join into one torn opening with a single outline (a hit between two holes joins all three). Holes further apart keep their strips of cloth.");
            PaintOutOfShaderHoles = Config.Bind(Atsuko.BloodFlow.Layout.S(T, "Keep wound paint out of shader holes"), "Keep wound paint out of shader holes", false, "1.1.16, off by default since 1.1.18 (the painted flesh pictures ARE most of the ribs and guts you see through a hole; without them the holes showed the inside of the clothes): the painted wounds of shots no longer land on what you see through a shader hole (ribs, organs, the layer under the clothes); the painted torn rim round the hole stays. Off = as 1.1.15.");
            const string S = "Gore 3. Shots";
            FromShots = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Gore from shots on the dead"), "Gore from shots on the dead", true, "Hits on dead bodies (also ragdolls, and the killing shot) tear holes: a small one where the round goes in, a bigger one where it comes out. A big hit on the head opens it.");
            ShotHole = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Shot hole size (m)"), "Shot hole size (m)", 0.02f, new ConfigDescription("Radius of an entry hole from a 7.62 round at full speed (others scale with calibre and speed); exits are 1.5x.", new AcceptableValueRange<float>(0.008f, 0.06f)));
            HeadOpenMin = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Head opens from (strength)"), "Head opens from (strength)", 0.9f, new ConfigDescription("How strong a head hit must be to open the head (calibre x speed: 5.45 about 0.9, 7.62x39 about 1.2, 9 mm pistol about 1.0, buckshot pellets about 1.1, slugs 1.6+). Higher = only big rounds.", new AcceptableValueRange<float>(0.5f, 2f)));
            HeadHole = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Head opening size (m)"), "Head opening size (m)", 0.06f, new ConfigDescription("Radius of the opening in the head (grows a little with a stronger round; about 0.8x this for most rifle rounds).", new AcceptableValueRange<float>(0.03f, 0.1f)));
            TorsoOpenMin = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Chest / belly opens from (strength)"), "Chest / belly opens from (strength)", 0.85f, new ConfigDescription("How strong a hit on a dead chest or belly must be to count towards tearing it open (ribs and organs show and fly out). Strength follows the bullet energy: 5.45 about 0.92, 5.56 about 1.0, 7.62x39 about 1.05, 7.62x51 / 54R about 1.25, pistols about 0.65 (or the weakest-round setting). 1.0.8: was 1.15 (only full rifle rounds ever opened one). Weaker hits make plain holes.", new AcceptableValueRange<float>(0.5f, 2.5f)));
            TorsoHole = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Chest / belly opening size (m)"), "Chest / belly opening size (m)", 0.075f, new ConfigDescription("", new AcceptableValueRange<float>(0.04f, 0.14f)));
            TorsoHits = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Chest / belly opens after (hits in one place)"), "Chest / belly opens after (hits in one place)", 3, new ConfigDescription("How many hits within about 12 cm of each other a dead chest or belly takes before it tears open (a shotgun's pellets count each). Before that, plain holes.", new AcceptableValueRange<int>(1, 12)));
            RibHits = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Wound grows after (hits in one place)"), "Wound grows after (hits in one place)", 5, new ConfigDescription("1.0.11: hits INTO an opened chest / belly before it starts growing (until then the ribs and organs just show; divided by Cutting ease). How many hits in that same place before each further hit there shoots the wound wider and deeper: ribs, organs and flesh shot away bit by bit (bone shards and bits of gut fly out). Until then the ribs and organs only show.", new AcceptableValueRange<int>(1, 20)));
            PitStep = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Wound grows per hit (m)"), "Wound grows per hit (m)", 0.015f, new ConfigDescription("How much bigger (radius) each hit makes the wound inside the chest (a strong round a bit more, a weak one less). It stops before the back.", new AcceptableValueRange<float>(0.005f, 0.06f)));
            Dismember = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Limbs come off"), "Limbs come off", true, "0.9.0: arms and legs come off where they were hit, with torn stumps (skin edge, fat, muscle, the broken bone sticking out): after many shots on one spot, now and then from a really big round, and from explosion kills. Off: never (the laser Cut test still cuts).");
            LimbSpotHits = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Limb comes off after (shots on one spot)"), "Limb comes off after (shots on one spot)", 30f, new ConfigDescription("0.9.0 (user): how much shooting one spot of a dead arm or leg takes before it comes off. A 5.45 round counts 1, 7.62x39 about 1.5, 7.62x54R about 2.5, .338 about 5 (punch cubed); pistols count as the weakest round setting.", new AcceptableValueRange<float>(3f, 100f)));
            LimbSpotSize = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Limb spot size (m)"), "Limb spot size (m)", 0.08f, new ConfigDescription("How close shots must land to count as the same spot.", new AcceptableValueRange<float>(0.03f, 0.25f)));
            BigCutPunch = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Big rounds can take a limb from (punch)"), "Big rounds can take a limb from (punch)", 1.65f, new ConfigDescription("Rounds at least this strong (next to a 5.45 = 1: 7.62x54R about 1.35, .338 about 1.7, 12.7 about 2.2) can take a limb off at once.", new AcceptableValueRange<float>(1.2f, 3f)));
            BigCutChance = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Big round takes a limb (chance)"), "Big round takes a limb (chance)", 0.4f, new ConfigDescription("The chance each such big round on an arm or leg takes it off at once.", new AcceptableValueRange<float>(0f, 1f)));
            BlastLimbs = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Explosions tear limbs off"), "Explosions tear limbs off", true, "An explosion kill (grenade, mine, shell) tears arms and legs off, the ones nearest the blast most often; they fly away from it.");
            BlastLimbChance = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Explosion: limb torn off (chance)"), "Explosion: limb torn off (chance)", 0.6f, new ConfigDescription("The chance for each arm / leg part right at the blast (less further out, none past 6 m).", new AcceptableValueRange<float>(0f, 1f)));
            BlastLimbMax = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Explosion: limbs torn off at most"), "Explosion: limbs torn off at most", 2, new ConfigDescription("", new AcceptableValueRange<int>(0, 4)));
            const string DM = "Gore 7. Dismemberment (how easy)";
            DismemberEase = Config.Bind(Atsuko.BloodFlow.Layout.S(DM, "Dismemberment ease"), "Dismemberment ease", 1f, new ConfigDescription("0.9.4: one control for how easily arms and legs come off. 2 = twice as easy (half the shots on one spot, double the big-round and explosion chances), 0.5 = twice as hard. The detailed values stay in Gore 3. Shots.", new AcceptableValueRange<float>(0.1f, 10f)));
            ArmEase = Config.Bind(Atsuko.BloodFlow.Layout.S(DM, "Arms: ease"), "Arms: ease", 1.5f, new ConfigDescription("Extra ease for arms on top of the one above (arms are thinner than legs). 1 = same as legs.", new AcceptableValueRange<float>(0.1f, 5f)));
            LegEase = Config.Bind(Atsuko.BloodFlow.Layout.S(DM, "Legs: ease"), "Legs: ease", 1f, new ConfigDescription("Extra ease for legs on top of the one above.", new AcceptableValueRange<float>(0.1f, 5f)));
            KillLimbChance = Config.Bind(Atsuko.BloodFlow.Layout.S(DM, "Killing shot takes the limb (chance)"), "Killing shot takes the limb (chance)", 0.1f, new ConfigDescription("The chance the shot that kills, when it hits an arm or leg, takes it off at once (for a 5.45 round; stronger rounds more often, weaker less). Also scaled by the eases above. 0 = never.", new AcceptableValueRange<float>(0f, 1f)));
            LimbFling = Config.Bind(Atsuko.BloodFlow.Layout.S(DM, "Limb off: flung back first"), "Limb off: flung back first", 1f, new ConfigDescription("1.0.67 (user): a limb that comes off from a shot is first shoved hard back along the round (as the head snaps back before a burst), then torn off and keeps flying. 1 = about 6 m/s (more for big rounds). 0 = cut at once as before. Live.", new AcceptableValueRange<float>(0f, 3f)));
            LimbFlingTime = Config.Bind(Atsuko.BloodFlow.Layout.S(DM, "Limb off: fling time (s)"), "Limb off: fling time (s)", 0.1f, new ConfigDescription("1.0.67: how long the limb swings back before it tears off. Live.", new AcceptableValueRange<float>(0.02f, 0.4f)));
            LimbPhysics = Config.Bind(Atsuko.BloodFlow.Layout.S(DM, "Cut limbs use physics"), "Cut limbs use physics", true, "1.0.2: a limb that comes off is a real physics piece (it bounces, rolls, gets thrown by blasts) that does not snag on its own body. Off = the old scripted fall.");
            LimbKeep = Config.Bind(Atsuko.BloodFlow.Layout.S(DM, "Cut limbs keep physics (seconds)"), "Cut limbs keep physics (seconds)", 30f, new ConfigDescription("How long a cut limb stays a physics piece before it is frozen where it lies (also frozen once it has lain still for 3 s after this).", new AcceptableValueRange<float>(3f, 300f)));
            BlastThrow = Config.Bind(Atsuko.BloodFlow.Layout.S(DM, "Explosion throws limbs (speed)"), "Explosion throws limbs (speed)", 1f, new ConfigDescription("How hard a blast throws the limbs it tears off, away from the blast (1 = 4.5-9 m/s, harder the closer they were).", new AcceptableValueRange<float>(0.2f, 3f)));
            const string RG = "Gore 6. Ragdolls";
            RagdollsOn = Config.Bind(Atsuko.BloodFlow.Layout.S(RG, "Own ragdoll physics"), "Own ragdoll physics", true, "0.9.3: dead bodies stay loose longer instead of freezing after a second, shots push the part they hit, explosions throw bodies round them, and old bodies can still be moved.");
            EspSupport = Config.Bind(Atsuko.BloodFlow.Layout.S(RG, "Euphoria Style Physics support"), "Euphoria Style Physics support", false, "1.0.99: off (default) = this mod's own ragdoll physics always run, even with Euphoria Style Physics installed. On = with ESP installed our ragdoll physics step aside for it (it does the dying motion, pushes and settling) and bodies cut in half are taken over from it.");
            RagdollAwake = Config.Bind(Atsuko.BloodFlow.Layout.S(RG, "Body stays loose (seconds)"), "Body stays loose (seconds)", 10f, new ConfigDescription("How long a fresh body keeps moving freely before it may freeze (vanilla about 1 s). It also stays loose for 3 s after every push.", new AcceptableValueRange<float>(1f, 60f)));
            RagdollShot = Config.Bind(Atsuko.BloodFlow.Layout.S(RG, "Shot push"), "Shot push", 1f, new ConfigDescription("How hard a round pushes a dead body (by the round's energy). 0 = off. 1.0.67: also with Euphoria Style Physics (it only pushes bodies still dying), whatever Own ragdoll physics is set to.", new AcceptableValueRange<float>(0f, 4f)));
            RagdollBlast = Config.Bind(Atsuko.BloodFlow.Layout.S(RG, "Explosion push"), "Explosion push", 1f, new ConfigDescription("How hard an explosion throws the dead bodies and cut-off limbs round it. 1.0.67: with Euphoria Style Physics bodies dead for 3 s or more are thrown too (ESP only throws the ones the blast kills), whatever Own ragdoll physics is set to. 0 = off.", new AcceptableValueRange<float>(0f, 4f)));
            RagdollSettle = Config.Bind(Atsuko.BloodFlow.Layout.S(RG, "Settle energy"), "Settle energy", 0.4f, new ConfigDescription("When a body part counts as lying still, against the game's own value (1 = vanilla). Lower = bodies roll and slump a little longer before resting.", new AcceptableValueRange<float>(0.05f, 1f)));
            RagdollMaxMoving = Config.Bind(Atsuko.BloodFlow.Layout.S(RG, "Most moving bodies at once"), "Most moving bodies at once", 24, new ConfigDescription("1.0.94 (log: up to 234 corpse parts moving at once after blasts / firefights, each costs physics time every frame): past this many loose bodies, the farthest ones (never nearer than 15 m) that are almost still are frozen early. Bodies flying or sliding are never stopped. 0 = no limit.", new AcceptableValueRange<int>(0, 200)));
            LimbHits = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Limb comes off after (hits on it)"), "Limb comes off after (hits on it)", 3, new ConfigDescription("Not used since 0.9.0 (see Limb comes off after (shots on one spot)).", new AcceptableValueRange<int>(1, 12)));
            CutEase = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Cutting ease (cut mode)"), "Cutting ease (cut mode)", 1f, new ConfigDescription("1.0.9: how easily bodies open up in cut mode (Cut holes in bodies on). 2 = chests / bellies open with half the hits and half the strength, wounds grow twice as fast per hit; 0.5 = twice as hard.", new AcceptableValueRange<float>(0.25f, 4f)));
            CutThrough = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Chest / belly wounds go all the way through"), "Chest / belly wounds go all the way through", true, "1.0.9 (cut mode): every hit into an opened chest / belly shoots the wound wider AND deeper (as the head bowl), until it comes out of the back and you can see through. Off: it stops as a pit before the back.");
            HoleRim = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Torn flesh rim round holes (cut mode)"), "Torn flesh rim round holes (cut mode)", false, "1.0.15: On = each hole has a wide torn flesh lip lying out over the skin and clothes round it (the older look). Off = the flesh only just covers the cut edge.");
            InsidePaint = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Body insides are flesh (cut mode)"), "Body insides are flesh (cut mode)", true, "1.0.16: looking into a cut body you see flesh-red insides instead of through it (the body is drawn again inside out). Applies to bodies cut after it is turned on; turning it off hides it at once.");
            PiecesEvery = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Pieces out every (hits into a wound)"), "Pieces out every (hits into a wound)", 3f, new ConfigDescription("1.0.37 (with Ribs and guts stay whole off): a wound throws a real rib / organ piece out every this many hits that widen it (one piece, two for the biggest rounds). Divided by Cutting ease.", new AcceptableValueRange<float>(1f, 8f)));
            PiecesMax = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Pieces out at most (share of the body)"), "Pieces out at most (share of the body)", 0.3f, new ConfigDescription("1.0.37 (with Ribs and guts stay whole off): at most this share of a body's rib / organ pieces can be shot out; the rest always stays.", new AcceptableValueRange<float>(0.05f, 1f)));
            BlastPiecesMax = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Explosion: pieces out at most (share of the body)"), "Explosion: pieces out at most (share of the body)", 0.7f, new ConfigDescription("1.0.38 (with Ribs and guts stay whole off): a grenade / blast that tears the chest open blows the real rib and organ pieces behind the opening out (each opening a fifth to a third of them, more when close), up to this share of the body's pieces in all.", new AcceptableValueRange<float>(0.05f, 1f)));
            HalfOn = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Explosion: cut in half (experimental)"), "Explosion: cut in half (experimental)", true, "1.0.39 (user): a really close blast (or a direct hit from an impact grenade) can cut a body in half at the waist: the upper body flies off, guts and blood spill. Needs Dismemberment on.");
            HalfRagdoll = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Explosion: cut in half keeps both halves ragdolls"), "Explosion: cut in half keeps both halves ragdolls", true, "1.0.40 (user): the upper half stays a floppy ragdoll (the waist joint is let go and the skin split there). Off: the upper body comes off as one solid piece (1.0.39).");
            UpperOn = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Explosion: upper body blast"), "Explosion: upper body blast", true, "1.0.45 (user): a blast by the head / above the person takes the head and neck off and tears the top of the chest open towards the blast, instead of the side openings.");
            UpperWithin = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Explosion: upper body blast within (m)"), "Explosion: upper body blast within (m)", 1.2f, new ConfigDescription("1.0.45: how close to the head / neck the blast must be (and nearer the head than the pelvis).", new AcceptableValueRange<float>(0.3f, 3f)));
            UpperChance = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Explosion: upper body blast chance"), "Explosion: upper body blast chance", 0.7f, new ConfigDescription("1.0.45: chance at 0.5 m from the head, falling to 0.4x this at the limit; under 0.5 m it always happens.", new AcceptableValueRange<float>(0f, 1f)));
            HalfChance = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Explosion: cut in half chance"), "Explosion: cut in half chance", 0.25f, new ConfigDescription("1.0.46: base chance past a direct hit: 0.5 m out it is 2.4x this, falling to 1x at 'cut in half within', none past it; each failed close blast on a body adds 0.15 for the next one (up to 0.45). Direct hits use their own chance.", new AcceptableValueRange<float>(0f, 1f)));
            HalfDirect = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Explosion: cut in half chance on a direct hit"), "Explosion: cut in half chance on a direct hit", 0.85f, new ConfigDescription("1.0.42 (user): chance when the blast is under 0.5 m from the waist (an impact grenade / HEDP round on the body, a grenade at the feet).", new AcceptableValueRange<float>(0f, 1f)));
            HalfWithin = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Explosion: cut in half within (m)"), "Explosion: cut in half within (m)", 1.5f, new ConfigDescription("1.0.39: how close (from the waist) a blast must be for the cut-in-half chance.", new AcceptableValueRange<float>(0.3f, 3f)));
            DeadBlasts = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Explosions tear dead bodies further"), "Explosions tear dead bodies further", true, "1.0.39 (user): blasts near bodies that were already dead (not killed by it) open them more, throw more real rib / organ pieces out, tear limbs off and can cut them in half.");
            WobbleAmt = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Guts wobble"), "Guts wobble", 1f, new ConfigDescription("1.2.48: the guts and meat in an opened body, and the loose pieces of guts, meat and brain, wobble when the body is hit, pushed or lands. How far they swing: 0 = off, 1 = normal, 2 = rubbery. Cheap: the graphics card does it. Live.", new AcceptableValueRange<float>(0f, 3f)));
            WobbleTime = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Guts wobble: how long (s)"), "Guts wobble: how long (s)", 0.9f, new ConfigDescription("1.2.48: about how long a wobble goes on before it has died down. For new kicks.", new AcceptableValueRange<float>(0.2f, 3f)));
            WobbleSpeed = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Guts wobble: speed"), "Guts wobble: speed", 1f, new ConfigDescription("1.2.48: how fast it wobbles: lower = heavy and slow, higher = a quick jiggle. For new kicks.", new AcceptableValueRange<float>(0.3f, 3f)));
            InsidesWhole = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Ribs and guts stay whole (cut mode)"), "Ribs and guts stay whole (cut mode)", false, "1.0.19: chest / belly wounds still open, widen and go through as usual, but the ribs and organs inside are never cut away (no shards or gut bits out of them), so there is always something to see. Off: hits shoot the ribs and organs away with the wound; 1.0.37: the actual rib and organ pieces the wound reaches come out of the body and fly whole.");
            FullInsides = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Full ribcage / guts destruction (cut mode)"), "Full ribcage / guts destruction (cut mode)", false, "1.2.45: with Ribs and guts stay whole off, every rib and organ piece can be shot out: wounds keep growing past their usual size, every hit into a wound throws real pieces out (no Pieces out every / at most limits), and blasts empty out what is behind the opening. Keep shooting and the chest is hollowed out. Off: the usual limits, so most of the insides always stay.");
            BlastOpens = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Explosions open the chest (cut mode)"), "Explosions open the chest (cut mode)", true, "1.0.21: a blast kill (grenade, mine, shell) tears the torso open on the side facing the blast (front, side or back): two enormous cuts, chest and belly, showing the ribs and guts.");
            BlastOpenChance = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Explosion opening chance"), "Explosion opening chance", 1f, new ConfigDescription("1.0.21: chance a blast kill tears the torso open (any distance).", new AcceptableValueRange<float>(0f, 1f)));
            BlastOpenSize = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Explosion opening size"), "Explosion opening size", 1f, new ConfigDescription("1.0.21: size of blast openings (1 = two cuts of about 0.17-0.21 m radius, chest and belly, baring the side facing the blast).", new AcceptableValueRange<float>(0.5f, 2f)));
            CutEdgePaint = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Painted torn edge round openings (cut mode)"), "Painted torn edge round openings (cut mode)", true, "1.0.27: each chest / belly opening gets a painted edge (raw flesh, a fat line, torn skin), blood soaked into the clothes round it and runs of blood down from it. Openings close together share one edge. Applies to openings made after it is turned on.");
            CutEdgeWidth = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Torn edge width"), "Torn edge width", 1.3f, new ConfigDescription("1.0.29 (1.0.56: default 1.3, was 2): how wide the painted torn edge round an opening is (torn skin, fat line, raw flesh). 1 = the 1.0.27 width (thin, read as a blood stain from a distance). Live.", new AcceptableValueRange<float>(0.5f, 4f)));
            CutRunLength = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Opening blood run length"), "Opening blood run length", 1f, new ConfigDescription("1.0.27: how far the blood runs down from an opening (1 = up to about 0.3 m; explosion openings 1.3 times that).", new AcceptableValueRange<float>(0f, 2f)));
            CutEdgeWidth.SettingChanged += (_, __) => { try { Atsuko.BloodFlow.World.EdgeWidth(); } catch { } };
            BlastGibs = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Explosion openings throw pieces"), "Explosion openings throw pieces", true, "1.0.18: rib pieces, gut pieces, bone shards and meat fly out of a blast opening (cut mode).");
            BlastGibCount = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Explosion pieces amount"), "Explosion pieces amount", 1f, new ConfigDescription("1.0.23: how many pieces a blast opening throws (1 = about 16 to 30 per opening, two openings per blast kill; they count against Pieces at most).", new AcceptableValueRange<float>(0f, 3f)));
            GoreFrameMs = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Explosion gore: work per frame (ms)"), "Explosion gore: work per frame (ms)", 4f, new ConfigDescription("1.0.51 (small stutters on explosions): the heavy steps of a blast kill (openings, limbs off, cut in half, head + chest top) are spread over the next frames: after a step, the next one waits for a new frame once this much time is used. Each step itself still takes about 10-25 ms. Higher = all at once (bigger hitch), lower = more spread.", new AcceptableValueRange<float>(0f, 100f)));
            RibMeat = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Meat round the ribcage (cut mode)"), "Meat round the ribcage (cut mode)", true, "1.0.29: a thick layer of muscle between the skin and the ribs, the ribs half buried in it: the sides of a chest / belly opening show meat instead of an empty gap. Off: as before. New openings only.");
            SyncGore = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Sync gore in Fika"), "Sync gore in Fika", true, "1.0.33: in a Fika raid the gore from a player's shot (limbs off, openings, gashes, heads) is decided on the shooter's machine and sent to everyone, so all players see the same. Bots' shots are still decided on each machine. Needs this mod on the host too (a headless host only passes it on). Off: every machine decides by itself.");
            SyncRagdolls = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Sync ragdolls in Fika"), "Sync ragdolls in Fika", true, "1.2.47 (user: ragdolls desynced after torso splits): in a Fika raid the machine that acts on a dead body (its player's shot push, a mod weapon cut, an explosion) sends the body's pose 10 times a second until it lies still; the other players' bodies follow it. Explosion gore on bodies (openings, limbs off, cut in half) is decided by one player and sent. Needs Sync gore in Fika, and this version on every player.");
            SyncDeathFalls = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Sync every death fall"), "Sync every death fall", true, "1.2.47: every body's fall after death is also sent (from one player, the first by profile id), so bodies lie in the same place for everyone. Off = only bodies someone shoots, cuts or blasts are synced.");
            SyncBlood = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Sync mod weapon blood in Fika"), "Sync mod weapon blood in Fika", true, "1.2.47 (user: no blood drops from the other player's hits): hits from mod weapons that make their own shots on one machine only (stakes, blades, beams) send their blood to the other players.");
            HelmetShootOff = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Helmets can be shot off"), "Helmets can be shot off", true, "1.0.33: a hit on a bot's helmet can knock it off (it drops as an item that can be looted). In Fika the host decides.");
            HelmetOffChance = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Helmet shot off chance"), "Helmet shot off chance", 0.15f, new ConfigDescription("1.0.33: the chance a hit on a helmet knocks it off.", new AcceptableValueRange<float>(0f, 1f)));
            CleanCuts = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Clean cut edges"), "Clean cut edges", true, "1.0.31 (user: cuts looked very jagged): holes and openings in bodies, clothes and gear are cut along a smooth line through the mesh (triangles split where the edge crosses them) instead of dropping whole triangles. Heads keep the old cut. Off: as before.");
            GearThrough = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Cut through bulky gear"), "Cut through bulky gear", true, "1.0.72 (user: the wound's outline is cut but bulky gear still covers it): holes and openings also go through gear that stands well off the body (thick plate carriers, rigs with pouches, backpacks on a hit from behind), up to 'Bulky gear reach' out, and a bit wider, so the wound is seen. Off = only gear lying close on the body (about 8 cm) is cut. Helmets and head gear are never cut. Applies to new holes.");
            GearLater = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Cut gear in the next frames"), "Cut gear in the next frames", true, "1.0.90 (user: stutter while cutting): the hole in a vest, rig or backpack over a wound is made one or two frames after the hit instead of in the same frame (each was 20-60 ms there). Looks the same. Off = everything in the hit frame, as before.");
            GearThread = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Cut gear on a background thread"), "Cut gear on a background thread", true, "1.0.92 (log: refining + cutting were 77% of all cutting time): the gear holes made in the next frames are worked out on another CPU core and written when done (1-2 frames later), so heavy vests and rigs no longer stall the game. Needs Cut gear in the next frames. Off = as in 1.0.91.");
            SkinThread = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Cut skin on a background thread"), "Cut skin on a background thread", true, "1.0.93 (log: skin and clothes holes up to 76 ms, mostly the edge refining): the holes in skin and clothes are worked out on another CPU core and written 1-2 frames after the hit; blood and hit reactions stay at once, the flesh under the hole shows when the hole does. Off = as in 1.0.92.");
            PrepareRange = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Prepare bodies nearer than (m)"), "Prepare bodies nearer than (m)", 40f, new ConfigDescription("1.0.91 (log: the first hit on a body was 40-57 ms, later ones 6-8 ms): the meshes of bots this near are copied ahead, one per frame while nothing else gore is waiting, so the first hit does not have to. A body that goes 20 m further away uncut gets the game's meshes back. 0 = off (copied on the first hit, as before).", new AcceptableValueRange<float>(0f, 100f)));
            ReadAhead = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Read body meshes ahead"), "Read body meshes ahead", true, "Perf: a body mesh copied ahead also has its data read ahead (one a step), so its first wound writes faster on the main thread (log: first writes up to 7 ms, later ones 1.4-2.8). The new vertices of a background cut are blended on the background thread too. Off = only the copy is made ahead, as before.");
            KeepCutData = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Keep cut mesh data"), "Keep cut mesh data", true, "1.0.91: after a cut, the mesh's vertex data is kept (the last 32 meshes), so the next hit on it does not read the whole mesh back out of the game. Off = read every time, as before.");
            KeepCutData.SettingChanged += (a, b) => GoreMesh.KeepData = KeepCutData.Value;
            GoreMesh.KeepData = KeepCutData.Value;
            GearReach = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Bulky gear reach (m)"), "Bulky gear reach (m)", 0.5f, new ConfigDescription("1.0.72: with 'Cut through bulky gear' on, how far out from the body gear is still cut through.", new AcceptableValueRange<float>(0.1f, 0.5f)));
            CutRough = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Cut edge wobble"), "Cut edge wobble", 0.12f, new ConfigDescription("1.0.31: how far a clean cut's edge wanders off a circle (share of its radius). 0 = round holes.", new AcceptableValueRange<float>(0f, 0.4f)));
            FirstOpening = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "First opening size (m)"), "First opening size (m)", 0.035f, new ConfigDescription("1.0.31: radius of a chest / belly opening made by a 5.45 round; bigger rounds go up with their power squared (7.62x54R ~0.07, .338 ~0.11, 12.7 0.16). Hits into it widen it.", new AcceptableValueRange<float>(0.02f, 0.08f)));
            LimbCutLevel = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Paint then cut: limbs open at depth"), "Paint then cut: limbs open at depth", 1.2f, new ConfigDescription("1.1.6 (user: limbs came off before they were ever cut): the depth an arm or leg wound must reach before it is cut open (the setting above is for the chest / belly). 1.2 = about 2 rifle hits in the same area. Divided by Cutting ease.", new AcceptableValueRange<float>(0.5f, 4f)));
            LimbPaintReach = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Paint then cut: limb paint counted within (m)"), "Paint then cut: limb paint counted within (m)", 0.06f, new ConfigDescription("1.1.6: on arms and legs the deepest painted wound within this distance of the hit counts (it was only the exact spot, so spread hits never added up). 0 = the exact spot only.", new AcceptableValueRange<float>(0f, 0.15f)));
            LimbAfterCut = Config.Bind(Atsuko.BloodFlow.Layout.S("Gore 7. Dismemberment (how easy)", "Limbs come off only once cut open"), "Limbs come off only once cut open", true, "1.1.6 (user: limbs came off before any cut showed): shots on one spot and the killing-shot chance only take an arm or leg that already has an open wound on that part. Big rounds still take limbs at once. Only in a cut wound mode with Limb insides on.");
            PaintCutLevel = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Paint then cut: opens at depth"), "Paint then cut: opens at depth", 1.7f, new ConfigDescription("1.0.31 (Wound mode Paint then cut): a painted wound is cut open for real once it is this deep where the round lands (0 skin, 1 muscle; a rifle round adds about 0.55 a hit: 1.7 = about 3 hits in one place, 2 on an exit). Divided by Cutting ease.", new AcceptableValueRange<float>(0.8f, 4f)));
            PaintMaxLevel = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Paint then cut: paint stops at"), "Paint then cut: paint stops at", 1.15f, new ConfigDescription("1.0.31 (Wound mode Paint then cut): painted wounds go no deeper than this (1.15 = torn muscle; no painted ribs / gut / bone: those come from the real cut). Live.", new AcceptableValueRange<float>(0.6f, 3f)));
            PaintMaxLevel.SettingChanged += (_, __) => { try { Atsuko.BloodFlow.World.PaintCap(); } catch { } };
            CutAtOnce = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Paint then cut: big rounds cut at once from"), "Paint then cut: big rounds cut at once from", 2.0f, new ConfigDescription("1.0.31 (1.0.56: default 2.0, was 1.6): rounds at least this powerful (5.45 = 1, 7.62x54R ~1.4, .338 ~1.7, 12.7 2.2) cut open at once, no paint stage first.", new AcceptableValueRange<float>(1f, 3f)));
            CutLivingBig = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Big rounds cut living targets at once"), "Big rounds cut living targets at once", true, "1.0.67 (user: .50-class hits did not cut holes at once): a round at least as strong as 'big rounds cut at once from' cuts its hole the moment it lands, also on a target still alive (chest, stomach, arms, legs). Off = every hit on a living target waits for his death first (so the killing shot gets the kill rules). Heads and necks always wait for the death (a helmeted survivor keeps his head). Live.");
            HeadFull = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Head: whole head can explode"), "Head: whole head can explode", true, "1.0.31 (user): besides the burst that blows a side of the head out, the whole head can explode: it comes off at the neck and goes as a storm of skull, brain and scalp pieces and blood, the helmet / gear flies. Off: only the side burst.");
            HeadFullFrom = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Head: whole head explodes from round power"), "Head: whole head explodes from round power", 1.6f, new ConfigDescription("1.0.31: a head (or neck) hit by a round at least this powerful explodes whole, alive or already dead (5.45 = 1, 7.62x54R ~1.4, .338 ~1.7, 12.7 2.2).", new AcceptableValueRange<float>(1f, 3f)));
            HeadExplodeSkull = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Head: whole head explode throws the skull and brain models"), "Head: whole head explode throws the skull and brain models", true, "1.0.56 (user): when a whole head explodes, the modelled skull bursts apart into its own pieces and the modelled brain flies out in pieces, besides the head chunks.");
            HeadExplodePieces = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Head: whole head explode piece size"), "Head: whole head explode piece size", 1f, new ConfigDescription("1.0.56: size of the head chunks, brain and meat pieces a whole head explode throws (they are already bigger than in 1.0.55 at 1).", new AcceptableValueRange<float>(0.5f, 2f)));
            InsideFar = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Insides of holes drawn up to (m)"), "Insides of holes drawn up to (m)", 30f, new ConfigDescription("1.0.58 (performance): the inside of a hole in clothes / skin is an extra animated copy of that piece; past this distance it is switched off (the hole is a few pixels there anyway). 0 = always drawn.", new AcceptableValueRange<float>(0f, 200f)));
            HeadFullChance = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Head: whole head chance on a burst"), "Head: whole head chance on a burst", 0.25f, new ConfigDescription("1.0.31: when a killing head shot bursts the head, the chance it is the whole head instead of a side, for a 5.45; it goes up with the round's power cubed (7.62x54R ~70 %).", new AcceptableValueRange<float>(0f, 1f)));
            HeadThrough = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Head: clean hole through (optional)"), "Head: clean hole through (optional)", true, "1.0.76 (user): a killing head shot that is not a whole head explode can instead blast a clean hole through the head: a small entry, a bigger exit, a see-through channel (scalp, skull, brain), small bits and mist out of the exit.");
            HeadThroughChance = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Head: clean hole through chance"), "Head: clean hole through chance", 0.3f, new ConfigDescription("1.0.76: the chance a killing head shot makes the clean hole through (rolled before the side burst; the whole head explode goes first).", new AcceptableValueRange<float>(0f, 1f)));
            ThroughSize = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Head: clean hole through exit size (m)"), "Head: clean hole through exit size (m)", 0.035f, new ConfigDescription("1.0.76: radius of the exit hole for a 5.45 (bigger rounds a little more); the entry is about half.", new AcceptableValueRange<float>(0.015f, 0.06f)));
            LimbInsides = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Limb insides (cut mode)"), "Limb insides (cut mode)", true, "1.0.30: arms and legs get muscle and a bone inside the first time they are hit: holes show meat instead of a red cup, deep wounds show the bone. Off: as before.");
            LimbGashes = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Limb wounds open (cut mode)"), "Limb wounds open (cut mode)", true, "1.0.30: a strong round, or hits close together, tear a long gash in an arm or leg; more hits into it dig down to the bone (bone shards fly when it gets there).");
            LimbGashMin = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Limb wound opens from (strength)"), "Limb wound opens from (strength)", 1.2f, new ConfigDescription("1.0.30: how strong one round must be to tear a gash by itself (a 7.62x39 is about 1, 7.62x54R / .338 more). Weaker rounds need the hits below.", new AcceptableValueRange<float>(0.5f, 3f)));
            LimbGashHits = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Limb wound hits in one place"), "Limb wound hits in one place", 2f, new ConfigDescription("1.0.30: this many hits within 6 cm tear a gash.", new AcceptableValueRange<float>(1f, 6f)));
            LimbGashSize = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Limb wound size"), "Limb wound size", 1f, new ConfigDescription("1.0.30: how big a limb gash is.", new AcceptableValueRange<float>(0.5f, 2f)));
            MoreGuts = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Fuller insides (cut mode)"), "Fuller insides (cut mode)", true, "1.0.22: an opened torso has a second set of organs and meat packed round them (off: one set of organs as before).");
            Wounds = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Wound mode"), "Wound mode", WoundMode.PaintThenCut, "1.0.31 (user idea). PaintOnly (Dead Island 2 style): bodies are never cut, Blood Flow draws the wounds on them in layers (skin, muscle, ribs). CutOnly: real holes and openings from the first strong hit (the old 'Cut holes in bodies' on). PaintThenCut: wounds are painted first (skin, then torn muscle) and once a wound is deep enough (setting 'Paint then cut: opens at depth') it is cut open for real (ribs, organs, limb meat and bone in 3D); big rounds cut at once. Heads are done by the head settings in every mode.");
            Wounds.SettingChanged += (_, __) => { try { Atsuko.BloodFlow.World.PaintCap(); } catch { } };
            HeadKeep = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Solid head: share that can come off"), "Solid head: share that can come off", 0.3f, new ConfigDescription("At most this share of the solid head's pieces is knocked out; after that hits only bleed and throw small bits, so the head always stays filled (0.3 = about 17 of its 56 pieces).", new AcceptableValueRange<float>(0.1f, 0.7f)));
            HeadDepth = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Solid head: chip depth (m)"), "Solid head: chip depth (m)", 0.05f, new ConfigDescription("How deep under the skin at a hit pieces can still be knocked out. Deeper = bigger craters, but shots from all sides hollow the head sooner.", new AcceptableValueRange<float>(0.03f, 0.09f)));
            HeadPop = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Solid head: top blows off"), "Solid head: top blows off", true, "On: enough hits on the top of a head blow its whole top half off (pieces, scalp, brain, blood).");
            HeadPopDamage = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Solid head: hits to blow the top off"), "Solid head: hits to blow the top off", 4f, new ConfigDescription("How much shooting the top of the head takes before its top half blows off (a rifle round counts about 1 per hole, entry and exit both count; stronger rounds count more).", new AcceptableValueRange<float>(1f, 12f)));
            HeadChunks = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Head: chunks fly, no cuts"), "Head: chunks fly, no cuts", true, "On (2026-12-05): heads are never cut open; Blood Flow draws the head wound in layers (scalp, skull, brain) and every head hit throws chunks of head, with a big burst after several hits (\"hits to blow the top off\"). Off: the solid head below.");
            HeadKillBurst = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Head: killing shot blows the brains out"), "Head: killing shot blows the brains out", 0.35f, new ConfigDescription("The chance a killing shot on the head bursts it at once (the big burst, as after many hits) and starts a gush of blood (Blood Flow).", new AcceptableValueRange<float>(0f, 1f)));
            MinPunch = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Weakest round counts as"), "Weakest round counts as", 1f, new ConfigDescription("0.8.11 (user): how hard the weakest rounds hit, next to a 5.45 rifle round (1). Rounds weaker than this count as this (pistols: head bursts, head size taken, limbs coming off); stronger rounds still go up from there. 1 = pistols like a 5.45 (9x19 alone was about 0.7: 12 percent head bursts, no limbs). 0.4 = as 0.8.4-0.8.10.", new AcceptableValueRange<float>(0.4f, 1.5f)));
            HeadBurstByRound = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Head: burst chance and size follow the round"), "Head: burst chance and size follow the round", true, "The killing-shot burst chance above is for a 5.45 rifle round; weaker rounds (pistols) burst heads seldom, stronger ones more often (7.62x54R mostly, .338 / slugs nearly always), and bigger rounds take more of the head. Uses the bullet's energy where it hit; buckshot pellets landing together count as one hit.");
            HeadBlowOff = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Head burst: part of the head goes"), "Head burst: part of the head goes", true, "On (2026-12-05): a head burst takes a big ragged piece of the head itself away on the side the round came out (the top / back of the skull, the jaw stays); the opening is filled with a torn bowl of scalp, skull and brain.");
            HeadBlowSize = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Head burst: size of the piece (m)"), "Head burst: size of the piece (m)", 0.11f, new ConfigDescription("Radius of what a head burst takes away (a head is about 0.1 m across from its middle). Bigger = more of the head goes.", new AcceptableValueRange<float>(0.06f, 0.16f)));
            HeadFlaps = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Head burst: hanging scalp flaps"), "Head burst: hanging scalp flaps", 3, new ConfigDescription("Torn flaps of scalp left hanging at the opening's edge, swinging with the body.", new AcceptableValueRange<int>(0, 6)));
            HeadSpurts = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Head burst: short spurts"), "Head burst: short spurts", 4, new ConfigDescription("Short quick streams of blood out of the burst head in other directions than the main stream, as part of the explosion (needs Blood Flow 0.12.4+). 0 = off.", new AcceptableValueRange<int>(0, 8)));
            HeadGearOff = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Head burst: helmet flies off"), "Head burst: helmet flies off", true, "A head burst knocks helmets, caps, masks, glasses and headsets off: they fly and tumble.");
            HeadSnap = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Head burst: head snaps back"), "Head burst: head snaps back", 1f, new ConfigDescription("How hard a head burst throws the dead body's head back along the round (0 = off).", new AcceptableValueRange<float>(0f, 3f)));
            HeadExplodePush = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Whole head explodes: body thrown back (m/s)"), "Whole head explodes: body thrown back (m/s)", 3f, new ConfigDescription("1.0.81: when a whole head explodes, the body gets a shove at the top of the chest / neck along the round, so the impact throws the torso back. 0 = off. 2-4 = a hard hit, 6+ = thrown. Bigger rounds push a little more.", new AcceptableValueRange<float>(0f, 10f)));
            SolidHead = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Solid head"), "Solid head", true, "On: a head is a solid of flesh, skull and brain broken into pieces; every head hit knocks out the pieces on its line, so more hits chip the head away bit by bit. Off: the older skull + brain with a torn opening.");
            LimbChance = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Limb comes off (chance once hit enough)"), "Limb comes off (chance once hit enough)", 0.35f, new ConfigDescription("Not used since 0.9.0 (see Limb comes off after (shots on one spot)).", new AcceptableValueRange<float>(0f, 1f)));
            MaxHoles = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Holes per body"), "Holes per body", 40, new ConfigDescription("After this many, hits make no new holes on that body. 1.0.73: up to 120 (holes cost little frame time once made).", new AcceptableValueRange<int>(2, 120)));
            LimbGashMax = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Gashes per limb"), "Gashes per limb", 6, new ConfigDescription("1.0.73: open gashes (muscle to the bone) one arm or leg piece can have; later hits on it make holes only. At most 32 (1.0.75; the muscle shader shows 32 per limb piece).", new AcceptableValueRange<int>(1, 32)));
            ChestOpenings = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Chest openings per body"), "Chest openings per body", 16, new ConfigDescription("1.0.75: open chest wounds (ribs and organs showing) one body can have; later chest hits widen the nearest one or make holes only. At most 32 (the shader limit, was 8).", new AcceptableValueRange<int>(1, 32)));
            // 1.1.9 (user: shots close together only made one hole bigger): wounds reach toward each hit instead of only widening round their centre
            WoundLobes = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Wounds reach toward hits"), "Wounds reach toward hits", true, "1.1.9: a hit near the edge of an opening (chest / belly, head) adds a lobe there: a smaller opening overlapping it, so the wound tears toward where you shoot (ragged, not a growing circle). Once a wound has its lobes, a hit outside it starts a new wound on that spot (up to the openings per body). Plain holes get extensions the same way. Off: openings only widen round their centre (1.1.8).");
            LobeEdge = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Wound reach: off-centre share"), "Wound reach: off-centre share", 0.5f, new ConfigDescription("1.1.9: how far from a wound's middle (share of its radius) a hit must land to make a lobe there; nearer the middle it widens and deepens the wound as before.", new AcceptableValueRange<float>(0.1f, 1.2f)));
            LobeMax = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Wound reach: lobes per wound"), "Wound reach: lobes per wound", 3, new ConfigDescription("1.1.9: lobes one chest / belly or head opening can grow; past it the next hit beside it starts a new wound.", new AcceptableValueRange<int>(1, 8)));
            HoleExtMax = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Plain holes: extensions per hole"), "Plain holes: extensions per hole", 2, new ConfigDescription("1.1.9: a hit beside a bullet hole (that made no new hole before) tears it longer this many times; then the next hit there makes a new hole, which can be torn longer again. 0 = as before. Each extension is one more cut (a little frame time).", new AcceptableValueRange<int>(0, 6)));
            const string Gi = "Gore 4. Gibs";
            MaxGibs = Config.Bind(Atsuko.BloodFlow.Layout.S(Gi, "Pieces at most"), "Pieces at most", 150, new ConfigDescription("Flying / lying skull pieces, brain and meat chunks at once; the oldest go first.", new AcceptableValueRange<int>(10, 200)));
            GibLife = Config.Bind(Atsuko.BloodFlow.Layout.S(Gi, "Pieces last (s)"), "Pieces last (s)", 180f, new ConfigDescription("", new AcceptableValueRange<float>(10f, 900f)));
            HeadShell = Config.Bind(Atsuko.BloodFlow.Layout.S(Gi, "Solid head: hidden outer shell (m)"), "Solid head: hidden outer shell (m)", 0.01f, new ConfigDescription("The solid head's outer layer is drawn only where the skin is shot open, this deep. Bigger if red head meat still shows over the face or hair, smaller if the edge of a hole looks sunk in.", new AcceptableValueRange<float>(0f, 0.03f)));
            SkullScale = Config.Bind(Atsuko.BloodFlow.Layout.S(Gi, "Skull size"), "Skull size", 0.9f, new ConfigDescription("Size of the skull inside a head (1 = an adult skull, 20 cm long). Smaller if it shows through the head, bigger if it is hard to see in the opening.", new AcceptableValueRange<float>(0.6f, 1.2f)));
            SkullUp = Config.Bind(Atsuko.BloodFlow.Layout.S(Gi, "Skull height (m)"), "Skull height (m)", 0.08f, new ConfigDescription("How far above the head bone the skull's middle is.", new AcceptableValueRange<float>(0f, 0.15f)));
            SkullForward = Config.Bind(Atsuko.BloodFlow.Layout.S(Gi, "Skull forward (m)"), "Skull forward (m)", 0.012f, new ConfigDescription("How far towards the face the skull's middle is.", new AcceptableValueRange<float>(-0.05f, 0.06f)));
            RibBloodAmt = Config.Bind(Atsuko.BloodFlow.Layout.S(Gi, "Ribcage bloodiness"), "Ribcage bloodiness", 0.8f, new ConfigDescription("1.0.24: how bloody the ribs are (inside a body and as flying pieces): 0 = bone coloured with some blood (the old look), 1 = covered in blood over a muscle-red tint. Live.", new AcceptableValueRange<float>(0f, 1f)));
            CutScale = Config.Bind(Atsuko.BloodFlow.Layout.S(S, "Cut size"), "Cut size", 0.6f, new ConfigDescription("1.0.36 (user: the cuts are way too large): size of every real cut against 1.0.35 (= 1): chest / belly openings, how much they grow per hit, and arm / leg gashes. The paint is not changed.", new AcceptableValueRange<float>(0.3f, 1.2f)));
            InsideSize = Config.Bind(Atsuko.BloodFlow.Layout.S(Gi, "Inside meat size"), "Inside meat size", 0.88f, new ConfigDescription("1.0.35 (user: the meat inside arms and legs showed an outline through the skin): size of the muscle inside arms and legs against the limb. 1 = as 1.0.34. Smaller if it still shows through. New bodies only. (The ribcage / organs use Ribcage size.)", new AcceptableValueRange<float>(0.6f, 1f)));
            TorsoScale = Config.Bind(Atsuko.BloodFlow.Layout.S(Gi, "Ribcage size"), "Ribcage size", 1f, new ConfigDescription("Size of the ribcage / organs inside a torso. 1.0.22: 1 = fitted to each body (width from the shoulders, depth from the body at the chest, height from the spine). Smaller if ribs show through the clothes.", new AcceptableValueRange<float>(0.6f, 1.3f)));
            TorsoUp = Config.Bind(Atsuko.BloodFlow.Layout.S(Gi, "Ribcage height (share)"), "Ribcage height (share)", 0.5f, new ConfigDescription("Where the ribcage's middle is, from the pelvis (0) to the neck (1).", new AcceptableValueRange<float>(0.2f, 0.8f)));
            TorsoForward = Config.Bind(Atsuko.BloodFlow.Layout.S(Gi, "Ribcage forward (m)"), "Ribcage forward (m)", 0.01f, new ConfigDescription("How far towards the chest the ribcage's middle is.", new AcceptableValueRange<float>(-0.08f, 0.08f)));
            LightBuffer = Config.Bind(Atsuko.BloodFlow.Layout.S("Gore 2. Look", "Flesh light buffer"), "Flesh light buffer", 1, new ConfigDescription("How the flesh writes its ambient light: 1 = HDR (should be right), 2 = LDR, 0 = what the shader variant says. Try 2 if holes still look flat grey or black.", new AcceptableValueRange<int>(0, 2)));
            LightBuffer.SettingChanged += (_, __) => Shader.SetGlobalFloat("_LightBuffer", LightBuffer.Value);
            Shader.SetGlobalFloat("_LightBuffer", LightBuffer.Value);
            TestHole.SettingChanged += (_, __) => { if (TestHole.Value) { TestHole.Value = false; holeAt = Time.time + TestDelay.Value; Log.LogInfo($"[Gore] hole test in {TestDelay.Value:0} s: look at the body"); } };
            TestCut.SettingChanged += (_, __) => { if (TestCut.Value) { TestCut.Value = false; cutAt = Time.time + TestDelay.Value; Log.LogInfo($"[Gore] cut test in {TestDelay.Value:0} s: look at the limb"); } };
            LoadShader();
            try
            {
                var h = new HarmonyLib.Harmony("atsuko.gore");
                H = h;
                var m = HarmonyLib.AccessTools.Method(typeof(EffectsCommutator), nameof(EffectsCommutator.PlayHitEffect), new[] { typeof(EFT.Ballistics.Shot), typeof(EFT.PlayerHitInfo) });
                if (m == null) Log.LogWarning("[Gore] PlayHitEffect not found: no gore from shots");
                else h.Patch(m, postfix: new HarmonyLib.HarmonyMethod(typeof(Plugin), nameof(HitPost)));
                Atsuko.Gore.Ragdolls.Init(h);
                try { Atsuko.Gore.Helmets.Patch(h); } catch (System.Exception e) { Log.LogWarning("[Gore] helmets: " + e.Message); }
                InitFika();
            }
            catch (Exception e) { Log.LogError("[Gore] patch: " + e.Message); }
            Log.LogInfo("[Gore] ready");
        }

        private void LoadShader()
        {
            try
            {
                var b = Atsuko.BloodFlow.Plugin.Bundle;
                if (b == null) { Log.LogWarning("[Gore] the shared bundle (Atsuko.BloodAndGore.bundle) is not loaded"); return; }
                Flesh = b?.LoadAsset<Shader>("Assets/Gore/GoreFlesh.shader");
                BoneShader = b?.LoadAsset<Shader>("Assets/Gore/GoreBone.shader");
                HeadShader = b?.LoadAsset<Shader>("Assets/Gore/GoreHead.shader");
                BodyShader = b?.LoadAsset<Shader>("Assets/Gore/GoreBodyCopy.shader");
                if (BodyShader != null && !BodyShader.isSupported) BodyShader = null;
                Log.LogInfo($"[Gore] body copy shader {(BodyShader == null ? "NOT loaded" : "loaded")} (1.1.11 prototype)");
                Log.LogInfo($"[Gore] flesh shader {(Flesh == null ? "NOT loaded" : Flesh.isSupported ? "loaded" : "not supported")}, bone shader {(BoneShader == null ? "NOT loaded" : BoneShader.isSupported ? "loaded" : "not supported")}, head shader {(HeadShader == null ? "NOT loaded" : HeadShader.isSupported ? "loaded" : "not supported")}");
                Gibs.Load(b);
            }
            catch (Exception e) { Log.LogError("[Gore] shader: " + e.Message); }
        }

        static void HitPost(EFT.Ballistics.Shot info, EFT.PlayerHitInfo playerHitInfo) { long a = Atsuko.BloodFlow.AllocMeter.Now(); Shots.Hit(info, playerHitInfo); Atsuko.BloodFlow.AllocMeter.End(Atsuko.BloodFlow.AllocMeter.PHits, a); }

        // 1.1.11: shader holes follow their bones after animation and ragdoll physics
        private void LateUpdate() { long a = Atsuko.BloodFlow.AllocMeter.Now(); try { LateInner(); } finally { Atsuko.BloodFlow.AllocMeter.End(Atsuko.BloodFlow.AllocMeter.PGoreLate, a); } }   // 1.2.25
        private void LateInner()
        {
            try { BodyCopy.Late(); } catch (Exception e) { Log.LogError("[Gore] body copy holes: " + e.Message); }
            try { Atsuko.BloodFlow.Bodies.PushOpenings(); } catch (Exception e) { Log.LogError("[Gore] openings for wound paint: " + e.Message); }
        }

        private void Update() { long a = Atsuko.BloodFlow.AllocMeter.Now(); try { UpdateInner(); } finally { Atsuko.BloodFlow.AllocMeter.End(Atsuko.BloodFlow.AllocMeter.PGore, a); } }   // 1.2.25
        private void UpdateInner()
        {
            // 1.0.79: each part on its own (one part failing used to skip every part after it, every frame, with an error each frame)
            try
            {
                if (holeAt >= 0f && Time.time >= holeAt) { holeAt = -1f; Cutter.TestHole(); }
                if (cutAt >= 0f && Time.time >= cutAt) { cutAt = -1f; Cutter.TestCut(); }
            }
            catch (Exception e) { Log.LogError("[Gore] test: " + e); }
            // 1.0.94: time by part (the gore side had none; the blood side's [BloodFlow] line has its own), every 30 s
            for (int i = 0; i < parts.Length; i++)
            {
                long t0 = partWatch.ElapsedTicks;
                Run(parts[i].what, parts[i].run);
                double ms = (partWatch.ElapsedTicks - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                partSum[i] += ms; if (ms > partMax[i]) partMax[i] = ms;
            }
            partFrames++;
            if (Time.time >= nextPartReport)
            {
                nextPartReport = Time.time + 30f;
                if (partFrames > 0)
                {
                    var sb = new System.Text.StringBuilder("[Gore] time by part (last 30 s), avg/most ms:");
                    double all = 0;
                    for (int i = 0; i < parts.Length; i++) { all += partSum[i]; sb.Append($" {parts[i].what} {partSum[i] / partFrames:0.000}/{partMax[i]:0.0},"); partSum[i] = 0; partMax[i] = 0; }
                    sb.Append($" all {all / partFrames:0.000} ms a frame");
                    Log.LogInfo(sb.ToString());
                }
                partFrames = 0;
            }
        }
        static readonly System.Diagnostics.Stopwatch partWatch = System.Diagnostics.Stopwatch.StartNew();
        static readonly double[] partSum = new double[32], partMax = new double[32];   // room for more parts than the list has
        static int partFrames; static float nextPartReport;

        static readonly (string what, Action run)[] parts =
        {
            ("laser", Laser.Tick), ("background cuts", ThreadCuts.Tick) /* 1.0.92 */, ("shots", Shots.Tick), ("hidden gear", HiddenGear.Tick), ("ragdolls", Ragdolls.Tick), ("ragdoll sync", BodySync.Tick), ("gore ops", GoreOps.Tick) /* 1.2.47 */, ("guts wobble", Wobble.Tick) /* 1.2.48 */,
            ("explosion gore", VcLink.Tick), ("head bursts", Head.TickBlow), ("limb fling", Atsuko.Gore.LimbFling.Tick) /* 1.0.67 */,
            ("rig", Rig.Learn), ("body copy", BodyCopy.Tick) /* 1.1.11 */, ("cleanup", Cutter.Tick), ("prepare bodies", Cutter.TickPrepare) /* 1.0.91 */, ("limb pieces", LimbBody.TickPlayers) /* 1.0.58 */,
        };

        static readonly System.Collections.Generic.Dictionary<string, int> runFaults = new System.Collections.Generic.Dictionary<string, int>();
        static void Run(string what, Action a)
        {
            try { a(); }
            catch (Exception e)
            {
                runFaults.TryGetValue(what, out int n); runFaults[what] = ++n;
                if (n <= 3) Log.LogError($"[Gore] {what}: {e}");
                else if (n % 600 == 0) Log.LogError($"[Gore] {what} still failing ({n} times): {e.Message}");
            }
        }
    }
}
