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
    public enum LaserShot { Hole, Cut, Pool, Open, BlowHead }

    // 1.0.0: merged into Atsuko's Blood & Gore: no plugin of its own any more, a component the main plugin adds (its settings in the
    // same file, sections "Gore ...", the shared bundle)
    public class Plugin : MonoBehaviour
    {
        internal static ManualLogSource Log;
        internal static HarmonyLib.Harmony H;
        internal static ConfigEntry<bool> CutEdgePaint, HeadExplodeSkull;
        internal static ConfigEntry<float> HeadExplodePieces, InsideFar;
        internal static ConfigEntry<float> CutRunLength, CutEdgeWidth;
        internal static ConfigEntry<float> LimbSpotHits, LimbSpotSize, BigCutPunch, BigCutChance, BlastLimbChance, VcHeadShare;
        internal static ConfigEntry<int> BlastLimbMax;
        internal static ConfigEntry<bool> BlastLimbs, VcLimbs, RagdollsOn;
        internal static ConfigEntry<float> RagdollAwake, RagdollShot, RagdollBlast, RagdollSettle, DismemberEase, ArmEase, LegEase, KillLimbChance, LimbKeep, BlastThrow;
        internal static ConfigEntry<bool> LimbPhysics;
        internal static ConfigEntry<bool> HeadBurstByRound, HeadBlowOff, HeadGearOff, HeadChunks, TestHole, TestCut, LaserAim;
        internal static ConfigEntry<LaserShot> LaserDoes;
        internal static ConfigEntry<int> LightBuffer;
        internal static ConfigEntry<bool> CutLivingBig;
        internal static ConfigEntry<float> LimbFling, LimbFlingTime;
        internal static ConfigEntry<float> MinPunch, HeadBlowSize, HeadSnap, HeadKillBurst, HeadShell, HeadKeep, HeadDepth, HeadPopDamage, HoleSize, BowlDepth, TestDelay, ShotHole, HeadOpenMin, HeadHole, LimbChance, GibLife, SkullScale, SkullUp, SkullForward, TorsoOpenMin, TorsoHole, PitStep, TorsoScale, TorsoUp, TorsoForward, CutEase, HelmetOffChance, FirstOpening, CutRough, PaintCutLevel, CutAtOnce, PaintMaxLevel, HeadFullFrom, HeadFullChance, LimbGashMin, LimbGashHits, LimbGashSize, BlastOpenChance, BlastOpenSize, BlastGibCount, RibBloodAmt, InsideSize, CutScale, PiecesEvery, PiecesMax, BlastPiecesMax, HalfChance, HalfWithin, HalfDirect, UpperWithin, UpperChance, GoreFrameMs;
        internal enum WoundMode { PaintOnly, CutOnly, PaintThenCut }
        internal static ConfigEntry<WoundMode> Wounds;
        internal static bool Cutting => Wounds != null && Wounds.Value != WoundMode.PaintOnly;
        internal static bool PaintFirst => Wounds != null && Wounds.Value == WoundMode.PaintThenCut;
        internal static ConfigEntry<bool> FromShots, Dismember, SolidHead, HoleRim, InsidePaint, InsidesWhole, MoreGuts, RibMeat, CleanCuts, HeadFull, SyncGore, HelmetShootOff, HalfOn, HalfRagdoll, UpperOn, DeadBlasts, LimbInsides, LimbGashes, BlastOpens, BlastGibs, HeadPop, CutThrough;
        internal static ConfigEntry<int> HeadFlaps, HeadSpurts, MaxHoles, MaxGibs, TorsoHits, RibHits, LimbHits;
        internal static Shader Flesh, BoneShader, HeadShader;
        float holeAt = -1f, cutAt = -1f;

        static BepInEx.Configuration.ConfigFile Config => Atsuko.BloodFlow.Plugin.Cfg;
        static ManualLogSource Logger => Atsuko.BloodFlow.Plugin.Log;

        // 1.0.33: the Fika headless host (no screen): no gore, no blood; only the gore sync relay and the helmet shoot-off (bots live here)
        internal static void HeadlessInit()
        {
            Log = Logger;
            const string S = "Gore 3. Shots";
            SyncGore = Config.Bind(S, "Sync gore in Fika", true, "1.0.33: see the client's setting. On the headless host: passes the gore packets on.");
            HelmetShootOff = Config.Bind(S, "Helmets can be shot off", true, "1.0.33: a hit on a bot's helmet can knock it off (the host decides).");
            HelmetOffChance = Config.Bind(S, "Helmet shot off chance", 0.15f, new ConfigDescription("1.0.33", new AcceptableValueRange<float>(0f, 1f)));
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
            TestHole = Config.Bind(T, "Test: hole where you look", false, "Switch on, then look at a bot's body (alive or dead, 1-15 m away; closer is easier): after the delay below a hole is torn out where you look. Switches itself off.");
            TestCut = Config.Bind(T, "Test: cut limb where you look", false, "Switch on, then look at a bot's arm, leg or head: after the delay below it comes off there (the piece falls). Switches itself off.");
            TestDelay = Config.Bind(T, "Test delay (s)", 3f, new ConfigDescription("Time to look away from this menu and at the body before a test happens.", new AcceptableValueRange<float>(0f, 10f)));
            HoleSize = Config.Bind(T, "Hole size (m)", 0.05f, new ConfigDescription("Radius of the test hole.", new AcceptableValueRange<float>(0.02f, 0.15f)));
            BowlDepth = Config.Bind(T, "Hole depth (share of its size)", 1.0f, new ConfigDescription("", new AcceptableValueRange<float>(0.3f, 2f)));
            LaserAim = Config.Bind(T, "Laser aim (off hand)", false, "A laser from your off hand: point it at a bot (alive or dead) and pull the off-hand trigger to make the test below there. The laser turns green on a body.");
            LaserDoes = Config.Bind(T, "Laser trigger does", LaserShot.Open, "What the off-hand trigger makes where the laser points: a hole (size below), a cut limb, (Pool) a Blood Flow blood pool on the floor, (Open) what a big round does: the head or chest / belly torn open, an arm or leg off, or (BlowHead) the full head burst on the head pointed at (once per body).");
            const string S = "Gore 3. Shots";
            FromShots = Config.Bind(S, "Gore from shots on the dead", true, "Hits on dead bodies (also ragdolls, and the killing shot) tear holes: a small one where the round goes in, a bigger one where it comes out. A big hit on the head opens it.");
            ShotHole = Config.Bind(S, "Shot hole size (m)", 0.02f, new ConfigDescription("Radius of an entry hole from a 7.62 round at full speed (others scale with calibre and speed); exits are 1.5x.", new AcceptableValueRange<float>(0.008f, 0.06f)));
            HeadOpenMin = Config.Bind(S, "Head opens from (strength)", 0.9f, new ConfigDescription("How strong a head hit must be to open the head (calibre x speed: 5.45 about 0.9, 7.62x39 about 1.2, 9 mm pistol about 1.0, buckshot pellets about 1.1, slugs 1.6+). Higher = only big rounds.", new AcceptableValueRange<float>(0.5f, 2f)));
            HeadHole = Config.Bind(S, "Head opening size (m)", 0.06f, new ConfigDescription("Radius of the opening in the head (grows a little with a stronger round; about 0.8x this for most rifle rounds).", new AcceptableValueRange<float>(0.03f, 0.1f)));
            TorsoOpenMin = Config.Bind(S, "Chest / belly opens from (strength)", 0.85f, new ConfigDescription("How strong a hit on a dead chest or belly must be to count towards tearing it open (ribs and organs show and fly out). Strength follows the bullet energy: 5.45 about 0.92, 5.56 about 1.0, 7.62x39 about 1.05, 7.62x51 / 54R about 1.25, pistols about 0.65 (or the weakest-round setting). 1.0.8: was 1.15 (only full rifle rounds ever opened one). Weaker hits make plain holes.", new AcceptableValueRange<float>(0.5f, 2.5f)));
            TorsoHole = Config.Bind(S, "Chest / belly opening size (m)", 0.075f, new ConfigDescription("", new AcceptableValueRange<float>(0.04f, 0.14f)));
            TorsoHits = Config.Bind(S, "Chest / belly opens after (hits in one place)", 3, new ConfigDescription("How many hits within about 12 cm of each other a dead chest or belly takes before it tears open (a shotgun's pellets count each). Before that, plain holes.", new AcceptableValueRange<int>(1, 12)));
            RibHits = Config.Bind(S, "Wound grows after (hits in one place)", 5, new ConfigDescription("1.0.11: hits INTO an opened chest / belly before it starts growing (until then the ribs and organs just show; divided by Cutting ease). How many hits in that same place before each further hit there shoots the wound wider and deeper: ribs, organs and flesh shot away bit by bit (bone shards and bits of gut fly out). Until then the ribs and organs only show.", new AcceptableValueRange<int>(1, 20)));
            PitStep = Config.Bind(S, "Wound grows per hit (m)", 0.015f, new ConfigDescription("How much bigger (radius) each hit makes the wound inside the chest (a strong round a bit more, a weak one less). It stops before the back.", new AcceptableValueRange<float>(0.005f, 0.06f)));
            Dismember = Config.Bind(S, "Limbs come off", true, "0.9.0: arms and legs come off where they were hit, with torn stumps (skin edge, fat, muscle, the broken bone sticking out): after many shots on one spot, now and then from a really big round, and from explosion kills. Off: never (the laser Cut test still cuts).");
            LimbSpotHits = Config.Bind(S, "Limb comes off after (shots on one spot)", 30f, new ConfigDescription("0.9.0 (user): how much shooting one spot of a dead arm or leg takes before it comes off. A 5.45 round counts 1, 7.62x39 about 1.5, 7.62x54R about 2.5, .338 about 5 (punch cubed); pistols count as the weakest round setting.", new AcceptableValueRange<float>(3f, 100f)));
            LimbSpotSize = Config.Bind(S, "Limb spot size (m)", 0.08f, new ConfigDescription("How close shots must land to count as the same spot.", new AcceptableValueRange<float>(0.03f, 0.25f)));
            BigCutPunch = Config.Bind(S, "Big rounds can take a limb from (punch)", 1.65f, new ConfigDescription("Rounds at least this strong (next to a 5.45 = 1: 7.62x54R about 1.35, .338 about 1.7, 12.7 about 2.2) can take a limb off at once.", new AcceptableValueRange<float>(1.2f, 3f)));
            BigCutChance = Config.Bind(S, "Big round takes a limb (chance)", 0.4f, new ConfigDescription("The chance each such big round on an arm or leg takes it off at once.", new AcceptableValueRange<float>(0f, 1f)));
            BlastLimbs = Config.Bind(S, "Explosions tear limbs off", true, "An explosion kill (grenade, mine, shell) tears arms and legs off, the ones nearest the blast most often; they fly away from it.");
            BlastLimbChance = Config.Bind(S, "Explosion: limb torn off (chance)", 0.6f, new ConfigDescription("The chance for each arm / leg part right at the blast (less further out, none past 6 m).", new AcceptableValueRange<float>(0f, 1f)));
            BlastLimbMax = Config.Bind(S, "Explosion: limbs torn off at most", 2, new ConfigDescription("", new AcceptableValueRange<int>(0, 4)));
            VcHeadShare = Config.Bind(S, "Head explosion: share left to Visceral Combat", 0f, new ConfigDescription("0.9.0 (user): when Visceral Combat wants to blow a head off, the chance it does (this mod then leaves that head alone); otherwise VC is stopped and this mod's head burst plays. Never both on one head. 0 = always this mod, 1 = always VC.", new AcceptableValueRange<float>(0f, 1f)));
            VcLimbs = Config.Bind(S, "Leave arms and legs to Visceral Combat", false, "Off (0.9.0): VC's arm / leg dismemberment is stopped, this mod cuts limbs (torn stumps, explosions too). On: VC cuts them as before (this mod still can, if Limbs come off is on)."); 
            const string DM = "Gore 7. Dismemberment (how easy)";
            DismemberEase = Config.Bind(DM, "Dismemberment ease", 1f, new ConfigDescription("0.9.4: one control for how easily arms and legs come off. 2 = twice as easy (half the shots on one spot, double the big-round and explosion chances), 0.5 = twice as hard. The detailed values stay in Gore 3. Shots.", new AcceptableValueRange<float>(0.1f, 10f)));
            ArmEase = Config.Bind(DM, "Arms: ease", 1.5f, new ConfigDescription("Extra ease for arms on top of the one above (arms are thinner than legs). 1 = same as legs.", new AcceptableValueRange<float>(0.1f, 5f)));
            LegEase = Config.Bind(DM, "Legs: ease", 1f, new ConfigDescription("Extra ease for legs on top of the one above.", new AcceptableValueRange<float>(0.1f, 5f)));
            KillLimbChance = Config.Bind(DM, "Killing shot takes the limb (chance)", 0.1f, new ConfigDescription("The chance the shot that kills, when it hits an arm or leg, takes it off at once (for a 5.45 round; stronger rounds more often, weaker less). Also scaled by the eases above. 0 = never.", new AcceptableValueRange<float>(0f, 1f)));
            LimbFling = Config.Bind(DM, "Limb off: flung back first", 1f, new ConfigDescription("1.0.67 (user): a limb that comes off from a shot is first shoved hard back along the round (as the head snaps back before a burst), then torn off and keeps flying. 1 = about 6 m/s (more for big rounds). 0 = cut at once as before. Live.", new AcceptableValueRange<float>(0f, 3f)));
            LimbFlingTime = Config.Bind(DM, "Limb off: fling time (s)", 0.1f, new ConfigDescription("1.0.67: how long the limb swings back before it tears off. Live.", new AcceptableValueRange<float>(0.02f, 0.4f)));
            LimbPhysics = Config.Bind(DM, "Cut limbs use physics", true, "1.0.2: a limb that comes off is a real physics piece (it bounces, rolls, gets thrown by blasts) that does not snag on its own body. Off = the old scripted fall.");
            LimbKeep = Config.Bind(DM, "Cut limbs keep physics (seconds)", 30f, new ConfigDescription("How long a cut limb stays a physics piece before it is frozen where it lies (also frozen once it has lain still for 3 s after this).", new AcceptableValueRange<float>(3f, 300f)));
            BlastThrow = Config.Bind(DM, "Explosion throws limbs (speed)", 1f, new ConfigDescription("How hard a blast throws the limbs it tears off, away from the blast (1 = 4.5-9 m/s, harder the closer they were).", new AcceptableValueRange<float>(0.2f, 3f)));
            const string RG = "Gore 6. Ragdolls";
            RagdollsOn = Config.Bind(RG, "Own ragdoll physics", true, "0.9.3: dead bodies stay loose longer instead of freezing after a second, shots push the part they hit, explosions throw bodies round them, and old bodies can still be moved. Does nothing when Visceral Combat is installed (it does its own).");
            RagdollAwake = Config.Bind(RG, "Body stays loose (seconds)", 10f, new ConfigDescription("How long a fresh body keeps moving freely before it may freeze (vanilla about 1 s). It also stays loose for 3 s after every push.", new AcceptableValueRange<float>(1f, 60f)));
            RagdollShot = Config.Bind(RG, "Shot push", 1f, new ConfigDescription("How hard a round pushes a dead body (by the round's energy). 0 = off. 1.0.67: also with Euphoria Style Physics (it only pushes bodies still dying), whatever Own ragdoll physics is set to.", new AcceptableValueRange<float>(0f, 4f)));
            RagdollBlast = Config.Bind(RG, "Explosion push", 1f, new ConfigDescription("How hard an explosion throws the dead bodies and cut-off limbs round it. 1.0.67: with Euphoria Style Physics bodies dead for 3 s or more are thrown too (ESP only throws the ones the blast kills), whatever Own ragdoll physics is set to. With Visceral Combat: only the cut-off limbs. 0 = off.", new AcceptableValueRange<float>(0f, 4f)));
            RagdollSettle = Config.Bind(RG, "Settle energy", 0.4f, new ConfigDescription("When a body part counts as lying still, against the game's own value (1 = vanilla). Lower = bodies roll and slump a little longer before resting.", new AcceptableValueRange<float>(0.05f, 1f)));
            LimbHits = Config.Bind(S, "Limb comes off after (hits on it)", 3, new ConfigDescription("Not used since 0.9.0 (see Limb comes off after (shots on one spot)).", new AcceptableValueRange<int>(1, 12)));
            CutEase = Config.Bind(S, "Cutting ease (cut mode)", 1f, new ConfigDescription("1.0.9: how easily bodies open up in cut mode (Cut holes in bodies on). 2 = chests / bellies open with half the hits and half the strength, wounds grow twice as fast per hit; 0.5 = twice as hard.", new AcceptableValueRange<float>(0.25f, 4f)));
            CutThrough = Config.Bind(S, "Chest / belly wounds go all the way through", true, "1.0.9 (cut mode): every hit into an opened chest / belly shoots the wound wider AND deeper (as the head bowl), until it comes out of the back and you can see through. Off: it stops as a pit before the back.");
            HoleRim = Config.Bind(S, "Torn flesh rim round holes (cut mode)", false, "1.0.15: On = each hole has a wide torn flesh lip lying out over the skin and clothes round it (the older look). Off = the flesh only just covers the cut edge.");
            InsidePaint = Config.Bind(S, "Body insides are flesh (cut mode)", true, "1.0.16: looking into a cut body you see flesh-red insides instead of through it (the body is drawn again inside out). Applies to bodies cut after it is turned on; turning it off hides it at once.");
            PiecesEvery = Config.Bind(S, "Pieces out every (hits into a wound)", 3f, new ConfigDescription("1.0.37 (with Ribs and guts stay whole off): a wound throws a real rib / organ piece out every this many hits that widen it (one piece, two for the biggest rounds). Divided by Cutting ease.", new AcceptableValueRange<float>(1f, 8f)));
            PiecesMax = Config.Bind(S, "Pieces out at most (share of the body)", 0.3f, new ConfigDescription("1.0.37 (with Ribs and guts stay whole off): at most this share of a body's rib / organ pieces can be shot out; the rest always stays.", new AcceptableValueRange<float>(0.05f, 1f)));
            BlastPiecesMax = Config.Bind(S, "Explosion: pieces out at most (share of the body)", 0.7f, new ConfigDescription("1.0.38 (with Ribs and guts stay whole off): a grenade / blast that tears the chest open blows the real rib and organ pieces behind the opening out (each opening a fifth to a third of them, more when close), up to this share of the body's pieces in all.", new AcceptableValueRange<float>(0.05f, 1f)));
            HalfOn = Config.Bind(S, "Explosion: cut in half (experimental)", true, "1.0.39 (user): a really close blast (or a direct hit from an impact grenade) can cut a body in half at the waist: the upper body flies off, guts and blood spill. Needs Dismemberment on.");
            HalfRagdoll = Config.Bind(S, "Explosion: cut in half keeps both halves ragdolls", true, "1.0.40 (user): the upper half stays a floppy ragdoll (the waist joint is let go and the skin split there). Off: the upper body comes off as one solid piece (1.0.39).");
            UpperOn = Config.Bind(S, "Explosion: upper body blast", true, "1.0.45 (user): a blast by the head / above the person takes the head and neck off and tears the top of the chest open towards the blast, instead of the side openings.");
            UpperWithin = Config.Bind(S, "Explosion: upper body blast within (m)", 1.2f, new ConfigDescription("1.0.45: how close to the head / neck the blast must be (and nearer the head than the pelvis).", new AcceptableValueRange<float>(0.3f, 3f)));
            UpperChance = Config.Bind(S, "Explosion: upper body blast chance", 0.7f, new ConfigDescription("1.0.45: chance at 0.5 m from the head, falling to 0.4x this at the limit; under 0.5 m it always happens.", new AcceptableValueRange<float>(0f, 1f)));
            HalfChance = Config.Bind(S, "Explosion: cut in half chance", 0.25f, new ConfigDescription("1.0.46: base chance past a direct hit: 0.5 m out it is 2.4x this, falling to 1x at 'cut in half within', none past it; each failed close blast on a body adds 0.15 for the next one (up to 0.45). Direct hits use their own chance.", new AcceptableValueRange<float>(0f, 1f)));
            HalfDirect = Config.Bind(S, "Explosion: cut in half chance on a direct hit", 0.85f, new ConfigDescription("1.0.42 (user): chance when the blast is under 0.5 m from the waist (an impact grenade / HEDP round on the body, a grenade at the feet).", new AcceptableValueRange<float>(0f, 1f)));
            HalfWithin = Config.Bind(S, "Explosion: cut in half within (m)", 1.5f, new ConfigDescription("1.0.39: how close (from the waist) a blast must be for the cut-in-half chance.", new AcceptableValueRange<float>(0.3f, 3f)));
            DeadBlasts = Config.Bind(S, "Explosions tear dead bodies further", true, "1.0.39 (user): blasts near bodies that were already dead (not killed by it) open them more, throw more real rib / organ pieces out, tear limbs off and can cut them in half.");
            InsidesWhole = Config.Bind(S, "Ribs and guts stay whole (cut mode)", false, "1.0.19: chest / belly wounds still open, widen and go through as usual, but the ribs and organs inside are never cut away (no shards or gut bits out of them), so there is always something to see. Off: hits shoot the ribs and organs away with the wound; 1.0.37: the actual rib and organ pieces the wound reaches come out of the body and fly whole.");
            BlastOpens = Config.Bind(S, "Explosions open the chest (cut mode)", true, "1.0.21: a blast kill (grenade, mine, shell) tears the torso open on the side facing the blast (front, side or back): two enormous cuts, chest and belly, showing the ribs and guts.");
            BlastOpenChance = Config.Bind(S, "Explosion opening chance", 1f, new ConfigDescription("1.0.21: chance a blast kill tears the torso open (any distance).", new AcceptableValueRange<float>(0f, 1f)));
            BlastOpenSize = Config.Bind(S, "Explosion opening size", 1f, new ConfigDescription("1.0.21: size of blast openings (1 = two cuts of about 0.17-0.21 m radius, chest and belly, baring the side facing the blast).", new AcceptableValueRange<float>(0.5f, 2f)));
            CutEdgePaint = Config.Bind(S, "Painted torn edge round openings (cut mode)", true, "1.0.27: each chest / belly opening gets a painted edge (raw flesh, a fat line, torn skin), blood soaked into the clothes round it and runs of blood down from it. Openings close together share one edge. Applies to openings made after it is turned on.");
            CutEdgeWidth = Config.Bind(S, "Torn edge width", 1.3f, new ConfigDescription("1.0.29 (1.0.56: default 1.3, was 2): how wide the painted torn edge round an opening is (torn skin, fat line, raw flesh). 1 = the 1.0.27 width (thin, read as a blood stain from a distance). Live.", new AcceptableValueRange<float>(0.5f, 4f)));
            CutRunLength = Config.Bind(S, "Opening blood run length", 1f, new ConfigDescription("1.0.27: how far the blood runs down from an opening (1 = up to about 0.3 m; explosion openings 1.3 times that).", new AcceptableValueRange<float>(0f, 2f)));
            CutEdgeWidth.SettingChanged += (_, __) => { try { Atsuko.BloodFlow.World.EdgeWidth(); } catch { } };
            BlastGibs = Config.Bind(S, "Explosion openings throw pieces", true, "1.0.18: rib pieces, gut pieces, bone shards and meat fly out of a blast opening (cut mode).");
            BlastGibCount = Config.Bind(S, "Explosion pieces amount", 1f, new ConfigDescription("1.0.23: how many pieces a blast opening throws (1 = about 16 to 30 per opening, two openings per blast kill; they count against Pieces at most).", new AcceptableValueRange<float>(0f, 3f)));
            GoreFrameMs = Config.Bind(S, "Explosion gore: work per frame (ms)", 4f, new ConfigDescription("1.0.51 (small stutters on explosions): the heavy steps of a blast kill (openings, limbs off, cut in half, head + chest top) are spread over the next frames: after a step, the next one waits for a new frame once this much time is used. Each step itself still takes about 10-25 ms. Higher = all at once (bigger hitch), lower = more spread.", new AcceptableValueRange<float>(0f, 100f)));
            RibMeat = Config.Bind(S, "Meat round the ribcage (cut mode)", true, "1.0.29: a thick layer of muscle between the skin and the ribs, the ribs half buried in it: the sides of a chest / belly opening show meat instead of an empty gap. Off: as before. New openings only.");
            SyncGore = Config.Bind(S, "Sync gore in Fika", true, "1.0.33: in a Fika raid the gore from a player's shot (limbs off, openings, gashes, heads) is decided on the shooter's machine and sent to everyone, so all players see the same. Bots' shots are still decided on each machine. Needs this mod on the host too (a headless host only passes it on). Off: every machine decides by itself.");
            HelmetShootOff = Config.Bind(S, "Helmets can be shot off", true, "1.0.33: a hit on a bot's helmet can knock it off (it drops as an item that can be looted). Not when Visceral Combat is installed (it does this itself). In Fika the host decides.");
            HelmetOffChance = Config.Bind(S, "Helmet shot off chance", 0.15f, new ConfigDescription("1.0.33: the chance a hit on a helmet knocks it off.", new AcceptableValueRange<float>(0f, 1f)));
            CleanCuts = Config.Bind(S, "Clean cut edges", true, "1.0.31 (user: cuts looked very jagged): holes and openings in bodies, clothes and gear are cut along a smooth line through the mesh (triangles split where the edge crosses them) instead of dropping whole triangles. Heads keep the old cut. Off: as before.");
            CutRough = Config.Bind(S, "Cut edge wobble", 0.12f, new ConfigDescription("1.0.31: how far a clean cut's edge wanders off a circle (share of its radius). 0 = round holes.", new AcceptableValueRange<float>(0f, 0.4f)));
            FirstOpening = Config.Bind(S, "First opening size (m)", 0.035f, new ConfigDescription("1.0.31: radius of a chest / belly opening made by a 5.45 round; bigger rounds go up with their power squared (7.62x54R ~0.07, .338 ~0.11, 12.7 0.16). Hits into it widen it.", new AcceptableValueRange<float>(0.02f, 0.08f)));
            PaintCutLevel = Config.Bind(S, "Paint then cut: opens at depth", 1.7f, new ConfigDescription("1.0.31 (Wound mode Paint then cut): a painted wound is cut open for real once it is this deep where the round lands (0 skin, 1 muscle; a rifle round adds about 0.55 a hit: 1.7 = about 3 hits in one place, 2 on an exit). Divided by Cutting ease.", new AcceptableValueRange<float>(0.8f, 4f)));
            PaintMaxLevel = Config.Bind(S, "Paint then cut: paint stops at", 1.15f, new ConfigDescription("1.0.31 (Wound mode Paint then cut): painted wounds go no deeper than this (1.15 = torn muscle; no painted ribs / gut / bone: those come from the real cut). Live.", new AcceptableValueRange<float>(0.6f, 3f)));
            PaintMaxLevel.SettingChanged += (_, __) => { try { Atsuko.BloodFlow.World.PaintCap(); } catch { } };
            CutAtOnce = Config.Bind(S, "Paint then cut: big rounds cut at once from", 2.0f, new ConfigDescription("1.0.31 (1.0.56: default 2.0, was 1.6): rounds at least this powerful (5.45 = 1, 7.62x54R ~1.4, .338 ~1.7, 12.7 2.2) cut open at once, no paint stage first.", new AcceptableValueRange<float>(1f, 3f)));
            CutLivingBig = Config.Bind(S, "Big rounds cut living targets at once", true, "1.0.67 (user: .50 / flak hits did not cut holes at once): a round at least as strong as 'big rounds cut at once from' cuts its hole the moment it lands, also on a target still alive (chest, stomach, arms, legs). Off = every hit on a living target waits for his death first (so the killing shot gets the kill rules). Heads and necks always wait for the death (a helmeted survivor keeps his head). Live.");
            HeadFull = Config.Bind(S, "Head: whole head can explode", true, "1.0.31 (user): besides the burst that blows a side of the head out, the whole head can explode: it comes off at the neck and goes as a storm of skull, brain and scalp pieces and blood, the helmet / gear flies. Off: only the side burst.");
            HeadFullFrom = Config.Bind(S, "Head: whole head explodes from round power", 1.6f, new ConfigDescription("1.0.31: a head (or neck) hit by a round at least this powerful explodes whole, alive or already dead (5.45 = 1, 7.62x54R ~1.4, .338 ~1.7, 12.7 2.2).", new AcceptableValueRange<float>(1f, 3f)));
            HeadExplodeSkull = Config.Bind(S, "Head: whole head explode throws the skull and brain models", true, "1.0.56 (user): when a whole head explodes, the modelled skull bursts apart into its own pieces and the modelled brain flies out in pieces, besides the head chunks.");
            HeadExplodePieces = Config.Bind(S, "Head: whole head explode piece size", 1f, new ConfigDescription("1.0.56: size of the head chunks, brain and meat pieces a whole head explode throws (they are already bigger than in 1.0.55 at 1).", new AcceptableValueRange<float>(0.5f, 2f)));
            InsideFar = Config.Bind(S, "Insides of holes drawn up to (m)", 30f, new ConfigDescription("1.0.58 (performance): the inside of a hole in clothes / skin is an extra animated copy of that piece; past this distance it is switched off (the hole is a few pixels there anyway). 0 = always drawn.", new AcceptableValueRange<float>(0f, 200f)));
            HeadFullChance = Config.Bind(S, "Head: whole head chance on a burst", 0.25f, new ConfigDescription("1.0.31: when a killing head shot bursts the head, the chance it is the whole head instead of a side, for a 5.45; it goes up with the round's power cubed (7.62x54R ~70 %).", new AcceptableValueRange<float>(0f, 1f)));
            LimbInsides = Config.Bind(S, "Limb insides (cut mode)", true, "1.0.30: arms and legs get muscle and a bone inside the first time they are hit: holes show meat instead of a red cup, deep wounds show the bone. Off: as before.");
            LimbGashes = Config.Bind(S, "Limb wounds open (cut mode)", true, "1.0.30: a strong round, or hits close together, tear a long gash in an arm or leg; more hits into it dig down to the bone (bone shards fly when it gets there).");
            LimbGashMin = Config.Bind(S, "Limb wound opens from (strength)", 1.2f, new ConfigDescription("1.0.30: how strong one round must be to tear a gash by itself (a 7.62x39 is about 1, 7.62x54R / .338 more). Weaker rounds need the hits below.", new AcceptableValueRange<float>(0.5f, 3f)));
            LimbGashHits = Config.Bind(S, "Limb wound hits in one place", 2f, new ConfigDescription("1.0.30: this many hits within 6 cm tear a gash.", new AcceptableValueRange<float>(1f, 6f)));
            LimbGashSize = Config.Bind(S, "Limb wound size", 1f, new ConfigDescription("1.0.30: how big a limb gash is.", new AcceptableValueRange<float>(0.5f, 2f)));
            MoreGuts = Config.Bind(S, "Fuller insides (cut mode)", true, "1.0.22: an opened torso has a second set of organs and meat packed round them (off: one set of organs as before).");
            Wounds = Config.Bind(S, "Wound mode", WoundMode.PaintThenCut, "1.0.31 (user idea). PaintOnly (Dead Island 2 style): bodies are never cut, Blood Flow draws the wounds on them in layers (skin, muscle, ribs). CutOnly: real holes and openings from the first strong hit (the old 'Cut holes in bodies' on). PaintThenCut: wounds are painted first (skin, then torn muscle) and once a wound is deep enough (setting 'Paint then cut: opens at depth') it is cut open for real (ribs, organs, limb meat and bone in 3D); big rounds cut at once. Heads are done by the head settings in every mode.");
            Wounds.SettingChanged += (_, __) => { try { Atsuko.BloodFlow.World.PaintCap(); } catch { } };
            HeadKeep = Config.Bind(S, "Solid head: share that can come off", 0.3f, new ConfigDescription("At most this share of the solid head's pieces is knocked out; after that hits only bleed and throw small bits, so the head always stays filled (0.3 = about 17 of its 56 pieces).", new AcceptableValueRange<float>(0.1f, 0.7f)));
            HeadDepth = Config.Bind(S, "Solid head: chip depth (m)", 0.05f, new ConfigDescription("How deep under the skin at a hit pieces can still be knocked out. Deeper = bigger craters, but shots from all sides hollow the head sooner.", new AcceptableValueRange<float>(0.03f, 0.09f)));
            HeadPop = Config.Bind(S, "Solid head: top blows off", true, "On: enough hits on the top of a head blow its whole top half off (pieces, scalp, brain, blood).");
            HeadPopDamage = Config.Bind(S, "Solid head: hits to blow the top off", 4f, new ConfigDescription("How much shooting the top of the head takes before its top half blows off (a rifle round counts about 1 per hole, entry and exit both count; stronger rounds count more).", new AcceptableValueRange<float>(1f, 12f)));
            HeadChunks = Config.Bind(S, "Head: chunks fly, no cuts", true, "On (2026-12-05): heads are never cut open; Blood Flow draws the head wound in layers (scalp, skull, brain) and every head hit throws chunks of head, with a big burst after several hits (\"hits to blow the top off\"). Off: the solid head below.");
            HeadKillBurst = Config.Bind(S, "Head: killing shot blows the brains out", 0.35f, new ConfigDescription("The chance a killing shot on the head bursts it at once (the big burst, as after many hits) and starts a gush of blood (Blood Flow).", new AcceptableValueRange<float>(0f, 1f)));
            MinPunch = Config.Bind(S, "Weakest round counts as", 1f, new ConfigDescription("0.8.11 (user): how hard the weakest rounds hit, next to a 5.45 rifle round (1). Rounds weaker than this count as this (pistols: head bursts, head size taken, limbs coming off); stronger rounds still go up from there. 1 = pistols like a 5.45 (9x19 alone was about 0.7: 12 percent head bursts, no limbs). 0.4 = as 0.8.4-0.8.10.", new AcceptableValueRange<float>(0.4f, 1.5f)));
            HeadBurstByRound = Config.Bind(S, "Head: burst chance and size follow the round", true, "The killing-shot burst chance above is for a 5.45 rifle round; weaker rounds (pistols) burst heads seldom, stronger ones more often (7.62x54R mostly, .338 / slugs nearly always), and bigger rounds take more of the head. Uses the bullet's energy where it hit; buckshot pellets landing together count as one hit.");
            HeadBlowOff = Config.Bind(S, "Head burst: part of the head goes", true, "On (2026-12-05): a head burst takes a big ragged piece of the head itself away on the side the round came out (the top / back of the skull, the jaw stays); the opening is filled with a torn bowl of scalp, skull and brain.");
            HeadBlowSize = Config.Bind(S, "Head burst: size of the piece (m)", 0.11f, new ConfigDescription("Radius of what a head burst takes away (a head is about 0.1 m across from its middle). Bigger = more of the head goes.", new AcceptableValueRange<float>(0.06f, 0.16f)));
            HeadFlaps = Config.Bind(S, "Head burst: hanging scalp flaps", 3, new ConfigDescription("Torn flaps of scalp left hanging at the opening's edge, swinging with the body.", new AcceptableValueRange<int>(0, 6)));
            HeadSpurts = Config.Bind(S, "Head burst: short spurts", 4, new ConfigDescription("Short quick streams of blood out of the burst head in other directions than the main stream, as part of the explosion (needs Blood Flow 0.12.4+). 0 = off.", new AcceptableValueRange<int>(0, 8)));
            HeadGearOff = Config.Bind(S, "Head burst: helmet flies off", true, "A head burst knocks helmets, caps, masks, glasses and headsets off: they fly and tumble.");
            HeadSnap = Config.Bind(S, "Head burst: head snaps back", 1f, new ConfigDescription("How hard a head burst throws the dead body's head back along the round (0 = off).", new AcceptableValueRange<float>(0f, 3f)));
            SolidHead = Config.Bind(S, "Solid head", true, "On: a head is a solid of flesh, skull and brain broken into pieces; every head hit knocks out the pieces on its line, so more hits chip the head away bit by bit. Off: the older skull + brain with a torn opening.");
            LimbChance = Config.Bind(S, "Limb comes off (chance once hit enough)", 0.35f, new ConfigDescription("Not used since 0.9.0 (see Limb comes off after (shots on one spot)).", new AcceptableValueRange<float>(0f, 1f)));
            MaxHoles = Config.Bind(S, "Holes per body", 14, new ConfigDescription("After this many, hits make no new holes on that body.", new AcceptableValueRange<int>(2, 40)));
            const string Gi = "Gore 4. Gibs";
            MaxGibs = Config.Bind(Gi, "Pieces at most", 150, new ConfigDescription("Flying / lying skull pieces, brain and meat chunks at once; the oldest go first.", new AcceptableValueRange<int>(10, 200)));
            GibLife = Config.Bind(Gi, "Pieces last (s)", 180f, new ConfigDescription("", new AcceptableValueRange<float>(10f, 900f)));
            HeadShell = Config.Bind(Gi, "Solid head: hidden outer shell (m)", 0.01f, new ConfigDescription("The solid head's outer layer is drawn only where the skin is shot open, this deep. Bigger if red head meat still shows over the face or hair, smaller if the edge of a hole looks sunk in.", new AcceptableValueRange<float>(0f, 0.03f)));
            SkullScale = Config.Bind(Gi, "Skull size", 0.9f, new ConfigDescription("Size of the skull inside a head (1 = an adult skull, 20 cm long). Smaller if it shows through the head, bigger if it is hard to see in the opening.", new AcceptableValueRange<float>(0.6f, 1.2f)));
            SkullUp = Config.Bind(Gi, "Skull height (m)", 0.08f, new ConfigDescription("How far above the head bone the skull's middle is.", new AcceptableValueRange<float>(0f, 0.15f)));
            SkullForward = Config.Bind(Gi, "Skull forward (m)", 0.012f, new ConfigDescription("How far towards the face the skull's middle is.", new AcceptableValueRange<float>(-0.05f, 0.06f)));
            RibBloodAmt = Config.Bind(Gi, "Ribcage bloodiness", 0.8f, new ConfigDescription("1.0.24: how bloody the ribs are (inside a body and as flying pieces): 0 = bone coloured with some blood (the old look), 1 = covered in blood over a muscle-red tint. Live.", new AcceptableValueRange<float>(0f, 1f)));
            CutScale = Config.Bind(S, "Cut size", 0.6f, new ConfigDescription("1.0.36 (user: the cuts are way too large): size of every real cut against 1.0.35 (= 1): chest / belly openings, how much they grow per hit, and arm / leg gashes. The paint is not changed.", new AcceptableValueRange<float>(0.3f, 1.2f)));
            InsideSize = Config.Bind(Gi, "Inside meat size", 0.88f, new ConfigDescription("1.0.35 (user: the meat inside arms and legs showed an outline through the skin): size of the muscle inside arms and legs against the limb. 1 = as 1.0.34. Smaller if it still shows through. New bodies only. (The ribcage / organs use Ribcage size.)", new AcceptableValueRange<float>(0.6f, 1f)));
            TorsoScale = Config.Bind(Gi, "Ribcage size", 1f, new ConfigDescription("Size of the ribcage / organs inside a torso. 1.0.22: 1 = fitted to each body (width from the shoulders, depth from the body at the chest, height from the spine). Smaller if ribs show through the clothes.", new AcceptableValueRange<float>(0.6f, 1.3f)));
            TorsoUp = Config.Bind(Gi, "Ribcage height (share)", 0.5f, new ConfigDescription("Where the ribcage's middle is, from the pelvis (0) to the neck (1).", new AcceptableValueRange<float>(0.2f, 0.8f)));
            TorsoForward = Config.Bind(Gi, "Ribcage forward (m)", 0.01f, new ConfigDescription("How far towards the chest the ribcage's middle is.", new AcceptableValueRange<float>(-0.08f, 0.08f)));
            LightBuffer = Config.Bind("Gore 2. Look", "Flesh light buffer", 1, new ConfigDescription("How the flesh writes its ambient light: 1 = HDR (should be right), 2 = LDR, 0 = what the shader variant says. Try 2 if holes still look flat grey or black.", new AcceptableValueRange<int>(0, 2)));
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
                Log.LogInfo($"[Gore] flesh shader {(Flesh == null ? "NOT loaded" : Flesh.isSupported ? "loaded" : "not supported")}, bone shader {(BoneShader == null ? "NOT loaded" : BoneShader.isSupported ? "loaded" : "not supported")}, head shader {(HeadShader == null ? "NOT loaded" : HeadShader.isSupported ? "loaded" : "not supported")}");
                Gibs.Load(b);
            }
            catch (Exception e) { Log.LogError("[Gore] shader: " + e.Message); }
        }

        static void HitPost(EFT.Ballistics.Shot info, EFT.PlayerHitInfo playerHitInfo) => Shots.Hit(info, playerHitInfo);

        private void Update()
        {
            try
            {
                if (holeAt >= 0f && Time.time >= holeAt) { holeAt = -1f; Cutter.TestHole(); }
                if (cutAt >= 0f && Time.time >= cutAt) { cutAt = -1f; Cutter.TestCut(); }
                Laser.Tick();
                Shots.Tick(); HiddenGear.Tick();
                Ragdolls.Tick();
                VcLink.Tick();
                Head.TickBlow();
                Atsuko.Gore.LimbFling.Tick();   // 1.0.67
                Rig.Learn();
                Cutter.Tick();
                LimbBody.TickPlayers();   // 1.0.58
            }
            catch (Exception e) { Log.LogError("[Gore] " + e); }
        }
    }
}
