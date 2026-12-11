using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using SyntyGame.Character;
using SyntyGame.Player;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SyntyGame.Editor.Setup
{
    /// <summary>
    /// Builds the playable survivor from Synty files on this PC. Everything it makes goes in Assets/_Local, which git
    /// ignores (the repo is public and must never hold Synty files):
    ///
    ///   1. Imports SIDEKICK_Apocalypse_Survivors (prebuilt Sidekick survivors) if it isn't in the project yet.
    ///   2. Copies the Sidekick locomotion clips it needs out of ANIMATION_Base_Locomotion_SourceFiles_v3.zip, and
    ///      Mixamo's "X Bot@Climbing(Through Window).fbx", into Assets/_Local/Animations (imported as Humanoid by
    ///      <see cref="SurvivorClipImporter"/>).
    ///   3. Generates Assets/_Local/Character/Survivor.controller: standing and crouching 2D blend trees laid out
    ///      by each clip's measured root speed, a fall loop and the window climb.
    ///   4. Saves Assets/_Local/Resources/SurvivorPlayer.prefab, which <see cref="PlayerSpawner"/> spawns on Play.
    ///   5. Renders Screenshots/survivor/poses.png (one survivor per clip, sampled mid-clip) as a quick check.
    ///
    /// Menu: SyntyGame/Setup/Build Survivor Player. Command line:
    ///   Unity.exe -batchmode -projectPath C:\Dev\synty_game
    ///     -executeMethod SyntyGame.Editor.Setup.SurvivorSetup.BatchBuild -logFile survivor.log
    ///     [-syntyGame "D:\Path\To\SyntyGame"] [-survivor 03] [-feminine]
    /// </summary>
    public static class SurvivorSetup
    {
        public const string LocalRoot = "Assets/_Local";
        public const string ClipFolder = LocalRoot + "/Animations";
        const string CharacterFolder = LocalRoot + "/Character";
        const string ControllerPath = CharacterFolder + "/Survivor.controller";
        const string MascControllerPath = LocalRoot + "/Resources/Survivor_Masc.controller";
        const string FemnControllerPath = LocalRoot + "/Resources/Survivor_Femn.controller";
        const string AnimProfilesPath = LocalRoot + "/Resources/" + SurvivorAnimProfileSet.ResourceName + ".asset";
        const string PrefabPath = LocalRoot + "/Resources/" + PlayerSpawner.SurvivorResource + ".prefab";
        const string SurvivorPackage = "SIDEKICK_Apocalypse_Survivors_Unity_2021_3_v1_0_4.unitypackage";
        const string SurvivorFolder = "Assets/Synty/SidekickCharacters/Characters/ApocalypseSurvivors";
        const string LocomotionZip = "ANIMATION_Base_Locomotion_SourceFiles_v3.zip";
        const string ClimbFbx = "X Bot@Climbing(Through Window).fbx";
        const string VaultFbx = "X Bot@Vault Over Box.fbx";
        // Up-and-over for tall fences and walls: crisp Sidekick hop-to-grab, Mixamo knee-first pull-up, and clean drop-down.
        const string HopGrabFbx = "A_Trav_HopToGrab.fbx", PullUpFbx = "X Bot@Braced Hang To Crouch.fbx", DropFbx = "X Bot@Jumping Down (A).fbx";

        static readonly string[] Directions = { "FwdStrafeF", "FwdStrafeFL", "FwdStrafeFR", "FwdStrafeL", "FwdStrafeR", "BckStrafeB", "BckStrafeBL", "BckStrafeBR" };

        /// <summary>Nominal clip directions, used only if a clip's measured root speed comes out as zero.</summary>
        static readonly Dictionary<string, Vector2> NominalDir = new Dictionary<string, Vector2>
        {
            { "FwdStrafeF", new Vector2(0, 1) }, { "FwdStrafeFL", new Vector2(-0.707f, 0.707f) }, { "FwdStrafeFR", new Vector2(0.707f, 0.707f) },
            { "FwdStrafeL", new Vector2(-1, 0) }, { "FwdStrafeR", new Vector2(1, 0) }, { "BckStrafeB", new Vector2(0, -1) },
            { "BckStrafeBL", new Vector2(-0.707f, -0.707f) }, { "BckStrafeBR", new Vector2(0.707f, -0.707f) }, { "F", new Vector2(0, 1) },
        };

        [MenuItem("SyntyGame/Setup/Build Survivor Player")]
        public static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.GetActiveScene().path;
            Build(Options.FromCommandLine());
            if (!string.IsNullOrEmpty(scene)) EditorSceneManager.OpenScene(scene);
        }

        /// <summary>
        /// Entry point for -executeMethod. Exits 0 on success, 1 on failure. In batch mode a package import only
        /// happens after this method returns, so when the survivors pack is missing it starts the import, returns,
        /// and carries on with the build when Unity reports the import finished.
        /// </summary>
        public static void BatchBuild()
        {
            var o = Options.FromCommandLine();
            try
            {
                if (SurvivorPrefab(o) == null)
                {
                    string pkg = PackagePath(o);
                    Debug.Log($"[Survivor] Importing {SurvivorPackage}; the build continues when it finishes");
                    AssetDatabase.importPackageCompleted += _ => { Unhook(); BatchFinish(o); };
                    AssetDatabase.importPackageFailed += (_, err) => { Unhook(); Debug.LogError($"[Survivor] Import failed: {err}"); EditorApplication.Exit(1); };
                    AssetDatabase.importPackageCancelled += _ => { Unhook(); Debug.LogError("[Survivor] Import cancelled"); EditorApplication.Exit(1); };
                    double deadline = EditorApplication.timeSinceStartup + 900;
                    watchdog = () =>
                    {
                        if (EditorApplication.timeSinceStartup < deadline) return;
                        Unhook();
                        Debug.LogError("[Survivor] Import didn't finish in 15 minutes");
                        EditorApplication.Exit(1);
                    };
                    EditorApplication.update += watchdog;
                    AssetDatabase.ImportPackage(pkg, false);
                    return;
                }
                BatchFinish(o);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        static EditorApplication.CallbackFunction watchdog;

        static void Unhook()
        {
            if (watchdog != null) EditorApplication.update -= watchdog;
            watchdog = null;
        }

        static void BatchFinish(Options o)
        {
            try
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                Build(o);
                Debug.Log("[Survivor] Done.");
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        static string SurvivorPrefabPath(Options o) => $"{SurvivorFolder}/ApocalypseSurvivor_{o.survivor}/ApocalypseSurvivor_{o.survivor}.prefab";
        static GameObject SurvivorPrefab(Options o) => AssetDatabase.LoadAssetAtPath<GameObject>(SurvivorPrefabPath(o));

        static string PackagePath(Options o)
        {
            string pkg = Path.Combine(o.syntyGame, SurvivorPackage);
            if (!File.Exists(pkg)) throw new FileNotFoundException("Sidekick survivors package not found", pkg);
            return pkg;
        }

        public class Options
        {
            public string syntyGame = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "SyntyGame");
            public string survivor = "01";
            public bool feminine;

            public static Options FromCommandLine()
            {
                var o = new Options();
                var args = Environment.GetCommandLineArgs();
                for (int i = 0; i < args.Length; i++)
                {
                    if (args[i] == "-syntyGame" && i + 1 < args.Length) o.syntyGame = args[i + 1];
                    if (args[i] == "-survivor" && i + 1 < args.Length) o.survivor = args[i + 1];
                    if (args[i] == "-feminine") o.feminine = true;
                }
                return o;
            }

            public string Suffix => feminine ? "Femn" : "Masc";
        }

        public static void Build(Options o)
        {
            if (!Directory.Exists(o.syntyGame)) throw new DirectoryNotFoundException($"SyntyGame folder not found: {o.syntyGame} (pass -syntyGame <path>)");
            EnsureFolder(CharacterFolder);
            EnsureFolder(LocalRoot + "/Resources");
            EnsureFolder(ClipFolder);

            // 1. Survivor pack (the menu imports it in place; BatchBuild imports it before calling this)
            var survivorPrefab = SurvivorPrefab(o);
            if (survivorPrefab == null)
            {
                if (Application.isBatchMode) throw new Exception($"{SurvivorPrefabPath(o)} is missing");
                Debug.Log($"[Survivor] Importing {SurvivorPackage}. Run Build Survivor Player again once the import finishes.");
                AssetDatabase.ImportPackage(PackagePath(o), false);
                return;
            }

            // 2. Clips for BOTH Masculine & Feminine locomotion sets so Body Type A/B swaps controllers cleanly at runtime.
            var survivorAnim = survivorPrefab.GetComponentInChildren<Animator>();
            SurvivorClipImporter.SidekickAvatar = survivorAnim != null ? survivorAnim.avatar : null;
            var mascClips = CopyClips(o, feminine: false);
            var femnClips = CopyClips(o, feminine: true);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            ReimportAllClips(mascClips);
            ReimportAllClips(femnClips);

            // 3. Dual Animator controllers (Resources/Survivor_Masc & Resources/Survivor_Femn) + legacy Survivor.controller
            var mascController = BuildController(mascClips, MascControllerPath, out float mascClimbLen);
            var femnController = BuildController(femnClips, FemnControllerPath, out float femnClimbLen);
            var activeClips = o.feminine ? femnClips : mascClips;
            var defaultController = BuildController(activeClips, ControllerPath, out float defaultClimbLen);

            // 4. Measure jump & traversal timings for both sets and persist SurvivorAnimProfiles.asset
            var mascJumps = new[]
            {
                MeasureJump(survivorPrefab, LoadClip(mascClips.jumpIdle), true),
                MeasureJump(survivorPrefab, LoadClip(mascClips.jumpRun), false),
                MeasureJump(survivorPrefab, LoadClip(mascClips.jumpSprint), false),
            };
            var femnJumps = new[]
            {
                MeasureJump(survivorPrefab, LoadClip(femnClips.jumpIdle), true),
                MeasureJump(survivorPrefab, LoadClip(femnClips.jumpRun), false),
                MeasureJump(survivorPrefab, LoadClip(femnClips.jumpSprint), false),
            };
            var mascTrav = MeasureTraversal(survivorPrefab, mascClips);
            var femnTrav = MeasureTraversal(survivorPrefab, femnClips);
            SaveAnimProfiles(mascClimbLen, mascJumps, mascTrav, femnClimbLen, femnJumps, femnTrav);

            var activeJumps = o.feminine ? femnJumps : mascJumps;
            var activeTrav = o.feminine ? femnTrav : mascTrav;
            BuildPrefab(survivorPrefab, o.feminine ? femnController : mascController, defaultClimbLen, activeJumps, activeTrav);

            // 5. Pose & diagnostic checks
            CapturePoses(activeClips, activeTrav);
        }

        static void SaveAnimProfiles(
            float mascClimb, JumpProfile[] mascJumps, TraversalTuning mascTrav,
            float femnClimb, JumpProfile[] femnJumps, TraversalTuning femnTrav)
        {
            AssetDatabase.DeleteAsset(AnimProfilesPath);
            var asset = ScriptableObject.CreateInstance<SurvivorAnimProfileSet>();
            asset.masculine = new BodyLocomotionTiming { climbClipLength = mascClimb, jumpProfiles = mascJumps, traversal = mascTrav };
            asset.feminine = new BodyLocomotionTiming { climbClipLength = femnClimb, jumpProfiles = femnJumps, traversal = femnTrav };
            AssetDatabase.CreateAsset(asset, AnimProfilesPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Survivor] Saved dual locomotion profiles: {AnimProfilesPath}");
        }

        static void ReimportAllClips(ClipSet set)
        {
            var all = new List<string> { set.idle, set.crouchIdle, set.fallShort, set.fallLarge, set.sprint, set.jumpIdle, set.jumpRun, set.jumpSprint, set.landSoft, set.landHard, set.climb, set.vault, set.hang, set.pullUp, set.drop };
            all.AddRange(set.walk.Values);
            all.AddRange(set.run.Values);
            all.AddRange(set.crouch.Values);
            foreach (var p in all)
                if (!string.IsNullOrEmpty(p) && File.Exists(p))
                    AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        }

        // ------------------------------------------------------------------ 2. Clips

        class ClipSet
        {
            public string idle, crouchIdle, fallShort, fallLarge, sprint, jumpIdle, jumpRun, jumpSprint, landSoft, landHard, climb, vault, hang, pullUp, drop;
            public readonly Dictionary<string, string> walk = new Dictionary<string, string>(), run = new Dictionary<string, string>(), crouch = new Dictionary<string, string>();
        }

        static ClipSet CopyClips(Options o, bool feminine)
        {
            string zipPath = Path.Combine(o.syntyGame, LocomotionZip);
            if (!File.Exists(zipPath)) throw new FileNotFoundException("Synty Base Locomotion source zip not found", zipPath);
            string sx = feminine ? "Femn" : "Masc";
            string src = $"SourceFiles/Animations/Sidekick/{(feminine ? "Feminine" : "Masculine")}/";
            string dst = $"{ClipFolder}/BaseLocomotion/{sx}";
            EnsureFolder(dst);

            var set = new ClipSet();
            var wanted = new Dictionary<string, string>(); // zip entry -> asset path
            string Want(string entry)
            {
                string asset = $"{dst}/{Path.GetFileName(entry)}";
                wanted[src + entry] = asset;
                return asset;
            }
            set.idle = Want($"Idles/A_MOD_BL_Idle_Standing_{sx}.fbx");
            set.crouchIdle = Want($"Idles/A_MOD_BL_Idle_Crouching_{sx}.fbx");
            set.fallShort = Want($"InAir/A_MOD_BL_InAir_FallShort_{sx}.fbx");
            set.fallLarge = Want($"InAir/A_MOD_BL_InAir_FallLarge_{sx}.fbx");
            set.jumpIdle = Want($"InAir/A_MOD_BL_Jump_Idle_{sx}.fbx");
            set.jumpRun = Want($"InAir/A_MOD_BL_Jump_Running_{sx}.fbx");
            set.jumpSprint = Want($"InAir/A_MOD_BL_Jump_Sprinting_{sx}.fbx");
            set.landSoft = Want($"InAir/A_MOD_BL_Land_IdleSoft_{sx}.fbx");
            set.landHard = Want($"InAir/A_MOD_BL_Land_IdleMedium_{sx}.fbx");
            set.sprint = Want($"Locomotion/Sprint/A_MOD_BL_Sprint_F_RM_{sx}.fbx");
            foreach (var d in Directions)
            {
                set.walk[d] = Want($"Locomotion/Walk/A_MOD_BL_Walk_{d}_RM_{sx}.fbx");
                set.run[d] = Want($"Locomotion/Run/A_MOD_BL_Run_{d}_RM_{sx}.fbx");
                set.crouch[d] = Want($"Locomotion/Crouch/A_MOD_BL_Crouch_{d}_RM_{sx}.fbx");
            }

            using (var zip = ZipFile.OpenRead(zipPath))
            {
                foreach (var kv in wanted)
                {
                    if (File.Exists(kv.Value)) continue;
                    var entry = zip.GetEntry(kv.Key) ?? zip.Entries.FirstOrDefault(e => e.FullName.Replace('\\', '/') == kv.Key);
                    if (entry == null) throw new FileNotFoundException($"{kv.Key} is not in {LocomotionZip}");
                    entry.ExtractToFile(kv.Value);
                }
            }

            string climbSrc = Path.Combine(o.syntyGame, ClimbFbx);
            string climbDst = $"{ClipFolder}/Mixamo/{ClimbFbx}";
            EnsureFolder($"{ClipFolder}/Mixamo");
            if (!File.Exists(climbDst))
            {
                if (File.Exists(climbSrc)) File.Copy(climbSrc, climbDst);
                else Debug.LogWarning($"[Survivor] {ClimbFbx} not found in {o.syntyGame}: window climbs will play the standing idle.");
            }
            string vaultSrc = Path.Combine(o.syntyGame, VaultFbx);
            string vaultDst = $"{ClipFolder}/Mixamo/{VaultFbx}";
            if (!File.Exists(vaultDst) && File.Exists(vaultSrc)) File.Copy(vaultSrc, vaultDst);
            set.climb = File.Exists(climbDst) ? climbDst : null;
            set.vault = File.Exists(vaultDst) ? vaultDst : null;
            EnsureFolder($"{ClipFolder}/Mixamo/Traversal");
            // Hop-to-grab uses a trimmed copy of Synty's standing jump takeoff (clean knee-bend -> arms driving up to grab),
            // avoiding Mixamo's Jump To Hang which is a rooftop leap that swings backwards.
            string hopDst = $"{ClipFolder}/Mixamo/Traversal/{HopGrabFbx}";
            if (!File.Exists(hopDst) && File.Exists(set.jumpIdle)) File.Copy(set.jumpIdle, hopDst);
            set.hang = File.Exists(hopDst) ? hopDst : null;
            string Trav(string fbx)
            {
                string src = Path.Combine(o.syntyGame, fbx), dstPath = $"{ClipFolder}/Mixamo/Traversal/{fbx}";
                if (!File.Exists(dstPath))
                {
                    if (File.Exists(src)) File.Copy(src, dstPath);
                    else { Debug.LogWarning($"[Survivor] {fbx} not found in {o.syntyGame}: tall-fence climbs will be missing that part."); return null; }
                }
                return dstPath;
            }
            set.pullUp = Trav(PullUpFbx);
            set.drop = Trav(DropFbx);
            Debug.Log($"[Survivor] {wanted.Count} locomotion clips in {dst}");
            return set;
        }

        public static AnimationClip LoadClip(string fbxPath)
        {
            if (fbxPath == null) return null;
            return AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
        }

        // ------------------------------------------------------------------ 3. Controller

        static AnimatorController BuildController(ClipSet set, string outputPath, out float climbLength)
        {
            AssetDatabase.DeleteAsset(outputPath);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(outputPath);
            ctrl.AddParameter("MoveX", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("MoveZ", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Crouched", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("AirTime", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Climb", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Climbing", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("ClimbSpeed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("JumpKind", AnimatorControllerParameterType.Int);
            ctrl.AddParameter("JumpPending", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Land", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("HardLand", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("JumpPhase", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Trav", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("TravAnim", AnimatorControllerParameterType.Int);
            ctrl.AddParameter("TravSpeed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Traversing", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("InJump", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("JumpOvertime", AnimatorControllerParameterType.Bool);
            var gp = ctrl.parameters;
            foreach (var p in gp) if (p.name == "Grounded") p.defaultBool = true; else if (p.name == "ClimbSpeed") p.defaultFloat = 1f;
            ctrl.parameters = gp;

            var layers = ctrl.layers;
            layers[0].iKPass = true;
            ctrl.layers = layers;
            var sm = ctrl.layers[0].stateMachine;

            var stand = ctrl.CreateBlendTreeInController("Stand", out var standTree, 0);
            stand.iKOnFeet = true;
            SetupTree(standTree, LoadClip(set.idle));
            AddDirectional(standTree, set.walk, 1.4f, "walk");
            AddDirectional(standTree, set.run, 3.5f, "run");
            AddClip(standTree, LoadClip(set.sprint), "F", 6f, "sprint");

            var crouch = ctrl.CreateBlendTreeInController("Crouch", out var crouchTree, 0);
            crouch.iKOnFeet = true;
            SetupTree(crouchTree, LoadClip(set.crouchIdle));
            AddDirectional(crouchTree, set.crouch, 1.2f, "crouch");

            // Jump states play the whole Synty jump (knee-bend, lift-off, flight, landing, recovery). Their time is
            // driven by JumpPhase, which CharacterAnimator computes from the motor's real wind-up, arc and touch-down
            // using the takeoff/landing points measured from each clip (see MeasureJump).
            AnimatorState JumpState(string name, string clipPath)
            {
                var st = sm.AddState(name);
                st.motion = LoadClip(clipPath);
                st.timeParameterActive = true;
                st.timeParameter = "JumpPhase";
                st.iKOnFeet = true;
                return st;
            }
            var jumpIdle = JumpState("JumpIdle", set.jumpIdle);
            var jumpRun = JumpState("JumpRun", set.jumpRun);
            var jumpSprint = JumpState("JumpSprint", set.jumpSprint);

            var air = sm.AddState("Fall");
            air.motion = LoadClip(set.fallShort) ?? LoadClip(set.fallLarge);
            var fallHeavy = sm.AddState("FallHeavy");
            fallHeavy.motion = LoadClip(set.fallLarge);

            var landSoft = sm.AddState("LandSoft");
            landSoft.iKOnFeet = true;
            landSoft.motion = LoadClip(set.landSoft);
            landSoft.speed = 1.25f;

            var landHard = sm.AddState("LandHard");
            landHard.iKOnFeet = true;
            landHard.motion = LoadClip(set.landHard);
            landHard.speed = 1.1f;

            // Use Vault Over Box (trimmed to takeoff -> clear sill -> land on both feet) when available:
            // it faces straight forward (+Z) and completes the full sill traversal, whereas Mixamo's
            // Climbing(Through Window) turns 90° left and cuts off mid-step.
            var climb = sm.AddState("Climb");
            var climbClip = LoadClip(set.vault) ?? LoadClip(set.climb);
            climb.motion = climbClip != null ? climbClip : LoadClip(set.idle);
            climb.iKOnFeet = false;
            climb.speedParameterActive = true;
            climb.speedParameter = "ClimbSpeed";
            climbLength = climbClip != null ? climbClip.length : 1f;

            sm.defaultState = stand;

            // Stand <-> Crouch
            Transition(stand, crouch, 0.2f).AddCondition(AnimatorConditionMode.If, 0, "Crouched");
            Transition(crouch, stand, 0.2f).AddCondition(AnimatorConditionMode.IfNot, 0, "Crouched");

            // Weighty Jump takeoff: Stand -> JumpIdle (0), JumpRun (1), JumpSprint (2)
            var toJumpIdle = Transition(stand, jumpIdle, 0.05f);
            toJumpIdle.AddCondition(AnimatorConditionMode.If, 0, "Jump");
            toJumpIdle.AddCondition(AnimatorConditionMode.Equals, 0, "JumpKind");

            var toJumpRun = Transition(stand, jumpRun, 0.05f);
            toJumpRun.AddCondition(AnimatorConditionMode.If, 0, "Jump");
            toJumpRun.AddCondition(AnimatorConditionMode.Equals, 1, "JumpKind");

            var toJumpSprint = Transition(stand, jumpSprint, 0.05f);
            toJumpSprint.AddCondition(AnimatorConditionMode.If, 0, "Jump");
            toJumpSprint.AddCondition(AnimatorConditionMode.Equals, 2, "JumpKind");

            // Out of a jump: back to locomotion when CharacterAnimator says the recovery is done, or into the
            // fall if the body keeps dropping past where a jump would have landed.
            foreach (var j in new[] { jumpIdle, jumpRun, jumpSprint })
            {
                var jToFall = Transition(j, air, 0.2f);
                jToFall.AddCondition(AnimatorConditionMode.If, 0, "JumpOvertime");
                var jToStand = Transition(j, stand, 0.18f);
                jToStand.AddCondition(AnimatorConditionMode.IfNot, 0, "InJump");
                jToStand.AddCondition(AnimatorConditionMode.IfNot, 0, "JumpOvertime");
                jToStand.AddCondition(AnimatorConditionMode.IfNot, 0, "Crouched");
                var jToCrouch = Transition(j, crouch, 0.18f);
                jToCrouch.AddCondition(AnimatorConditionMode.IfNot, 0, "InJump");
                jToCrouch.AddCondition(AnimatorConditionMode.If, 0, "Crouched");
            }

            // Walking off a ledge -> FallShort after brief AirTime grace so steps/kerbs don't flicker
            foreach (var from in new[] { stand, crouch })
            {
                var t = Transition(from, air, 0.2f);
                t.AddCondition(AnimatorConditionMode.IfNot, 0, "Grounded");
                t.AddCondition(AnimatorConditionMode.Greater, 0.24f, "AirTime");
            }

            // Long drops escalate from tucked FallShort -> full FallHeavy
            var toHeavyFall = Transition(air, fallHeavy, 0.2f);
            toHeavyFall.AddCondition(AnimatorConditionMode.Greater, 0.65f, "AirTime");

            // Fall / FallHeavy -> LandSoft / LandHard on touchdown
            foreach (var f in new[] { air, fallHeavy })
            {
                var fToSoft = Transition(f, landSoft, 0.07f);
                fToSoft.AddCondition(AnimatorConditionMode.If, 0, "Grounded");
                fToSoft.AddCondition(AnimatorConditionMode.IfNot, 0, "HardLand");

                var fToHard = Transition(f, landHard, 0.07f);
                fToHard.AddCondition(AnimatorConditionMode.If, 0, "Grounded");
                fToHard.AddCondition(AnimatorConditionMode.If, 0, "HardLand");
            }

            foreach (var l in new[] { landSoft, landHard })
            {
                var lToStand = l.AddTransition(stand);
                lToStand.hasExitTime = true;
                lToStand.exitTime = l == landHard ? 0.55f : 0.35f;
                lToStand.duration = 0.14f;
                lToStand.AddCondition(AnimatorConditionMode.IfNot, 0, "Crouched");

                var lToCrouch = l.AddTransition(crouch);
                lToCrouch.hasExitTime = true;
                lToCrouch.exitTime = 0.35f;
                lToCrouch.duration = 0.14f;
                lToCrouch.AddCondition(AnimatorConditionMode.If, 0, "Crouched");

                // Allow immediate re-jump out of landing recovery
                var lToJump0 = Transition(l, jumpIdle, 0.05f);
                lToJump0.AddCondition(AnimatorConditionMode.If, 0, "Jump");
                lToJump0.AddCondition(AnimatorConditionMode.Equals, 0, "JumpKind");

                var lToJump1 = Transition(l, jumpRun, 0.05f);
                lToJump1.AddCondition(AnimatorConditionMode.If, 0, "Jump");
                lToJump1.AddCondition(AnimatorConditionMode.Greater, 0, "JumpKind");
            }

            // Up and over (CharacterMotor.TryTraverse): one state per clip, each started by Trav + TravAnim, sped to
            // fit the segment, and back to standing when the motor says it's over.
            void TravState(string name, string clipPath, TraversalAnim anim)
            {
                var clip = LoadClip(clipPath);
                if (clip == null) return;
                var st = sm.AddState(name);
                st.motion = clip;
                st.speedParameterActive = true;
                st.speedParameter = "TravSpeed";
                var into = sm.AddAnyStateTransition(st);
                into.duration = 0.1f;
                into.canTransitionToSelf = false;
                into.AddCondition(AnimatorConditionMode.If, 0, "Trav");
                into.AddCondition(AnimatorConditionMode.Equals, (int)anim, "TravAnim");
                Transition(st, stand, 0.15f).AddCondition(AnimatorConditionMode.IfNot, 0, "Traversing");
            }
            TravState("TravVault", set.vault, TraversalAnim.Vault);
            TravState("TravHang", set.hang, TraversalAnim.JumpToHang);
            TravState("TravPullUp", set.pullUp, TraversalAnim.PullUp);
            TravState("TravDrop", set.drop, TraversalAnim.DropDown);

            // Window climb from anywhere, synced with motor.Climbing so the clip never lingers or cuts early
            var toClimb = sm.AddAnyStateTransition(climb);
            toClimb.duration = 0.12f;
            toClimb.canTransitionToSelf = false;
            toClimb.AddCondition(AnimatorConditionMode.If, 0, "Climb");
            var outClimb = Transition(climb, stand, 0.14f);
            outClimb.AddCondition(AnimatorConditionMode.IfNot, 0, "Climbing");

            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Survivor] Controller: {outputPath} (climb clip {climbLength:F2}s)");
            return ctrl;
        }

        static AnimatorStateTransition Transition(AnimatorState from, AnimatorState to, float duration)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = false;
            t.duration = duration;
            return t;
        }

        static void SetupTree(BlendTree tree, AnimationClip idle)
        {
            tree.blendType = BlendTreeType.FreeformDirectional2D;
            tree.blendParameter = "MoveX";
            tree.blendParameterY = "MoveZ";
            if (idle != null) tree.AddChild(idle, Vector2.zero);
        }

        static void AddDirectional(BlendTree tree, Dictionary<string, string> clips, float nominalSpeed, string label)
        {
            foreach (var kv in clips) AddClip(tree, LoadClip(kv.Value), kv.Key, nominalSpeed, label);
        }

        /// <summary>
        /// Places a clip at its own root velocity (x right, z forward, in the avatar's normalised units — the
        /// runtime divides the body's velocity by Animator.humanScale to match), so feet don't slide.
        /// </summary>
        static void AddClip(BlendTree tree, AnimationClip clip, string dir, float nominalSpeed, string label)
        {
            if (clip == null) { Debug.LogWarning($"[Survivor] Missing {label} {dir} clip"); return; }
            var v = clip.averageSpeed;
            var pos = new Vector2(v.x, v.z);
            if (pos.magnitude < 0.05f)
            {
                pos = NominalDir[dir] * nominalSpeed;
                Debug.LogWarning($"[Survivor] {clip.name}: no root speed measured, placed at nominal {pos}");
            }
            else Debug.Log($"[Survivor] {label,-6} {dir,-12} at ({pos.x:F2}, {pos.y:F2})  {clip.name}");
            tree.AddChild(clip, pos);
        }

        // ------------------------------------------------------------------ 3b. Jump measurement

        /// <summary>
        /// Samples a jump clip on the survivor and finds, from the feet: lift-off and touch-down (the longest
        /// stretch with both feet off the ground) and how high the feet are at each moment. For a standing jump
        /// it also finds where the knee-bend starts (hips dropping below their standing height before lift-off);
        /// running jumps get a short lead-in instead.
        /// </summary>
        static JumpProfile MeasureJump(GameObject survivorPrefab, AnimationClip clip, bool standing)
        {
            var prof = new JumpProfile();
            if (clip == null) return prof;
            prof.clip = clip.name;
            prof.length = clip.length;
            const int N = 120;
            var feet = new float[N + 1];
            var hips = new float[N + 1];
            var go = (GameObject)PrefabUtility.InstantiatePrefab(survivorPrefab);
            AnimationMode.StartAnimationMode();
            try
            {
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var anim = go.GetComponentInChildren<Animator>();
                var bones = new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftToes, HumanBodyBones.RightToes }
                    .Select(b => anim.GetBoneTransform(b)).Where(t => t != null).ToArray();
                var hipBone = anim.GetBoneTransform(HumanBodyBones.Hips);
                for (int i = 0; i <= N; i++)
                {
                    AnimationMode.BeginSampling();
                    AnimationMode.SampleAnimationClip(anim.gameObject, clip, clip.length * i / N);
                    AnimationMode.EndSampling();
                    feet[i] = bones.Length > 0 ? bones.Min(b => b.position.y) : 0f;
                    hips[i] = hipBone != null ? hipBone.position.y : 1f;
                }
            }
            finally
            {
                AnimationMode.StopAnimationMode();
                UnityEngine.Object.DestroyImmediate(go);
            }

            // Raw samples for checking the detector: Screenshots/survivor/jump_<clip>.csv
            Directory.CreateDirectory(Path.Combine(ProjectSetup.ScreenshotFolder, "survivor"));
            File.WriteAllLines(Path.Combine(ProjectSetup.ScreenshotFolder, "survivor", $"jump_{clip.name}.csv"),
                new[] { "t_sec,feet_min_y,hips_y" }.Concat(Enumerable.Range(0, N + 1).Select(i =>
                    $"{clip.length * i / N:F3},{feet[i]:F4},{hips[i]:F4}")));

            // Synty's in-place jump clips keep the hips level through the flight (the height lives in the
            // separate root-motion versions), so the flight can't be read from the feet leaving the ground. What
            // every clip does show is two deep hip dips: the knee-bend before lift-off and the absorb after
            // touch-down. Lift-off = the hips straightening again after the first; touch-down = the last moment the
            // legs are still long before the second.
            int Idx(float sec) => Mathf.Clamp(Mathf.RoundToInt(sec / clip.length * N), 0, N);
            var dips = new List<int>();
            for (int i = 1; i < N; i++)
                if (hips[i] <= hips[i - 1] && hips[i] < hips[i + 1]) dips.Add(i);
            int minGap = Idx(0.35f);
            var deep = dips.OrderBy(i => hips[i]).ToList();
            int d1 = -1, d2 = -1;
            if (deep.Count > 0)
            {
                int a = deep[0];
                int b = deep.Skip(1).FirstOrDefault(i => Mathf.Abs(i - a) >= minGap);
                if (b > 0) { d1 = Mathf.Min(a, b); d2 = Mathf.Max(a, b); }
            }
            if (d1 < 0)
            {
                Debug.LogWarning($"[Survivor] {clip.name}: couldn't find the knee-bend and landing dips, using default timings");
                return prof;
            }
            float median = hips.OrderBy(h => h).ElementAt(N / 2);
            int takeoff = d1;
            while (takeoff < d2 && hips[takeoff] < median - 0.03f) takeoff++;
            float legsLong = Enumerable.Range(takeoff, d2 - takeoff + 1).Max(i => hips[i]);
            float thresh = hips[d2] + 0.7f * (legsLong - hips[d2]);
            int landing = d2;
            while (landing > takeoff && hips[landing] < thresh) landing--;
            int windStart = d1;
            if (standing) { float stand = hips[0]; while (windStart > 0 && hips[windStart] < stand - 0.02f) windStart--; }
            else while (windStart > 0 && hips[windStart - 1] >= hips[windStart]) windStart--; // back to the stride's high point

            prof.windupStart = (float)windStart / N;
            prof.takeoff = (float)takeoff / N;
            prof.landing = (float)landing / N;
            prof.lift = AnimationCurve.Constant(0f, 1f, 0f); // nothing to cancel: the pose never rises
            float flight = (prof.landing - prof.takeoff) * clip.length;
            if (flight < 0.2f || flight > 1.0f)
                Debug.LogWarning($"[Survivor] {clip.name}: flight looks wrong ({flight:F2}s) - check the CSV / jump_frames.png");
            Debug.Log($"[Survivor] Jump {clip.name} ({clip.length:F2}s): knee-bend {prof.windupStart * clip.length:F2}s, lift-off {prof.takeoff * clip.length:F2}s, " +
                      $"touch-down {prof.landing * clip.length:F2}s (flight {flight:F2}s)");
            return prof;
        }

        // ------------------------------------------------------------------ 3c. Up-and-over measurement

        /// <summary>
        /// Clip lengths, and where the hands and feet sit (above the feet transform) at the start and end of the
        /// hang, pull-up and drop clips, so the motor can put the hands on the top edge and the feet on the ground.
        /// </summary>
        static TraversalTuning MeasureTraversal(GameObject survivorPrefab, ClipSet set)
        {
            var t = new TraversalTuning();
            var vault = LoadClip(set.vault);
            if (vault != null) t.vaultLength = vault.length;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(survivorPrefab);
            AnimationMode.StartAnimationMode();
            try
            {
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var anim = go.GetComponentInChildren<Animator>();
                var hands = new[] { HumanBodyBones.LeftHand, HumanBodyBones.RightHand }.Select(anim.GetBoneTransform).Where(b => b != null).ToArray();
                var feet = new[] { HumanBodyBones.LeftFoot, HumanBodyBones.RightFoot, HumanBodyBones.LeftToes, HumanBodyBones.RightToes }
                    .Select(anim.GetBoneTransform).Where(b => b != null).ToArray();
                (float hands, float feet) At(AnimationClip c, float time)
                {
                    AnimationMode.BeginSampling();
                    AnimationMode.SampleAnimationClip(anim.gameObject, c, time);
                    AnimationMode.EndSampling();
                    // Relative to the animated object, in case sampling moved it by the clip's root motion.
                    float baseY = anim.transform.position.y;
                    return (hands.Length > 0 ? hands.Max(b => b.position.y) - baseY : 2f, feet.Length > 0 ? feet.Min(b => b.position.y) - baseY : 0f);
                }
                var hang = LoadClip(set.hang);
                if (hang != null) { t.jumpToHangLength = hang.length; t.hangHands = At(hang, hang.length).hands; }
                var pull = LoadClip(set.pullUp);
                if (pull != null) { t.pullUpLength = pull.length; t.pullUpHandsStart = At(pull, 0f).hands; t.pullUpFeetEnd = At(pull, pull.length).feet; }
                var drop = LoadClip(set.drop);
                if (drop != null) { t.dropLength = drop.length; t.dropFeetStart = At(drop, 0f).feet; t.dropFeetEnd = At(drop, drop.length).feet; }
            }
            finally
            {
                AnimationMode.StopAnimationMode();
                UnityEngine.Object.DestroyImmediate(go);
            }
            Debug.Log($"[Survivor] Up-and-over: vault {t.vaultLength:F2}s, hang {t.jumpToHangLength:F2}s (hands {t.hangHands:F2} m), " +
                      $"pull-up {t.pullUpLength:F2}s (hands {t.pullUpHandsStart:F2} -> feet {t.pullUpFeetEnd:F2} m), drop {t.dropLength:F2}s (feet {t.dropFeetStart:F2} -> {t.dropFeetEnd:F2} m)");
            return t;
        }

        // ------------------------------------------------------------------ 4. Prefab

        static void BuildPrefab(GameObject survivorPrefab, AnimatorController controller, float climbLength, JumpProfile[] jumps, TraversalTuning trav)
        {
            var root = new GameObject(PlayerSpawner.SurvivorResource);
            try
            {
                root.AddComponent<CharacterController>();
                root.AddComponent<CharacterMotor>().traversal = trav;
                root.AddComponent<PlayerController>();
                root.AddComponent<SurvivorAppearanceDriver>().fallbackController = controller;
                var model = (GameObject)PrefabUtility.InstantiatePrefab(survivorPrefab, root.transform);
                model.transform.localPosition = Vector3.zero;
                model.transform.localRotation = Quaternion.identity;
                var animator = model.GetComponentInChildren<Animator>();
                if (animator == null) throw new Exception($"{survivorPrefab.name} has no Animator");
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var sa = animator.gameObject.AddComponent<CharacterAnimator>();
                sa.climbClipLength = climbLength;
                sa.jumpProfiles = jumps;
                FixMaterials(model);
                foreach (var c in model.GetComponentsInChildren<Collider>()) UnityEngine.Object.DestroyImmediate(c);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                Debug.Log($"[Survivor] Prefab: {PrefabPath} ({survivorPrefab.name})");
            }
            finally { UnityEngine.Object.DestroyImmediate(root); }
        }

        /// <summary>
        /// Sidekick materials use the shader that ships with the (separate, free) Sidekick Character Tool. Without
        /// it they render magenta, so fall back to a URP Lit copy that keeps the colour map.
        /// </summary>
        static void FixMaterials(GameObject model)
        {
            var made = new Dictionary<Material, Material>(); // source -> fallback, so shared materials share one
            foreach (var r in model.GetComponentsInChildren<Renderer>())
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null || (m.shader != null && m.shader.isSupported && m.shader.name != "Hidden/InternalErrorShader")) continue;
                    if (made.TryGetValue(m, out var done)) { mats[i] = done; changed = true; continue; }
                    string path = $"{CharacterFolder}/{m.name}_URP.mat";
                    AssetDatabase.DeleteAsset(path);
                    var lit = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    var tex = SavedTexture(m, "_ColorMap") ?? SavedTexture(m, "_MainTex");
                    lit.SetTexture("_BaseMap", tex);
                    lit.SetTexture("_MainTex", tex);
                    lit.SetFloat("_Smoothness", 0.15f);
                    AssetDatabase.CreateAsset(lit, path);
                    Debug.Log($"[Survivor] {m.name}: Sidekick shader not installed, using URP Lit fallback {path} with colour map {(tex != null ? tex.name : "MISSING")}");
                    made[m] = lit;
                    mats[i] = lit;
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }
        }

        /// <summary>
        /// A texture the material has saved, read from the serialized data: with its shader missing, Unity's
        /// Material API can't see properties like _ColorMap even though they're still stored.
        /// </summary>
        static Texture SavedTexture(Material m, string property)
        {
            var envs = new SerializedObject(m).FindProperty("m_SavedProperties.m_TexEnvs");
            if (envs == null) return null;
            for (int i = 0; i < envs.arraySize; i++)
            {
                var e = envs.GetArrayElementAtIndex(i);
                if (e.FindPropertyRelative("first")?.stringValue != property) continue;
                return e.FindPropertyRelative("second.m_Texture")?.objectReferenceValue as Texture;
            }
            return null;
        }

        // ------------------------------------------------------------------ 5. Pose check

        static void CapturePoses(ClipSet set, TraversalTuning trav)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = Vector3.one * 3f;
            var groundMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.45f, 0.47f, 0.45f) };
            ground.GetComponent<Renderer>().sharedMaterial = groundMat;

            var poses = new List<(string label, AnimationClip clip, float t)>
            {
                ("idle", LoadClip(set.idle), 0.3f),
                ("walk", LoadClip(set.walk["FwdStrafeF"]), 0.25f),
                ("run", LoadClip(set.run["FwdStrafeF"]), 0.25f),
                ("sprint", LoadClip(set.sprint), 0.25f),
                ("crouch", LoadClip(set.crouch["FwdStrafeF"]), 0.25f),
                ("jump pre", LoadClip(set.jumpIdle), 0.12f),
                ("land", LoadClip(set.landSoft), 0.25f),
                ("climb", LoadClip(set.vault) ?? LoadClip(set.climb), 0.38f),
            };
            var instances = new List<GameObject>();
            AnimationMode.StartAnimationMode();
            try
            {
                AnimationMode.BeginSampling();
                for (int i = 0; i < poses.Count; i++)
                {
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    go.transform.position = new Vector3((i - (poses.Count - 1) * 0.5f) * 1.3f, 0f, 0f);
                    go.transform.rotation = Quaternion.Euler(0f, 150f, 0f);
                    instances.Add(go);
                    var anim = go.GetComponentInChildren<Animator>();
                    var clip = poses[i].clip;
                    if (clip != null) AnimationMode.SampleAnimationClip(anim.gameObject, clip, clip.length * poses[i].t);
                }
                AnimationMode.EndSampling();
                Directory.CreateDirectory(Path.Combine(ProjectSetup.ScreenshotFolder, "survivor"));
                ProjectSetup.Shot("survivor/poses.png", new Vector3(0f, 1.4f, -12f), Quaternion.Euler(5f, 0f, 0f), false, 0f);
                // Close-up of the crouched survivor's feet (index 4) to verify zero ankle/foot deformation
                var crouchPos = instances[4].transform.position;
                ProjectSetup.Shot("survivor/crouch_feet.png", crouchPos + new Vector3(0.4f, 0.75f, -2.0f), Quaternion.Euler(14f, -12f, 0f), false, 0f);
                Debug.Log("[Survivor] Poses: " + string.Join(", ", poses.Select(p => p.label + (p.clip == null ? " (missing)" : ""))));

                // Climb frame strip (t = 0.0 .. 1.0) with hips height & facing diagnostics
                foreach (var go in instances) UnityEngine.Object.DestroyImmediate(go);
                instances.Clear();
                var climbClip = LoadClip(set.climb);
                if (climbClip != null)
                {
                    float[] ts = { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 1f };
                    AnimationMode.BeginSampling();
                    for (int i = 0; i < ts.Length; i++)
                    {
                        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                        go.transform.position = new Vector3((i - (ts.Length - 1) * 0.5f) * 1.6f, 0f, 0f);
                        go.transform.rotation = Quaternion.identity; // facing +Z (away from camera at -Z, viewed from side-front)
                        instances.Add(go);
                        var anim = go.GetComponentInChildren<Animator>();
                        AnimationMode.SampleAnimationClip(anim.gameObject, climbClip, climbClip.length * ts[i]);
                        var hips = anim.GetBoneTransform(HumanBodyBones.Hips);
                        var head = anim.GetBoneTransform(HumanBodyBones.Head);
                        if (hips != null)
                        {
                            var relHips = go.transform.InverseTransformPoint(hips.position);
                            var hipsFwd = go.transform.InverseTransformDirection(hips.forward);
                            Debug.Log($"[Survivor] Climb t={ts[i]:F1}: hipsLocal=({relHips.x:F2}, {relHips.y:F2}, {relHips.z:F2}) headY={(head != null ? go.transform.InverseTransformPoint(head.position).y : 0f):F2} hipsFwd=({hipsFwd.x:F2}, {hipsFwd.z:F2})");
                        }
                    }
                    AnimationMode.EndSampling();
                    ProjectSetup.Shot("survivor/climb_frames.png", new Vector3(0f, 1.35f, -7.8f), Quaternion.Euler(6f, 0f, 0f), false, 0f);
                }

                foreach (var go in instances) UnityEngine.Object.DestroyImmediate(go);
                instances.Clear();
                var vaultClip = LoadClip(set.vault);
                if (vaultClip != null)
                {
                    float[] ts = { 0f, 0.2f, 0.4f, 0.6f, 0.8f, 1f };
                    AnimationMode.BeginSampling();
                    for (int i = 0; i < ts.Length; i++)
                    {
                        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                        go.transform.position = new Vector3((i - (ts.Length - 1) * 0.5f) * 1.6f, 0f, 0f);
                        go.transform.rotation = Quaternion.Euler(0f, 90f, 0f); // side view: +Z goes right
                        instances.Add(go);
                        var anim = go.GetComponentInChildren<Animator>();
                        AnimationMode.SampleAnimationClip(anim.gameObject, vaultClip, vaultClip.length * ts[i]);
                        var hips = anim.GetBoneTransform(HumanBodyBones.Hips);
                        var head = anim.GetBoneTransform(HumanBodyBones.Head);
                        if (hips != null)
                        {
                            var relHips = go.transform.InverseTransformPoint(hips.position);
                            var hipsFwd = go.transform.InverseTransformDirection(hips.forward);
                            Debug.Log($"[Survivor] Vault ({vaultClip.length:F2}s) t={ts[i]:F1}: hipsLocal=({relHips.x:F2}, {relHips.y:F2}, {relHips.z:F2}) headY={(head != null ? go.transform.InverseTransformPoint(head.position).y : 0f):F2} hipsFwd=({hipsFwd.x:F2}, {hipsFwd.z:F2})");
                        }
                    }
                    AnimationMode.EndSampling();
                    ProjectSetup.Shot("survivor/vault_frames.png", new Vector3(0f, 1.35f, -7.8f), Quaternion.Euler(6f, 0f, 0f), false, 0f);
                }

                // Jump_Idle frame strip to verify exact precursor crouch -> extension -> air tuck timing
                foreach (var go in instances) UnityEngine.Object.DestroyImmediate(go);
                instances.Clear();
                var jumpClip = LoadClip(set.jumpIdle);
                if (jumpClip != null)
                {
                    float[] ts = { 0f, 0.15f, 0.30f, 0.50f, 0.75f, 1f };
                    AnimationMode.BeginSampling();
                    for (int i = 0; i < ts.Length; i++)
                    {
                        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                        go.transform.position = new Vector3((i - (ts.Length - 1) * 0.5f) * 1.4f, 0f, 0f);
                        go.transform.rotation = Quaternion.Euler(0f, 110f, 0f);
                        instances.Add(go);
                        var anim = go.GetComponentInChildren<Animator>();
                        AnimationMode.SampleAnimationClip(anim.gameObject, jumpClip, jumpClip.length * ts[i]);
                        var hips = anim.GetBoneTransform(HumanBodyBones.Hips);
                        if (hips != null)
                            Debug.Log($"[Survivor] JumpIdle ({jumpClip.length:F2}s) t={ts[i]:F2} ({jumpClip.length * ts[i]:F2}s): hipsY={go.transform.InverseTransformPoint(hips.position).y:F2}");
                    }
                    AnimationMode.EndSampling();
                    ProjectSetup.Shot("survivor/jump_frames.png", new Vector3(0f, 1.35f, -7.4f), Quaternion.Euler(6f, 0f, 0f), false, 0f);
                }

                // Full up-and-over composite against a real 1.8 m wooden fence using the exact Traversal.Plan positions!
                foreach (var go in instances) UnityEngine.Object.DestroyImmediate(go);
                instances.Clear();
                var fenceMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.68f, 0.52f, 0.34f) };
                var fenceObstacle = new Traversal.Obstacle
                {
                    facePoint = new Vector3(0f, 0f, 0.35f),
                    dir = Vector3.forward,
                    height = 1.8f,
                    thickness = 0.12f,
                    thick = false,
                    top = new Vector3(0f, 1.8f, 0.41f),
                    landing = new Vector3(0f, 0f, 0.95f),
                };
                var plan = Traversal.Plan(Vector3.zero, fenceObstacle, trav);
                var samples = new List<(int seg, float t)>
                {
                    (0, 0.25f), (0, 0.95f),
                    (1, 0.05f), (1, 0.35f), (1, 0.65f), (1, 0.95f),
                    (2, 0.05f), (2, 0.38f), (2, 0.72f), (2, 0.98f),
                };
                var clipByAnim = new Dictionary<TraversalAnim, AnimationClip>
                {
                    { TraversalAnim.JumpToHang, LoadClip(set.hang) },
                    { TraversalAnim.PullUp, LoadClip(set.pullUp) },
                    { TraversalAnim.DropDown, LoadClip(set.drop) },
                };
                AnimationMode.BeginSampling();
                for (int i = 0; i < samples.Count; i++)
                {
                    var (si, st) = samples[i];
                    if (si >= plan.Count) continue;
                    var seg = plan[si];
                    float slotX = (i - (samples.Count - 1) * 0.5f) * 1.45f;

                    // Reference 1.8 m fence at each slot (oriented along world Z, so from side view at -Z, forward is +X)
                    var fence = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    fence.transform.position = new Vector3(slotX + 0.41f, 0.9f, 0f);
                    fence.transform.localScale = new Vector3(0.12f, 1.8f, 0.75f);
                    fence.GetComponent<Renderer>().sharedMaterial = fenceMat;
                    instances.Add(fence);

                    float moveT = seg.anim == TraversalAnim.DropDown ? Mathf.Clamp01(st / 0.72f) : st;
                    var p = Vector3.Lerp(seg.from, seg.to, moveT);
                    p.y = Mathf.Lerp(seg.from.y, seg.to.y, Mathf.SmoothStep(0f, 1f, moveT));

                    var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
                    // Map plan's +Z forward onto screen-right (+X) for a crisp side view
                    go.transform.position = new Vector3(slotX + p.z, p.y, 0f);
                    go.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
                    instances.Add(go);

                    var anim = go.GetComponentInChildren<Animator>();
                    if (clipByAnim.TryGetValue(seg.anim, out var c) && c != null)
                    {
                        AnimationMode.SampleAnimationClip(anim.gameObject, c, c.length * st);
                        // Strip root XZ offset as applyRootMotion=false does at runtime, keeping baked Y intact
                        var hips = anim.GetBoneTransform(HumanBodyBones.Hips);
                        if (hips != null)
                        {
                            float hipsShiftX = hips.position.x - go.transform.position.x;
                            if (Mathf.Abs(hipsShiftX) > 0.35f) go.transform.position -= Vector3.right * (hipsShiftX * 0.6f);
                        }
                    }
                }
                AnimationMode.EndSampling();
                ProjectSetup.Shot("survivor/fence_climb.png", new Vector3(0f, 1.45f, -13.5f), Quaternion.Euler(4f, 0f, 0f), false, 0f);
            }
            finally
            {
                AnimationMode.StopAnimationMode();
                foreach (var go in instances) UnityEngine.Object.DestroyImmediate(go);
            }
        }

        static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }

    /// <summary>
    /// Import settings for clips copied into Assets/_Local/Animations: Humanoid (avatar from the file), no
    /// materials, looping locomotion with root rotation and height baked in (horizontal root motion is left out of
    /// the pose so the blend tree can measure each clip's speed; the Animator ignores it at runtime). The Mixamo
    /// window climb doesn't loop and leaves its height out too, since the code moves the body over the sill.
    /// </summary>
    public class SurvivorClipImporter : AssetPostprocessor
    {
        public static Avatar SidekickAvatar;

        bool Ours => assetPath.StartsWith(SurvivorSetup.ClipFolder + "/");
        bool IsMixamo => assetPath.Contains("/Mixamo/") && !assetPath.Contains("A_Trav_HopToGrab");
        bool IsClimb => assetPath.Contains("/Mixamo/");
        bool IsVault => assetPath.Contains("Vault Over Box");
        bool IsHopGrab => assetPath.Contains("A_Trav_HopToGrab");
        bool IsPullUp => assetPath.Contains("Braced Hang To Crouch");
        bool IsDrop => assetPath.Contains("Jumping Down");
        bool IsOneShot => IsClimb || assetPath.Contains("_Jump_") || assetPath.Contains("_Land_");

        static Avatar ResolveSidekickAvatar()
        {
            if (SidekickAvatar != null) return SidekickAvatar;
            SidekickAvatar = AssetDatabase.LoadAssetAtPath<Avatar>(
                "Assets/Synty/SidekickCharacters/Characters/ApocalypseSurvivors/ApocalypseSurvivor_01/Meshes/ApocalypseSurvivor_01-avatar.asset");
            return SidekickAvatar;
        }

        void OnPreprocessModel()
        {
            if (!Ours) return;
            var mi = (ModelImporter)assetImporter;
            mi.animationType = ModelImporterAnimationType.Human;
            var sidekickAvatar = !IsMixamo ? ResolveSidekickAvatar() : null;
            if (sidekickAvatar != null)
            {
                mi.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
                mi.sourceAvatar = sidekickAvatar;
            }
            else
            {
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            }
            mi.importAnimation = true;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importCameras = false;
            mi.importLights = false;
        }

        void OnPreprocessAnimation()
        {
            if (!Ours) return;
            var mi = (ModelImporter)assetImporter;
            var clips = mi.defaultClipAnimations;
            bool climb = IsClimb;
            bool vault = IsVault;
            bool oneShot = IsOneShot;
            foreach (var c in clips)
            {
                float span = c.lastFrame - c.firstFrame;
                float f0 = c.firstFrame;
                if (vault)
                {
                    // Trim Mixamo's Vault Over Box right after both feet land (skip the long crouch-hide tail).
                    c.lastFrame = f0 + Mathf.Round(span * 0.56f);
                }
                else if (IsHopGrab)
                {
                    // Trim Sidekick Jump_Idle to crisp knee-bend -> upward reach with hands raised to grab the fence top.
                    c.firstFrame = f0 + Mathf.Round(span * 0.11f);
                    c.lastFrame = f0 + Mathf.Round(span * 0.36f);
                }
                else if (IsPullUp)
                {
                    // Trim slight trailing hold so the knee-first pull-up hands straight off to the drop over the far side.
                    c.lastFrame = f0 + Mathf.Round(span * 0.90f);
                }
                else if (IsDrop)
                {
                    // Trim Jumping Down (A): start crouched on top of the fence (0.16) and end right after standing upright (0.76).
                    c.firstFrame = f0 + Mathf.Round(span * 0.16f);
                    c.lastFrame = f0 + Mathf.Round(span * 0.76f);
                }
                // Jump clips stay whole: CharacterAnimator drives their time from the real jump.
                c.loopTime = !oneShot;
                c.lockRootRotation = true;
                c.keepOriginalOrientation = true;
                // Keep vertical motion baked into every clip (including Traversal!) so MeasureTraversal and
                // runtime (applyRootMotion = false) agree to the millimetre on hands-on-top & feet-on-top heights.
                c.lockRootHeightY = true;
                c.keepOriginalPositionY = true;
                c.heightFromFeet = !climb && !assetPath.Contains("_Jump_") && !assetPath.Contains("_InAir_");
                c.lockRootPositionXZ = false;
            }
            mi.clipAnimations = clips;
        }
    }
}
