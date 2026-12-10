using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using SyntyGame.Zombies;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SyntyGame.Editor.Setup
{
    /// <summary>
    /// Builds the zombie body's animation side from MoCap Online Zombie Pro (imported at Assets/Zombie_27) and a few
    /// Mixamo zombie clips. Everything lands in the git-ignored Assets/_Local:
    ///
    ///   1. Sets the MoCap clips to Humanoid (<see cref="ZombieMocapImporter"/>) and copies the Mixamo swipe, bite,
    ///      scream and flinch clips out of the zips.
    ///   2. Picks the clip for every <see cref="ZombieAction"/>. Falls and deaths are matched to the hit direction
    ///      by measuring which way each clip actually travels, not by its name.
    ///   3. Generates Zombie.controller (idle / shamble / chase / sprint on one Speed line, crawl, actions, down
    ///      and dead holds, window climb) plus one override controller per movement style (MoCap walk/chase/sprint
    ///      sets 1-5), with each style's recorded speeds.
    ///   4. Saves Resources/ZombieAnimSet.asset (what <see cref="ZombieFactory"/> and Play as Zombie use), writes
    ///      Screenshots/zombies/body_clips.txt and renders pose strips of every action and style.
    ///
    /// Needs the zombie roster (Build Zombie Roster and Gallery) and MoCap Zombie Pro imported. Menu:
    /// SyntyGame/Zombies/Build Zombie Body. Command line:
    ///   Unity.exe -batchmode -projectPath C:\Dev\synty_game
    ///     -executeMethod SyntyGame.Editor.Setup.ZombieBodySetup.BatchBuild -logFile zombiebody.log [-syntyGame "D:\..."]
    /// </summary>
    public static class ZombieBodySetup
    {
        public const string MocapRoot = "Assets/Zombie_27/Animation";
        const string MocapRootMotion = MocapRoot + "/Root_Motion";
        const string BodyFolder = ZombieSetup.Root + "/Body";
        const string ControllerPath = BodyFolder + "/Zombie.controller";
        const string AnimSetPath = SurvivorSetup.LocalRoot + "/Resources/" + ZombieAnimSet.ResourceName + ".asset";
        const string MixamoFolder = ZombieSetup.ClipFolder + "/Mixamo";
        const int Styles = 5;

        [MenuItem("SyntyGame/Zombies/Build Zombie Body")]
        public static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.GetActiveScene().path;
            Build(ZombieSetup.Options.FromCommandLine());
            if (!string.IsNullOrEmpty(scene)) EditorSceneManager.OpenScene(scene);
        }

        public static void BatchBuild()
        {
            try
            {
                Build(ZombieSetup.Options.FromCommandLine());
                Debug.Log("[ZombieBody] Done.");
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        // ------------------------------------------------------------------ build

        class Pick
        {
            public ZombieAction action;
            public string path;
            public AnimationClip clip;
            public bool mirror;
            public string note;
        }

        public static void Build(ZombieSetup.Options o)
        {
            if (!AssetDatabase.IsValidFolder(MocapRootMotion))
                throw new Exception($"{MocapRootMotion} not found. Import MoCap Online Zombie Pro first: extract Unity_Zombie_27_Pro.unitypackage from " +
                                    "Unity_Zombie_27_Pro.zip and run Unity -batchmode -projectPath <project> -importPackage <that .unitypackage> -quit");
            ZombieSetup.EnsureFolder(BodyFolder);
            ZombieSetup.EnsureFolder(MixamoFolder);
            Directory.CreateDirectory(Path.Combine(ProjectSetup.ScreenshotFolder, ZombieSetup.ShotDir));
            var report = new StringBuilder($"Zombie body clips, {DateTime.Now:yyyy-MM-dd HH:mm}\n\n");

            // 1. Clips
            var mocap = MocapClips();
            Debug.Log($"[ZombieBody] {mocap.Count} MoCap clips under {MocapRootMotion}");
            var mixamo = CopyMixamo(o);

            AnimationClip Mocap(string name, bool required = true)
            {
                if (mocap.TryGetValue(name, out var path)) return SurvivorSetup.LoadClip(path);
                if (required) Debug.LogWarning($"[ZombieBody] MoCap clip {name} not found");
                return null;
            }
            AnimationClip Mix(string key) => mixamo.TryGetValue(key, out var p) ? SurvivorSetup.LoadClip(p) : null;

            // 2. Styles
            var styleClips = new List<(string name, AnimationClip idle, AnimationClip shamble, AnimationClip chase, AnimationClip sprint)>();
            string[] idles = { "Zombie_Idle_1_v2", "Zombie_Idle_2", "Zombie_Idle_3", "Zombie_Idle_4", "Zombie_Idle_1_v2" };
            for (int s = 1; s <= Styles; s++)
            {
                var idle = Mocap(idles[s - 1]);
                var shamble = Mocap($"Zombie_Walk_F_{s}_Loop");
                var chase = Mocap($"Zombie_Chase_{s}_Loop", false) ?? Mocap($"Zombie_Chase_{s}_Full_Loop");
                var sprint = Mocap($"Zombie_HyperChase_{s}_Loop");
                if (idle == null || shamble == null || chase == null || sprint == null) { Debug.LogWarning($"[ZombieBody] Style {s} incomplete, skipped"); continue; }
                styleClips.Add(($"MoCap {s}", idle, shamble, chase, sprint));
            }
            if (styleClips.Count == 0) throw new Exception("No complete movement style found in the MoCap clips");
            var crawl = Mocap("Zombie_Crawl_1_Loop");

            // 3. Actions
            var picks = new Dictionary<ZombieAction, Pick>();
            void Set(ZombieAction a, AnimationClip c, string note, bool mirror = false)
            {
                if (c == null) { Debug.LogWarning($"[ZombieBody] No clip for {a}"); return; }
                picks[a] = new Pick { action = a, clip = c, path = AssetDatabase.GetAssetPath(c), mirror = mirror, note = note };
            }
            Set(ZombieAction.Attack, Mix("attack") ?? Mocap("Zombie_Atk_Arms_3_SHORT_Loop"), "swipe");
            Set(ZombieAction.Bite, Mix("bite") ?? Mocap("Zombie_Atk_Loop_1"), "grab and bite");
            Set(ZombieAction.Scream, Mix("scream") ?? styleClips[0].idle, "scream");
            Set(ZombieAction.HitFront, Mix("hit") ?? Mocap("Zombie_Atk_KnockBack_1"), "flinch");
            Set(ZombieAction.HitBack, Mix("hit2") ?? Mix("hit"), "flinch");
            Set(ZombieAction.HitLeft, Mix("hit"), "flinch");
            Set(ZombieAction.HitRight, Mix("hit"), "flinch (mirrored)", true);
            Set(ZombieAction.Knockback, Mocap("Zombie_Atk_KnockBack_1"), "stumble back");
            Set(ZombieAction.StandToCrawl, Mocap("Zombie_Stand to_Crawl_1", false) ?? Mocap("Zombie_Stand_to_Crawl_1"), "drop to crawl");
            Set(ZombieAction.CrawlToStand, Mocap("Zombie_Crawl_1_to_Stand"), "crawl to stand");

            // Falls and deaths by measured travel: a hit from the front pushes it backwards (-Z), and so on.
            var falls = new[] { "Back", "Forward", "Left", "Right" }.Select(d => Mocap($"Zombie_Death_Hit_{d}_1_Start")).Where(c => c != null).ToList();
            var deaths = new[] { "Zombie_Death_Back_Mid_1", "Zombie_Death_Forward_1", "Zombie_Death_Left_1", "Zombie_Death_Right_1" }.Select(n => Mocap(n)).Where(c => c != null).ToList();
            report.AppendLine("Travel of each fall / death clip (x right, z forward, metres):");
            foreach (var c in falls.Concat(deaths)) report.AppendLine($"  {c.name,-36} {Travel(c).x,6:F2} {Travel(c).z,6:F2}  ({c.length:F2} s)");
            report.AppendLine();
            AnimationClip Most(List<AnimationClip> set, Func<Vector3, float> score) => set.OrderByDescending(c => score(Travel(c))).FirstOrDefault();
            var fallBack = Most(falls, v => -v.z);   // pushed backwards: lands on its back
            var fallFace = Most(falls, v => v.z);    // pushed forwards: lands on its face
            Set(ZombieAction.KnockDownFront, fallBack, "fall on back");
            Set(ZombieAction.KnockDownBack, fallFace, "fall on face");
            // A MoCap fall is a stagger (_Start) and a landing that ends lying still (_End); MoCap has no get-up from
            // the floor, so the get-ups are Mixamo stand-ups, matched by whether they start face up or face down.
            var model = PoseModel();
            var landBack = EndOf(fallBack, mocap);
            var landFace = EndOf(fallFace, mocap);
            report.AppendLine("Lying poses (hips above feet, which way the chest faces: + up, - down):");
            foreach (var c in new[] { landBack, landFace }.Where(c => c != null))
            {
                var e = DownPose(c, model, 1f);
                report.AppendLine($"  {c.name,-36} ends: hips {e.hips:F2} m, chest {e.facing:+0.00;-0.00}");
            }
            var standUps = new[] { "standup", "standup2", "standup3" }.Select(Mix).Where(c => c != null)
                .Select(c => (clip: c, start: DownPose(c, model, 0f), end: DownPose(c, model, 1f))).ToList();
            foreach (var u in standUps)
                report.AppendLine($"  {AssetDatabase.GetAssetPath(u.clip).Split('/').Last(),-36} starts: hips {u.start.hips:F2} m, chest {u.start.facing:+0.00;-0.00}; ends: hips {u.end.hips:F2} m ({u.clip.length:F2} s)");
            report.AppendLine();
            var getUps = standUps.Where(u => u.start.hips < 0.45f && u.end.hips > 0.6f).ToList();
            AnimationClip GetUpFrom(bool faceUp) =>
                getUps.Where(u => (u.start.facing > 0f) == faceUp).OrderByDescending(u => Mathf.Abs(u.start.facing)).Select(u => u.clip).FirstOrDefault()
                ?? getUps.Select(u => u.clip).FirstOrDefault() ?? Mix("standup");
            Set(ZombieAction.GetUp, GetUpFrom(true), "get up from back");
            Set(ZombieAction.GetUpFromFront, GetUpFrom(false), "get up from face");
            Set(ZombieAction.DieFront, Most(deaths, v => -v.z), "die, falls back");
            Set(ZombieAction.DieBack, Most(deaths, v => v.z), "die, falls forward");
            Set(ZombieAction.DieLeft, Most(deaths, v => v.x), "die, hit from left");
            Set(ZombieAction.DieRight, Most(deaths, v => -v.x), "die, hit from right");

            var climb = SurvivorSetup.LoadClip($"{SurvivorSetup.ClipFolder}/Mixamo/X Bot@Vault Over Box.fbx")
                        ?? SurvivorSetup.LoadClip($"{SurvivorSetup.ClipFolder}/Mixamo/X Bot@Climbing(Through Window).fbx");
            if (climb == null) Debug.LogWarning("[ZombieBody] No window climb clip (run Build Survivor Player first); zombies will climb in their idle.");

            // 4. Controller and styles
            var landings = new Dictionary<ZombieAction, AnimationClip> { [ZombieAction.KnockDownFront] = landBack, [ZombieAction.KnockDownBack] = landFace };
            var ctrl = BuildController(styleClips[0], crawl, picks, climb ?? styleClips[0].idle, landings);
            var set = AssetDatabase.LoadAssetAtPath<ZombieAnimSet>(AnimSetPath);
            if (set == null) { set = ScriptableObject.CreateInstance<ZombieAnimSet>(); AssetDatabase.CreateAsset(set, AnimSetPath); }
            var styles = new List<ZombieAnimSet.Style>();
            float crawlSpeed = crawl != null ? Mathf.Max(0.2f, Flat(crawl)) : 0.5f;
            report.AppendLine("Movement styles (recorded root speed, m/s for a human-scale 1 body):");
            for (int i = 0; i < styleClips.Count; i++)
            {
                var sc = styleClips[i];
                RuntimeAnimatorController rc = ctrl;
                if (i > 0)
                {
                    string path = $"{BodyFolder}/Zombie_Style{i + 1}.overrideController";
                    AssetDatabase.DeleteAsset(path);
                    var ov = new AnimatorOverrideController(ctrl) { name = $"Zombie_Style{i + 1}" };
                    var pairs = new List<KeyValuePair<AnimationClip, AnimationClip>>();
                    ov.GetOverrides(pairs);
                    var map = new Dictionary<AnimationClip, AnimationClip>
                    {
                        { styleClips[0].idle, sc.idle }, { styleClips[0].shamble, sc.shamble }, { styleClips[0].chase, sc.chase }, { styleClips[0].sprint, sc.sprint },
                    };
                    for (int k = 0; k < pairs.Count; k++)
                        if (map.TryGetValue(pairs[k].Key, out var to)) pairs[k] = new KeyValuePair<AnimationClip, AnimationClip>(pairs[k].Key, to);
                    ov.ApplyOverrides(pairs);
                    AssetDatabase.CreateAsset(ov, path);
                    rc = ov;
                }
                var st = new ZombieAnimSet.Style
                {
                    name = sc.name,
                    controller = rc,
                    shambleSpeed = Mathf.Max(0.2f, Flat(sc.shamble)),
                    chaseSpeed = Mathf.Max(0.8f, Flat(sc.chase)),
                    sprintSpeed = Mathf.Max(1.5f, Flat(sc.sprint)),
                    crawlSpeed = crawlSpeed,
                    idleClip = sc.idle.name, shambleClip = sc.shamble.name, chaseClip = sc.chase.name, sprintClip = sc.sprint.name,
                };
                // Keep the line in order even if a "chase" was recorded slower than its walk.
                st.chaseSpeed = Mathf.Max(st.chaseSpeed, st.shambleSpeed + 0.3f);
                st.sprintSpeed = Mathf.Max(st.sprintSpeed, st.chaseSpeed + 0.5f);
                styles.Add(st);
                report.AppendLine($"  {st.name}: shamble {st.shambleSpeed:F2} ({st.shambleClip}), chase {st.chaseSpeed:F2} ({st.chaseClip}), sprint {st.sprintSpeed:F2} ({st.sprintClip}), idle {st.idleClip}");
            }
            report.AppendLine($"  crawl {crawlSpeed:F2} ({(crawl != null ? crawl.name : "none")})\n");
            // Raw recorded speeds of every looping movement clip, before any of the floors above, to choose from.
            report.AppendLine("Every looping walk/chase/shamble/crawl clip, raw recorded speed (m/s) and length:");
            foreach (var kv in mocap.OrderBy(k => k.Key))
            {
                string n = kv.Key;
                if (!(n.Contains("Walk") || n.Contains("Chase") || n.Contains("Shamble") || n.Contains("Crawl") || n.Contains("Reach"))) continue;
                var c = SurvivorSetup.LoadClip(kv.Value);
                if (c != null) report.AppendLine($"  {n,-40} {Flat(c),5:F2}  ({c.length:F2} s{(c.isLooping ? ", loops" : "")})");
            }
            report.AppendLine();

            set.styles = styles.ToArray();
            set.actionLengths = new float[Enum.GetValues(typeof(ZombieAction)).Cast<int>().Max() + 1];
            report.AppendLine("Actions:");
            foreach (var p in picks.Values.OrderBy(p => (int)p.action))
            {
                set.actionLengths[(int)p.action] = p.clip.length;
                report.AppendLine($"  {p.action,-15} {p.clip.length,5:F2} s  {p.note,-20} {p.path}{(p.mirror ? " (mirrored)" : "")}");
            }
            set.climbLength = climb != null ? climb.length : 1.5f;

            // A knockdown plays the stagger, then the landing, and stays down until GetUp.
            foreach (var (fall, land) in new[] { (ZombieAction.KnockDownFront, landBack), (ZombieAction.KnockDownBack, landFace) })
                if (land != null && picks.TryGetValue(fall, out var f)) set.actionLengths[(int)fall] = f.clip.length + land.length;
            EditorUtility.SetDirty(set);
            AssetDatabase.SaveAssets();
            string reportPath = Path.Combine(ProjectSetup.ScreenshotFolder, ZombieSetup.ShotDir, "body_clips.txt");
            File.WriteAllText(reportPath, report.ToString());
            Debug.Log($"[ZombieBody] {styles.Count} styles, {picks.Count} actions. Report: {Path.GetFullPath(reportPath)}\n{report}");

            // 5. Pose strips
            CaptureStrips(set, picks, styleClips);
        }

        static ZombieRoster.Variant PoseModel()
        {
            var roster = ZombieRoster.Load();
            return roster == null ? null : roster.variants.FirstOrDefault(v => v.weight > 0f && !v.boss && v.prefab != null)
                                           ?? roster.variants.FirstOrDefault(v => v.prefab != null);
        }

        /// <summary>
        /// Pose at normalised time t: hips height above the lower foot (~0.9 m standing, near 0 lying) and which way
        /// the chest faces (+1 straight up = on its back, -1 straight down = on its face).
        /// </summary>
        static (float hips, float facing) DownPose(AnimationClip clip, ZombieRoster.Variant variant, float t)
        {
            if (clip == null || variant == null) return (1f, 0f);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(variant.prefab);
            AnimationMode.StartAnimationMode();
            try
            {
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                var anim = go.GetComponentInChildren<Animator>();
                if (anim == null || !anim.isHuman) return (1f, 0f);
                Transform B(HumanBodyBones b) => anim.GetBoneTransform(b);
                var hips = B(HumanBodyBones.Hips); var head = B(HumanBodyBones.Head);
                var lf = B(HumanBodyBones.LeftFoot); var rf = B(HumanBodyBones.RightFoot);
                var la = B(HumanBodyBones.LeftUpperArm); var ra = B(HumanBodyBones.RightUpperArm);
                if (hips == null || head == null || lf == null || rf == null || la == null || ra == null) return (1f, 0f);
                AnimationMode.BeginSampling();
                AnimationMode.SampleAnimationClip(anim.gameObject, clip, Mathf.Clamp01(t) * clip.length);
                AnimationMode.EndSampling();
                float h = hips.position.y - Mathf.Min(lf.position.y, rf.position.y);
                // Standing facing +Z: right arm at +X, spine up +Y, so right-minus-left x up = forward.
                var front = Vector3.Cross(ra.position - la.position, head.position - hips.position).normalized;
                return (h, front.y);
            }
            finally
            {
                AnimationMode.StopAnimationMode();
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        /// <summary>Every FBX under Root_Motion by clip name (file name without extension).</summary>
        static Dictionary<string, string> MocapClips()
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { MocapRootMotion }))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (!p.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)) continue;
                d[Path.GetFileNameWithoutExtension(p)] = p;
            }
            // Make sure every one has our Humanoid import settings (the package may have come in before our importer).
            int fixedCount = 0;
            foreach (var p in d.Values)
            {
                var mi = AssetImporter.GetAtPath(p) as ModelImporter;
                if (mi != null && mi.animationType != ModelImporterAnimationType.Human)
                {
                    AssetDatabase.ImportAsset(p, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                    fixedCount++;
                }
            }
            if (fixedCount > 0) Debug.Log($"[ZombieBody] Re-imported {fixedCount} MoCap clips as Humanoid");
            return d;
        }

        /// <summary>The get-up clip that pairs with a fall (Death_Hit_X_1_Start -> Death_Hit_X_1_End).</summary>
        static AnimationClip EndOf(AnimationClip start, Dictionary<string, string> mocap)
        {
            if (start == null) return null;
            string name = Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(start));
            return name.EndsWith("_Start") && mocap.TryGetValue(name.Substring(0, name.Length - 6) + "_End", out var p) ? SurvivorSetup.LoadClip(p) : null;
        }

        /// <summary>Where the clip's root ends up relative to where it started (x right, z forward).</summary>
        static Vector3 Travel(AnimationClip c) => c.averageSpeed * c.length;
        static float Flat(AnimationClip c) => new Vector2(c.averageSpeed.x, c.averageSpeed.z).magnitude;

        /// <summary>Mixamo one-shots, copied out of the zips by a short key.</summary>
        static Dictionary<string, string> CopyMixamo(ZombieSetup.Options o)
        {
            var wanted = new (string key, string zip, string file)[]
            {
                ("attack", "Scary Zombie Pack.zip", "zombie attack.fbx"),
                ("bite", "Scary Zombie Pack.zip", "zombie neck bite.fbx"),
                ("scream", "Scary Zombie Pack.zip", "zombie scream.fbx"),
                ("hit", "Not So Scary Zombie Pack.zip", "zombie reaction hit.fbx"),
                ("hit2", "Not So Scary Zombie Pack.zip", "zombie reaction hit (2).fbx"),
                ("standup", "Not So Scary Zombie Pack.zip", "zombie stand up.fbx"),
                ("standup2", "Not So Scary Zombie Pack.zip", "zombie stand up (2).fbx"),
                ("standup3", "Not So Scary Zombie Pack.zip", "zombie stand up (3).fbx"),
            };
            var result = new Dictionary<string, string>();
            foreach (var w in wanted)
            {
                string dst = $"{MixamoFolder}/{w.key}_{w.file}";
                if (!File.Exists(dst))
                {
                    string zipPath = Path.Combine(o.syntyGame, w.zip);
                    if (!File.Exists(zipPath)) { Debug.LogWarning($"[ZombieBody] {w.zip} not found"); continue; }
                    using (var zip = ZipFile.OpenRead(zipPath))
                    {
                        var e = zip.Entries.FirstOrDefault(x => x.Name.Equals(w.file, StringComparison.OrdinalIgnoreCase));
                        if (e == null) { Debug.LogWarning($"[ZombieBody] {w.file} not in {w.zip}"); continue; }
                        e.ExtractToFile(dst);
                    }
                }
                AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                result[w.key] = dst;
            }
            return result;
        }

        // ------------------------------------------------------------------ controller

        static AnimatorController BuildController((string name, AnimationClip idle, AnimationClip shamble, AnimationClip chase, AnimationClip sprint) style,
                                                  AnimationClip crawl, Dictionary<ZombieAction, Pick> picks, AnimationClip climb,
                                                  Dictionary<ZombieAction, AnimationClip> landings)
        {
            AssetDatabase.DeleteAsset(ControllerPath);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            foreach (var (n, t) in new[]
            {
                ("Speed", AnimatorControllerParameterType.Float), ("Crawl", AnimatorControllerParameterType.Bool),
                ("CrawlRate", AnimatorControllerParameterType.Float), ("Action", AnimatorControllerParameterType.Trigger),
                ("ActionId", AnimatorControllerParameterType.Int), ("Down", AnimatorControllerParameterType.Bool),
                ("Dead", AnimatorControllerParameterType.Bool), ("Climb", AnimatorControllerParameterType.Trigger),
                ("Climbing", AnimatorControllerParameterType.Bool), ("ClimbSpeed", AnimatorControllerParameterType.Float),
                ("HoldTime", AnimatorControllerParameterType.Float),
            }) ctrl.AddParameter(n, t);
            var ps = ctrl.parameters;
            foreach (var p in ps)
            {
                if (p.name == "ClimbSpeed" || p.name == "CrawlRate") p.defaultFloat = 1f;
                if (p.name == "HoldTime") p.defaultFloat = 0.99f; // never set: holds a clip on its last pose
            }
            ctrl.parameters = ps;
            var sm = ctrl.layers[0].stateMachine;

            var loco = ctrl.CreateBlendTreeInController("Loco", out var tree, 0);
            tree.blendType = BlendTreeType.Simple1D;
            tree.blendParameter = "Speed";
            tree.useAutomaticThresholds = false;
            tree.AddChild(style.idle, 0f);
            tree.AddChild(style.shamble, 1f);
            tree.AddChild(style.chase, 2f);
            tree.AddChild(style.sprint, 3f);
            sm.defaultState = loco;

            var crawlState = sm.AddState("Crawl");
            crawlState.motion = crawl != null ? crawl : style.idle;
            crawlState.speedParameterActive = true;
            crawlState.speedParameter = "CrawlRate";

            AnimatorStateTransition Exit(AnimatorState from, AnimatorState to, float exitTime, float duration)
            {
                var t = from.AddTransition(to);
                t.hasExitTime = true;
                t.exitTime = exitTime;
                t.duration = duration;
                return t;
            }
            AnimatorState Hold(string name, AnimationClip clip)
            {
                var h = sm.AddState(name);
                h.motion = clip;
                h.timeParameterActive = true;
                h.timeParameter = "HoldTime";
                return h;
            }

            bool IsDeath(ZombieAction a) => a >= ZombieAction.DieFront && a <= ZombieAction.DieRight;
            bool IsFall(ZombieAction a) => a == ZombieAction.KnockDownFront || a == ZombieAction.KnockDownBack;
            foreach (var p in picks.Values)
            {
                var st = sm.AddState(p.action.ToString());
                st.motion = p.clip;
                st.mirror = p.mirror;
                var into = sm.AddAnyStateTransition(st);
                into.duration = IsDeath(p.action) || IsFall(p.action) ? 0.08f : 0.12f;
                into.canTransitionToSelf = true; // a second flinch restarts the first
                into.AddCondition(AnimatorConditionMode.If, 0, "Action");
                into.AddCondition(AnimatorConditionMode.Equals, (int)p.action, "ActionId");
                if (!IsDeath(p.action)) into.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");

                if (IsDeath(p.action))
                {
                    var hold = Hold($"{p.action}_Dead", p.clip);
                    hold.mirror = p.mirror;
                    Exit(st, hold, 0.97f, 0.05f);
                    var revive = hold.AddTransition(loco);
                    revive.hasExitTime = false;
                    revive.duration = 0.3f;
                    revive.AddCondition(AnimatorConditionMode.IfNot, 0, "Dead");
                }
                else if (IsFall(p.action))
                {
                    // Stagger, then the landing, which stays on its last frame (lying still) until GetUp.
                    var down = sm.AddState($"{p.action}_Down");
                    if (landings.TryGetValue(p.action, out var land) && land != null) down.motion = land;
                    else { down.motion = p.clip; down.timeParameterActive = true; down.timeParameter = "HoldTime"; }
                    Exit(st, down, 0.95f, 0.08f);
                }
                else if (p.action == ZombieAction.StandToCrawl) Exit(st, crawlState, 0.92f, 0.15f);
                else Exit(st, loco, 0.88f, 0.18f);
            }

            var climbState = sm.AddState("Climb");
            climbState.motion = climb;
            climbState.speedParameterActive = true;
            climbState.speedParameter = "ClimbSpeed";
            var toClimb = sm.AddAnyStateTransition(climbState);
            toClimb.duration = 0.12f;
            toClimb.canTransitionToSelf = false;
            toClimb.AddCondition(AnimatorConditionMode.If, 0, "Climb");
            var outClimb = climbState.AddTransition(loco);
            outClimb.hasExitTime = false;
            outClimb.duration = 0.15f;
            outClimb.AddCondition(AnimatorConditionMode.IfNot, 0, "Climbing");

            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            return ctrl;
        }

        // ------------------------------------------------------------------ pose strips

        static void CaptureStrips(ZombieAnimSet set, Dictionary<ZombieAction, Pick> picks,
                                  List<(string name, AnimationClip idle, AnimationClip shamble, AnimationClip chase, AnimationClip sprint)> styles)
        {
            var variant = PoseModel();
            if (variant == null) { Debug.LogWarning("[ZombieBody] No roster model for the pose strips"); return; }
            EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.transform.localScale = new Vector3(6f, 1f, 3f);
            ground.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.4f, 0.42f, 0.4f) };
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var made = new List<GameObject>();

            void Strip(string file, List<(string label, AnimationClip clip, float t)> poses, float yaw)
            {
                foreach (var g in made) UnityEngine.Object.DestroyImmediate(g);
                made.Clear();
                float gap = yaw == 150f ? 2.4f : 1.6f; // falls and deaths lie ~2 m long
                int n = poses.Count;
                AnimationMode.StartAnimationMode();
                try
                {
                    AnimationMode.BeginSampling();
                    for (int i = 0; i < n; i++)
                    {
                        var go = (GameObject)PrefabUtility.InstantiatePrefab(variant.prefab);
                        go.transform.SetPositionAndRotation(new Vector3((i - (n - 1) * 0.5f) * gap, 0f, 0f), Quaternion.Euler(0f, yaw, 0f));
                        made.Add(go);
                        var anim = go.GetComponentInChildren<Animator>();
                        if (poses[i].clip != null && anim != null) AnimationMode.SampleAnimationClip(anim.gameObject, poses[i].clip, poses[i].clip.length * poses[i].t);
                        // Clips with travel drift away from their slot: put the hips back over it.
                        var hips = anim != null ? anim.GetBoneTransform(HumanBodyBones.Hips) : null;
                        if (hips != null) { var off = hips.position - go.transform.position; off.y = 0f; go.transform.position -= off; }
                        var label = new GameObject("Label");
                        label.transform.position = new Vector3((i - (n - 1) * 0.5f) * gap, 0.03f, -0.9f);
                        label.transform.rotation = Quaternion.Euler(70f, 0f, 0f);
                        var tm = label.AddComponent<TextMesh>();
                        tm.text = poses[i].label;
                        tm.font = font;
                        tm.fontSize = 48;
                        tm.characterSize = 0.02f;
                        tm.anchor = TextAnchor.MiddleCenter;
                        label.GetComponent<MeshRenderer>().sharedMaterial = font.material;
                        made.Add(label);
                    }
                    AnimationMode.EndSampling();
                    float width = n * gap;
                    float dist = width * 0.5f / Mathf.Tan(Mathf.Deg2Rad * 34f) + 0.5f;
                    var cam = new Vector3(0f, 1.5f, -dist);
                    ProjectSetup.Shot($"{ZombieSetup.ShotDir}/_warmup.png", cam, Quaternion.identity, false, 0f);
                    File.Delete(Path.Combine(ProjectSetup.ScreenshotFolder, ZombieSetup.ShotDir, "_warmup.png"));
                    ProjectSetup.Shot($"{ZombieSetup.ShotDir}/{file}", cam, Quaternion.LookRotation(new Vector3(0f, 0.7f, 0f) - cam), false, 0f);
                }
                finally { AnimationMode.StopAnimationMode(); }
            }

            // Actions, mid-clip (falls and deaths near the end so you see where they land)
            var acts = picks.Values.OrderBy(p => (int)p.action).ToList();
            float T(ZombieAction a) => a >= ZombieAction.KnockDownFront && a <= ZombieAction.DieRight && a != ZombieAction.GetUp ? 0.9f : 0.45f;
            for (int page = 0; page * 9 < acts.Count; page++)
                Strip($"body_actions{page + 1}.png", acts.Skip(page * 9).Take(9).Select(p => (p.action.ToString(), p.clip, T(p.action))).ToList(), 150f);
            // Movement styles: shamble, chase and sprint of each (side-on)
            var loco = new List<(string, AnimationClip, float)>();
            foreach (var s in styles) { loco.Add(($"{s.name} shamble", s.shamble, 0.3f)); loco.Add(($"{s.name} chase", s.chase, 0.3f)); loco.Add(($"{s.name} sprint", s.sprint, 0.3f)); }
            for (int page = 0; page * 9 < loco.Count; page++)
                Strip($"body_styles{page + 1}.png", loco.Skip(page * 9).Take(9).ToList(), 90f);
            foreach (var g in made) UnityEngine.Object.DestroyImmediate(g);
        }
    }

    /// <summary>
    /// MoCap Online Zombie Pro clips: Humanoid from their own MotusMan skeleton, no materials. Loops loop with their
    /// height from the feet; one-shots keep their recorded height (a fall really goes down) and their root motion
    /// separate, for the zombie body to play out during the action.
    /// </summary>
    public class ZombieMocapImporter : AssetPostprocessor
    {
        bool Ours => assetPath.StartsWith(ZombieBodySetup.MocapRoot + "/") && assetPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);

        void OnPreprocessModel()
        {
            if (!Ours) return;
            var mi = (ModelImporter)assetImporter;
            mi.animationType = ModelImporterAnimationType.Human;
            mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            mi.importAnimation = true;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importCameras = false;
            mi.importLights = false;
        }

        void OnPreprocessAnimation()
        {
            if (!Ours) return;
            var mi = (ModelImporter)assetImporter;
            string file = Path.GetFileNameWithoutExtension(assetPath);
            bool loop = file.Contains("_Loop") || file.StartsWith("Zombie_Idle_") && !file.Contains("_to_");
            var clips = mi.defaultClipAnimations;
            foreach (var c in clips)
            {
                c.loopTime = loop;
                c.lockRootRotation = true;
                c.keepOriginalOrientation = true;
                c.lockRootHeightY = true;
                c.keepOriginalPositionY = !loop;
                c.heightFromFeet = loop;
                c.lockRootPositionXZ = false;
            }
            mi.clipAnimations = clips;
        }
    }
}
