using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using SyntyGame.Editor.Procgen;
using SyntyGame.World;
using SyntyGame.Zombies;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SyntyGame.Editor.Setup
{
    /// <summary>
    /// Finds every zombie model on this PC and lines them up. Everything it makes goes in the git-ignored
    /// Assets/_Local/Zombies (Synty files must never reach the repo):
    ///
    ///   1. Imports any "*Zombie*.unitypackage" in the SyntyGame folder that it hasn't imported before (POLYGON City
    ///      Zombies, Boss Zombies, ...). The MoCap Online pack is left for the zombie body step.
    ///   2. Writes Screenshots/zombies/inventory.txt: the zombie packages, the Mixamo zombie packs' clips, and the
    ///      clip list inside the MoCap Online Zombie Pro package (read straight out of the zip, nothing imported).
    ///   3. Picks an idle (Mixamo "Zombie Idle" if there is one) and makes a one-state pose controller.
    ///   4. Finds every rigged zombie model (prefabs first, then bare FBX models), makes each one Humanoid if it
    ///      isn't, swaps any shader URP can't draw for URP Lit, and saves a prefab variant per model.
    ///   5. Saves Resources/ZombieRoster.asset (what <see cref="ZombieCrowd"/> spawns from) and a gallery scene,
    ///      Assets/_Local/Zombies/ZombieGallery.unity, with every model labelled in rows.
    ///   6. Screenshots: gallery rows, and a seeded crowd in the neighbourhood (main street, side street, overview).
    ///
    /// Menu: SyntyGame/Zombies/Build Zombie Roster and Gallery. Command line:
    ///   Unity.exe -batchmode -projectPath C:\Dev\synty_game
    ///     -executeMethod SyntyGame.Editor.Setup.ZombieSetup.BatchBuild -logFile zombies.log
    ///     [-syntyGame "D:\Path\To\SyntyGame"] [-crowdSeed 12345] [-crowdCount 80] [-skipImport] [-skipMocapList]
    /// In batch mode, import the zombie packs first with -importPackage (one Unity run each) and pass -skipImport.
    /// </summary>
    public static class ZombieSetup
    {
        internal const string Root = SurvivorSetup.LocalRoot + "/Zombies";
        internal const string ClipFolder = Root + "/Clips";
        const string PrefabFolder = Root + "/Prefabs";
        const string MaterialFolder = Root + "/Materials";
        const string PoseControllerPath = Root + "/ZombiePose.controller";
        const string GalleryScenePath = Root + "/ZombieGallery.unity";
        const string RosterPath = SurvivorSetup.LocalRoot + "/Resources/" + ZombieRoster.ResourceName + ".asset";
        const string ImportedList = Root + "/imported_packages.txt";
        const string NeighborhoodScene = "Assets/_Project/Scenes/Neighborhood_M1.unity";
        internal const string ShotDir = "zombies";
        internal static readonly string[] MixamoZips = { "Scary Zombie Pack.zip", "Not So Scary Zombie Pack.zip" };
        const string MocapZip = "Unity_Zombie_27_Pro.zip";

        public class Options
        {
            public string syntyGame = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "SyntyGame");
            public int crowdSeed = 12345, crowdCount = 80;
            public bool skipImport, skipMocapList;

            public static Options FromCommandLine()
            {
                var o = new Options();
                var a = Environment.GetCommandLineArgs();
                for (int i = 0; i < a.Length; i++)
                {
                    string next = i + 1 < a.Length ? a[i + 1] : null;
                    if (a[i] == "-syntyGame" && next != null) o.syntyGame = next;
                    if (a[i] == "-crowdSeed" && int.TryParse(next, out int s)) o.crowdSeed = s;
                    if (a[i] == "-crowdCount" && int.TryParse(next, out int c)) o.crowdCount = c;
                    if (a[i] == "-skipImport") o.skipImport = true;
                    if (a[i] == "-skipMocapList") o.skipMocapList = true;
                }
                return o;
            }
        }

        // ------------------------------------------------------------------ entry points

        [MenuItem("SyntyGame/Zombies/Build Zombie Roster and Gallery")]
        public static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var o = Options.FromCommandLine();
            var pending = o.skipImport ? new Queue<string>() : PackagesToImport(o);
            if (pending.Count > 0) ImportChain(pending, () => Build(o), false);
            else Build(o);
        }

        [MenuItem("SyntyGame/Zombies/Capture Crowd Screenshots")]
        public static void CrowdShotsFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var o = Options.FromCommandLine();
            CaptureCrowd(o, ZombieRoster.Load() ?? throw new Exception("No zombie roster yet"));
        }

        /// <summary>Entry point for -executeMethod. Exits 0 on success, 1 on failure.</summary>
        public static void BatchBuild()
        {
            var o = Options.FromCommandLine();
            try
            {
                var pending = o.skipImport ? new Queue<string>() : PackagesToImport(o);
                if (pending.Count > 0)
                {
                    // AssetDatabase.ImportPackage hangs when started from -executeMethod in batch mode (seen
                    // 2026-12-10), so import with Unity's own -importPackage first, one run per package.
                    Debug.LogError("[Zombies] These zombie packages aren't imported yet. Import each one with\n" +
                        string.Join("\n", pending.Select(p => $"  Unity.exe -batchmode -projectPath <project> -importPackage \"{p}\" -quit")) +
                        "\nthen run this again with -skipImport.");
                    EditorApplication.Exit(1);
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

        static void BatchFinish(Options o)
        {
            try
            {
                AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
                Build(o);
                Debug.Log("[Zombies] Done.");
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        // ------------------------------------------------------------------ 1. Packages

        static Queue<string> PackagesToImport(Options o)
        {
            if (!Directory.Exists(o.syntyGame)) throw new DirectoryNotFoundException($"SyntyGame folder not found: {o.syntyGame} (pass -syntyGame <path>)");
            var done = File.Exists(ImportedList) ? new HashSet<string>(File.ReadAllLines(ImportedList)) : new HashSet<string>();
            var q = new Queue<string>();
            foreach (var p in ZombiePackages(o))
                if (!done.Contains(Path.GetFileName(p))) q.Enqueue(p);
            return q;
        }

        static IEnumerable<string> ZombiePackages(Options o) =>
            Directory.GetFiles(o.syntyGame, "*.unitypackage", SearchOption.TopDirectoryOnly)
                .Where(p => Path.GetFileName(p).IndexOf("zombie", StringComparison.OrdinalIgnoreCase) >= 0)
                .Where(p => Path.GetFileName(p).IndexOf("mocap", StringComparison.OrdinalIgnoreCase) < 0 && !Path.GetFileName(p).StartsWith("Unity_Zombie"))
                .OrderBy(p => p);

        static EditorApplication.CallbackFunction watchdog;
        static AssetDatabase.ImportPackageCallback onDone;
        static AssetDatabase.ImportPackageFailedCallback onFailed;
        static AssetDatabase.ImportPackageCallback onCancelled;

        static void ImportChain(Queue<string> queue, Action finished, bool batch)
        {
            string current = null;
            void Next()
            {
                current = queue.Dequeue();
                Debug.Log($"[Zombies] Importing {Path.GetFileName(current)} ({queue.Count} more after this)");
                AssetDatabase.ImportPackage(current, false);
            }
            void Fail(string why)
            {
                Unhook();
                Debug.LogError($"[Zombies] {why}");
                if (batch) EditorApplication.Exit(1);
            }
            onDone = _ =>
            {
                EnsureFolder(Root);
                File.AppendAllLines(ImportedList, new[] { Path.GetFileName(current) });
                if (queue.Count > 0) { EditorApplication.delayCall += Next; return; }
                Unhook();
                EditorApplication.delayCall += () => finished();
            };
            onFailed = (_, err) => Fail($"Import of {Path.GetFileName(current)} failed: {err}");
            onCancelled = _ => Fail($"Import of {Path.GetFileName(current)} was cancelled");
            AssetDatabase.importPackageCompleted += onDone;
            AssetDatabase.importPackageFailed += onFailed;
            AssetDatabase.importPackageCancelled += onCancelled;
            double deadline = EditorApplication.timeSinceStartup + 1800;
            watchdog = () => { if (EditorApplication.timeSinceStartup > deadline) Fail("Package imports didn't finish in 30 minutes"); };
            EditorApplication.update += watchdog;
            Next();
        }

        static void Unhook()
        {
            if (watchdog != null) EditorApplication.update -= watchdog;
            if (onDone != null) AssetDatabase.importPackageCompleted -= onDone;
            if (onFailed != null) AssetDatabase.importPackageFailed -= onFailed;
            if (onCancelled != null) AssetDatabase.importPackageCancelled -= onCancelled;
            watchdog = null; onDone = null; onFailed = null; onCancelled = null;
        }

        // ------------------------------------------------------------------ build

        public static void Build(Options o)
        {
            EnsureFolder(Root);
            EnsureFolder(ClipFolder);
            EnsureFolder(PrefabFolder);
            EnsureFolder(MaterialFolder);
            EnsureFolder(SurvivorSetup.LocalRoot + "/Resources");
            Directory.CreateDirectory(Path.Combine(ProjectSetup.ScreenshotFolder, ShotDir));

            // 2. Inventory
            WriteInventory(o);

            // 3. Pose
            var idle = PoseClip(o);
            var poseController = BuildPoseController(idle);

            // 4. Models
            var found = FindZombieModels();
            if (found.Count == 0) throw new Exception("No rigged zombie models found. Is a POLYGON zombie pack imported?");
            var roster = AssetDatabase.LoadAssetAtPath<ZombieRoster>(RosterPath);
            var oldWeights = roster != null ? roster.variants.Where(v => v.id != null && v.keepWeight).GroupBy(v => v.id).ToDictionary(g => g.Key, g => g.First().weight) : new Dictionary<string, float>();
            if (roster == null)
            {
                roster = ScriptableObject.CreateInstance<ZombieRoster>();
                AssetDatabase.CreateAsset(roster, RosterPath);
            }
            roster.variants.Clear();
            roster.poseController = poseController;
            roster.poseClipName = idle != null ? idle.name : null;
            foreach (var src in found)
            {
                var v = MakeVariant(src, poseController);
                if (v == null) continue;
                if (oldWeights.TryGetValue(v.id, out float w)) { v.weight = w; v.keepWeight = true; } // hand-tuned, ticked to keep
                roster.variants.Add(v);
            }
            EditorUtility.SetDirty(roster);
            AssetDatabase.SaveAssets();
            WriteRosterReport(roster);

            // 5 & 6. Gallery and crowd
            BuildGallery(roster, idle);
            CaptureCrowd(o, roster);
            Debug.Log($"[Zombies] Roster: {roster.variants.Count} models ({roster.variants.Count(v => v.boss)} bosses, {roster.variants.Count(v => !v.humanoid)} not Humanoid). " +
                      $"Screenshots in {Path.GetFullPath(Path.Combine(ProjectSetup.ScreenshotFolder, ShotDir))}");
        }

        // ------------------------------------------------------------------ 2. Inventory

        static void WriteInventory(Options o)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"Zombie inventory, {DateTime.Now:yyyy-MM-dd HH:mm}");
            sb.AppendLine();
            sb.AppendLine("== Unity packages in SyntyGame (all) ==");
            foreach (var p in Directory.GetFiles(o.syntyGame, "*.unitypackage").OrderBy(p => p))
                sb.AppendLine($"  {Path.GetFileName(p)}  ({new FileInfo(p).Length / 1048576} MB){(ZombiePackages(o).Contains(p) ? "   <- zombie pack" : "")}");
            sb.AppendLine();

            foreach (var zipName in MixamoZips)
            {
                string zipPath = Path.Combine(o.syntyGame, zipName);
                sb.AppendLine($"== {zipName} ==");
                if (!File.Exists(zipPath)) { sb.AppendLine("  (not found)"); continue; }
                using (var zip = ZipFile.OpenRead(zipPath))
                    foreach (var e in zip.Entries.Where(e => e.Length > 0).OrderBy(e => e.FullName))
                        sb.AppendLine($"  {e.FullName}  ({e.Length / 1024} KB)");
                sb.AppendLine();
            }

            string mocap = Path.Combine(o.syntyGame, MocapZip);
            sb.AppendLine($"== {MocapZip} ==");
            if (!File.Exists(mocap)) sb.AppendLine("  (not found)");
            else
            {
                try
                {
                    using (var zip = ZipFile.OpenRead(mocap))
                    {
                        foreach (var e in zip.Entries.Where(e => e.Length > 0))
                            sb.AppendLine($"  {e.FullName}  ({e.Length / 1048576} MB)");
                        if (!o.skipMocapList)
                            foreach (var e in zip.Entries.Where(e => e.FullName.EndsWith(".unitypackage", StringComparison.OrdinalIgnoreCase)))
                            {
                                var paths = UnityPackagePaths(e).Where(p => !p.EndsWith(".meta")).OrderBy(p => p).ToList();
                                sb.AppendLine($"  -- inside {e.Name}: {paths.Count} assets, {paths.Count(p => p.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))} FBX --");
                                foreach (var p in paths) sb.AppendLine("    " + p);
                            }
                    }
                }
                catch (Exception ex) { sb.AppendLine($"  (couldn't read: {ex.Message})"); }
            }
            string file = Path.Combine(ProjectSetup.ScreenshotFolder, ShotDir, "inventory.txt");
            File.WriteAllText(file, sb.ToString());
            Debug.Log($"[Zombies] Inventory: {Path.GetFullPath(file)}");
        }

        /// <summary>
        /// The asset paths inside a .unitypackage (a gzipped tar of guid/pathname + guid/asset), read as a stream
        /// so a 500 MB package never touches the disk.
        /// </summary>
        static IEnumerable<string> UnityPackagePaths(ZipArchiveEntry entry)
        {
            var result = new List<string>();
            using (var raw = entry.Open())
            using (var gz = new GZipStream(raw, CompressionMode.Decompress))
            {
                var header = new byte[512];
                var skip = new byte[81920];
                while (ReadFully(gz, header, 512))
                {
                    if (header.All(b => b == 0)) break;
                    string name = Encoding.ASCII.GetString(header, 0, 100).TrimEnd('\0', ' ');
                    string sizeOctal = Encoding.ASCII.GetString(header, 124, 12).Trim('\0', ' ');
                    long size = string.IsNullOrEmpty(sizeOctal) ? 0 : Convert.ToInt64(sizeOctal, 8);
                    long padded = (size + 511) / 512 * 512;
                    if (name.EndsWith("/pathname") && size < 4096)
                    {
                        var buf = new byte[padded];
                        if (!ReadFully(gz, buf, (int)padded)) break;
                        result.Add(Encoding.UTF8.GetString(buf, 0, (int)size).Split('\n')[0].Trim());
                        continue;
                    }
                    while (padded > 0)
                    {
                        int n = gz.Read(skip, 0, (int)Math.Min(skip.Length, padded));
                        if (n <= 0) return result;
                        padded -= n;
                    }
                }
            }
            return result;
        }

        static bool ReadFully(Stream s, byte[] buf, int count)
        {
            int off = 0;
            while (off < count)
            {
                int n = s.Read(buf, off, count - off);
                if (n <= 0) return false;
                off += n;
            }
            return true;
        }

        // ------------------------------------------------------------------ 3. Pose

        /// <summary>A zombie idle from the Mixamo packs, copied into Assets/_Local; else the Synty standing idle.</summary>
        static AnimationClip PoseClip(Options o)
        {
            foreach (var zipName in MixamoZips)
            {
                string zipPath = Path.Combine(o.syntyGame, zipName);
                if (!File.Exists(zipPath)) continue;
                using (var zip = ZipFile.OpenRead(zipPath))
                {
                    var fbx = zip.Entries.Where(e => e.Name.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)).ToList();
                    var pick = fbx.FirstOrDefault(e => e.Name.IndexOf("zombie idle", StringComparison.OrdinalIgnoreCase) >= 0)
                               ?? fbx.FirstOrDefault(e => e.Name.IndexOf("idle", StringComparison.OrdinalIgnoreCase) >= 0);
                    if (pick == null) continue;
                    string dst = $"{ClipFolder}/{pick.Name}";
                    if (!File.Exists(dst)) pick.ExtractToFile(dst);
                    AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                    var clip = SurvivorSetup.LoadClip(dst);
                    if (clip != null) { Debug.Log($"[Zombies] Pose clip: {zipName}/{pick.FullName}"); return clip; }
                }
            }
            var synty = SurvivorSetup.LoadClip($"{SurvivorSetup.ClipFolder}/BaseLocomotion/Masc/A_MOD_BL_Idle_Standing_Masc.fbx");
            if (synty != null) Debug.Log("[Zombies] No Mixamo zombie idle found; using the Synty standing idle");
            else Debug.LogWarning("[Zombies] No idle clip found: zombies will stand in their bind pose");
            return synty;
        }

        static AnimatorController BuildPoseController(AnimationClip idle)
        {
            AssetDatabase.DeleteAsset(PoseControllerPath);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(PoseControllerPath);
            var st = ctrl.layers[0].stateMachine.AddState("Idle");
            st.motion = idle;
            st.iKOnFeet = true;
            ctrl.layers[0].stateMachine.defaultState = st;
            AssetDatabase.SaveAssets();
            return ctrl;
        }

        // ------------------------------------------------------------------ 4. Models

        static readonly string[] SkipWords = { "attach", "weapon", "prop", "hair", "fx_", "_fx", "ragdoll", "animation", "mocap", "mixamo", "@" };

        /// <summary>Rigged zombie models outside our own folders: prefabs first, then FBX models no prefab already uses.</summary>
        static List<GameObject> FindZombieModels()
        {
            bool Candidate(string path)
            {
                if (!path.StartsWith("Assets/") || path.StartsWith("Assets/_Project/") || path.StartsWith(SurvivorSetup.LocalRoot + "/")) return false;
                string lower = path.ToLowerInvariant();
                if (!lower.Contains("zombie")) return false;
                string file = Path.GetFileNameWithoutExtension(lower);
                return !SkipWords.Any(w => file.Contains(w));
            }

            var result = new List<GameObject>();
            var usedMeshes = new HashSet<Mesh>();
            var skipped = new List<string>();
            int unrigged = 0;
            void Consider(string path, bool model)
            {
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go == null) return;
                var skins = go.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(s => s.sharedMesh != null && s.bones != null && s.bones.Length >= 15).ToList();
                if (skins.Count == 0) { unrigged++; return; }
                // Prefabs may share a mesh (colour variants); a bare FBX only counts if no prefab wraps it already.
                if (model && skins.All(s => usedMeshes.Contains(s.sharedMesh))) return;
                // A bare FBX only counts if it's already a Humanoid character: Sidekick ships loose body parts
                // (torsos, back pieces) as rigged FBX, and their import settings are left alone.
                if (model)
                {
                    var a = go.GetComponentInChildren<Animator>();
                    if (a == null || a.avatar == null || !a.avatar.isHuman) { skipped.Add($"{path} (bare model without a Humanoid avatar: a part?)"); return; }
                }
                var size = MeasureBounds(go).size;
                // T-posed bosses can be 3 m across; a line-up of several characters is wider than that.
                if (size.x > 4.5f || size.z > 4.5f) { skipped.Add($"{path} (too wide, {size.x:F1} x {size.z:F1} m: a line-up?)"); return; }
                if (size.y < 0.8f) { skipped.Add($"{path} (too short, {size.y:F2} m)"); return; }
                foreach (var s in skins) usedMeshes.Add(s.sharedMesh);
                result.Add(go);
            }
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab"))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (Candidate(p)) Consider(p, false);
            }
            foreach (var guid in AssetDatabase.FindAssets("t:Model"))
            {
                string p = AssetDatabase.GUIDToAssetPath(guid);
                if (Candidate(p)) Consider(p, true);
            }
            foreach (var s in skipped) Debug.Log($"[Zombies] Skipped {s}");
            Debug.Log($"[Zombies] Found {result.Count} zombie models ({unrigged} unrigged prefabs/models in zombie folders ignored)");
            return result.OrderBy(g => PackOf(AssetDatabase.GetAssetPath(g))).ThenBy(g => g.name).ToList();
        }

        static string PackOf(string path)
        {
            var parts = path.Split('/');
            // Assets/Synty/<Pack>/... or Assets/<Pack>/...
            if (parts.Length > 2 && parts[1] == "Synty" && parts.Length > 3) return parts[2];
            return parts.Length > 1 ? parts[1] : path;
        }

        static string ShortName(string n)
        {
            foreach (var pre in new[] { "SM_Chr_", "SK_Chr_", "Chr_", "Character_" })
                if (n.StartsWith(pre)) return n.Substring(pre.Length);
            return n;
        }

        static ZombieRoster.Variant MakeVariant(GameObject src, RuntimeAnimatorController pose)
        {
            string srcPath = AssetDatabase.GetAssetPath(src);
            var avatar = EnsureHumanoid(src);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(src);
            try
            {
                var anim = inst.GetComponentInChildren<Animator>();
                if (anim == null)
                {
                    anim = inst.AddComponent<Animator>();
                    Debug.Log($"[Zombies] {src.name}: no Animator, added one");
                }
                if (avatar != null) anim.avatar = avatar;
                anim.runtimeAnimatorController = pose;
                anim.applyRootMotion = false;
                int fixedMats = FixMaterials(inst);
                string id = ShortName(src.name);
                string path = $"{PrefabFolder}/{PackOf(srcPath)}_{src.name}.prefab";
                var saved = PrefabUtility.SaveAsPrefabAsset(inst, path);
                bool boss = srcPath.IndexOf("boss", StringComparison.OrdinalIgnoreCase) >= 0;
                bool humanoid = anim.avatar != null && anim.avatar.isHuman;
                // Characters in a zombie pack whose own name doesn't say zombie (survivors, police...) and anything
                // that can't take Humanoid clips stay in the gallery but out of crowds until someone says otherwise.
                bool zombieByName = src.name.IndexOf("zombie", StringComparison.OrdinalIgnoreCase) >= 0;
                // SIMPLE packs are a blocky style about 1.5x POLYGON size: gallery only unless someone opts in.
                bool otherStyle = srcPath.IndexOf("/Simple", StringComparison.OrdinalIgnoreCase) >= 0;
                var v = new ZombieRoster.Variant
                {
                    id = id,
                    pack = PackOf(srcPath),
                    prefab = saved,
                    humanoid = humanoid,
                    boss = boss,
                    weight = !humanoid || !zombieByName || otherStyle ? 0f : boss ? 0.15f : 1f,
                    height = MeasureBounds(inst).size.y,
                };
                Debug.Log($"[Zombies] {v.pack,-24} {id,-36} {v.height:F2} m{(v.humanoid ? "" : "  NOT HUMANOID")}{(boss ? "  boss" : "")}{(v.weight <= 0 ? "  (not in crowds)" : "")}{(fixedMats > 0 ? $"  ({fixedMats} materials -> URP Lit)" : "")}  <- {srcPath}");
                return v;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"[Zombies] {srcPath}: {e.Message}");
                return null;
            }
            finally { UnityEngine.Object.DestroyImmediate(inst); }
        }

        /// <summary>
        /// The Humanoid avatar for a model, switching its source FBX to Humanoid if it was Generic (a local import
        /// setting on this PC; nothing in the pack itself changes).
        /// </summary>
        static Avatar EnsureHumanoid(GameObject src)
        {
            var anim = src.GetComponentInChildren<Animator>();
            if (anim != null && anim.avatar != null && anim.avatar.isHuman) return anim.avatar;
            var skin = src.GetComponentsInChildren<SkinnedMeshRenderer>(true).FirstOrDefault(s => s.sharedMesh != null);
            if (skin == null) return null;
            string fbx = AssetDatabase.GetAssetPath(skin.sharedMesh);
            var mi = AssetImporter.GetAtPath(fbx) as ModelImporter;
            if (mi == null) return null;
            Avatar Loaded() => AssetDatabase.LoadAllAssetsAtPath(fbx).OfType<Avatar>().FirstOrDefault();
            if (mi.animationType != ModelImporterAnimationType.Human)
            {
                Debug.Log($"[Zombies] {fbx}: rig was {mi.animationType}, switching to Humanoid");
                mi.animationType = ModelImporterAnimationType.Human;
                mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
                mi.SaveAndReimport();
            }
            var av = Loaded();
            if (av == null || !av.isHuman) Debug.LogWarning($"[Zombies] {fbx}: no valid Humanoid avatar (bone mapping failed?)");
            return av != null && av.isHuman ? av : null;
        }

        /// <summary>Any material whose shader URP can't draw gets a URP Lit copy keeping its texture and colour.</summary>
        static int FixMaterials(GameObject model)
        {
            int n = 0;
            foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (m == null) continue;
                    bool bad = m.shader == null || !m.shader.isSupported || m.shader.name == "Hidden/InternalErrorShader" || m.shader.name == "Standard";
                    if (!bad) continue;
                    string path = $"{MaterialFolder}/{m.name}_URP.mat";
                    var lit = AssetDatabase.LoadAssetAtPath<Material>(path);
                    if (lit == null)
                    {
                        lit = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                        var tex = Saved(m, "_MainTex") ?? Saved(m, "_BaseMap") ?? Saved(m, "_Albedo") ?? Saved(m, "_ColorMap");
                        lit.SetTexture("_BaseMap", tex);
                        lit.SetTexture("_MainTex", tex);
                        if (m.HasProperty("_Color")) lit.SetColor("_BaseColor", m.GetColor("_Color"));
                        lit.SetFloat("_Smoothness", 0.1f);
                        AssetDatabase.CreateAsset(lit, path);
                    }
                    mats[i] = lit;
                    changed = true;
                    n++;
                }
                if (changed) r.sharedMaterials = mats;
            }
            return n;
        }

        static Texture Saved(Material m, string property)
        {
            var envs = new SerializedObject(m).FindProperty("m_SavedProperties.m_TexEnvs");
            if (envs == null) return null;
            for (int i = 0; i < envs.arraySize; i++)
            {
                var e = envs.GetArrayElementAtIndex(i);
                if (e.FindPropertyRelative("first")?.stringValue == property)
                    return e.FindPropertyRelative("second.m_Texture")?.objectReferenceValue as Texture;
            }
            return null;
        }

        /// <summary>
        /// The real extent of what's visible, from the skinned meshes baked in their current pose (a skinned
        /// renderer's own bounds are a loose box that said every City zombie was 2.21 m tall). Pass a prefab asset
        /// and it measures a temporary instance.
        /// </summary>
        static Bounds MeasureBounds(GameObject go)
        {
            bool temp = PrefabUtility.IsPartOfPrefabAsset(go) || !go.scene.IsValid();
            var inst = temp ? (GameObject)PrefabUtility.InstantiatePrefab(go) : go;
            var baked = new Mesh();
            try
            {
                bool any = false;
                var b = new Bounds(inst.transform.position, Vector3.zero);
                void Add(Vector3 p) { if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p); }
                foreach (var r in inst.GetComponentsInChildren<Renderer>(false))
                {
                    if (!r.enabled) continue;
                    if (r is SkinnedMeshRenderer sk && sk.sharedMesh != null)
                    {
                        sk.BakeMesh(baked, true);
                        var m = Matrix4x4.TRS(sk.transform.position, sk.transform.rotation, Vector3.one);
                        foreach (var v in baked.vertices) Add(m.MultiplyPoint3x4(v));
                    }
                    else if (r is MeshRenderer) { Add(r.bounds.min); Add(r.bounds.max); }
                }
                return b;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(baked);
                if (temp) UnityEngine.Object.DestroyImmediate(inst);
            }
        }

        static void WriteRosterReport(ZombieRoster roster)
        {
            var lines = new List<string> { "pack\tid\theight_m\thumanoid\tboss\tweight\tprefab" };
            lines.AddRange(roster.variants.Select(v => $"{v.pack}\t{v.id}\t{v.height:F2}\t{v.humanoid}\t{v.boss}\t{v.weight}\t{AssetDatabase.GetAssetPath(v.prefab)}"));
            File.WriteAllLines(Path.Combine(ProjectSetup.ScreenshotFolder, ShotDir, "roster.tsv"), lines);
        }

        // ------------------------------------------------------------------ 5. Gallery

        const int PerRow = 6;
        const float Spacing = 1.5f, RowGap = 4f;

        static void BuildGallery(ZombieRoster roster, AnimationClip idle)
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground";
            ground.transform.localScale = new Vector3(4f, 1f, Mathf.Max(2f, roster.variants.Count / (float)PerRow * RowGap / 10f + 2f));
            var groundMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.36f, 0.38f, 0.35f) };
            AssetDatabase.CreateAsset(groundMat, $"{MaterialFolder}/GalleryGround.mat");
            ground.GetComponent<Renderer>().sharedMaterial = groundMat;
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

            var rows = new List<List<GameObject>>();
            for (int i = 0; i < roster.variants.Count; i++)
            {
                var v = roster.variants[i];
                int row = i / PerRow, col = i % PerRow;
                if (col == 0) rows.Add(new List<GameObject>());
                var pos = new Vector3((col - (PerRow - 1) * 0.5f) * Spacing, 0f, row * RowGap);
                var go = (GameObject)PrefabUtility.InstantiatePrefab(v.prefab);
                go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, 180f, 0f)); // facing the camera at -Z
                go.name = $"{i:00}_{v.id}";
                rows[row].Add(go);

                var label = new GameObject("Label");
                label.transform.SetParent(go.transform, false);
                label.transform.SetPositionAndRotation(pos + new Vector3(0f, 0.05f, col % 2 == 0 ? -0.5f : -0.85f), Quaternion.Euler(60f, 0f, 0f)); // staggered so long names don't run together
                var tm = label.AddComponent<TextMesh>();
                tm.text = $"{i:00} {v.id.Replace("Zombie_", "").Replace("ZombieBoss_", "")}{(v.boss ? " (boss)" : "")}{(v.humanoid ? "" : " [generic]")}{(v.weight <= 0 ? " [no crowd]" : "")}";
                tm.font = font;
                tm.fontSize = 48;
                tm.characterSize = 0.018f;
                tm.anchor = TextAnchor.MiddleCenter;
                tm.color = v.boss ? new Color(1f, 0.55f, 0.4f) : Color.white;
                label.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            }
            EditorSceneManager.SaveScene(scene, GalleryScenePath);
            Debug.Log($"[Zombies] Gallery scene: {GalleryScenePath} (press Play there to see them idle)");

            // Screenshots: each row front-on, sampled at different points in the idle so the poses vary.
            AnimationMode.StartAnimationMode();
            try
            {
                AnimationMode.BeginSampling();
                int k = 0;
                foreach (var row in rows)
                    foreach (var go in row)
                    {
                        var anim = go.GetComponentInChildren<Animator>();
                        if (idle != null && anim != null && anim.avatar != null && anim.avatar.isHuman)
                            AnimationMode.SampleAnimationClip(anim.gameObject, idle, idle.length * ((k++ * 0.37f) % 1f));
                    }
                AnimationMode.EndSampling();
                float width = PerRow * Spacing;
                float dist = width * 0.5f / Mathf.Tan(Mathf.Deg2Rad * 35f) + 0.4f;
                // Throwaway first render: shaders that haven't compiled yet draw black (the first row came out
                // dark with black blood the first time).
                ProjectSetup.Shot($"{ShotDir}/_warmup.png", new Vector3(0f, 1.3f, -dist), Quaternion.identity, false, 0f);
                File.Delete(Path.Combine(ProjectSetup.ScreenshotFolder, ShotDir, "_warmup.png"));
                for (int r = 0; r < rows.Count; r++)
                {
                    // Only this row showing, so the rows in front don't block the view.
                    // (renderers only: deactivating an Animator would undo the sampled pose)
                    for (int o = 0; o < rows.Count; o++) foreach (var go in rows[o]) foreach (var rd in go.GetComponentsInChildren<Renderer>()) rd.enabled = o == r;
                    float z = r * RowGap;
                    var cam = new Vector3(0f, 1.3f, z - dist);
                    ProjectSetup.Shot($"{ShotDir}/gallery_row{r + 1:00}.png", cam, Quaternion.LookRotation(new Vector3(0f, 0.75f, z) - cam), false, 0f);
                }
                foreach (var row in rows) foreach (var go in row) foreach (var rd in go.GetComponentsInChildren<Renderer>()) rd.enabled = true;
                // Whole line-up from above and behind the first row
                var over = new Vector3(0f, rows.Count * 2.2f + 4f, -rows.Count * 2.5f - 4f);
                ProjectSetup.Shot($"{ShotDir}/gallery_all.png", over, Quaternion.LookRotation(new Vector3(0f, 0f, (rows.Count - 1) * RowGap * 0.5f) - over), false, 0f);
            }
            finally { AnimationMode.StopAnimationMode(); }
        }

        // ------------------------------------------------------------------ 6. Crowd in the neighbourhood

        public static void CaptureCrowd(Options o, ZombieRoster roster)
        {
            if (!File.Exists(NeighborhoodScene)) { Debug.LogWarning($"[Zombies] {NeighborhoodScene} missing: no crowd screenshots"); return; }
            EditorSceneManager.OpenScene(NeighborhoodScene);
            var builder = UnityEngine.Object.FindFirstObjectByType<NeighborhoodBuilder>();
            if (builder == null || builder.layoutAsset == null || !builder.layoutAsset.HasLayout) { Debug.LogWarning("[Zombies] Neighbourhood has no layout"); return; }
            if (builder.FindGeneratedRoot() == null) NeighborhoodEditorUtil.Build(builder);

            var crowdGo = new GameObject(ZombieCrowd.RootName);
            var placed = new List<GameObject>();
            AnimationMode.StartAnimationMode();
            try
            {
                var crowd = crowdGo.AddComponent<ZombieCrowd>();
                crowd.roster = roster;
                crowd.neighborhood = builder;
                crowd.settings.seed = o.crowdSeed;
                crowd.settings.count = o.crowdCount;
                var plan = crowd.Plan(out int skipped);
                var clip = roster.poseController is AnimatorController ac ? ac.layers[0].stateMachine.defaultState?.motion as AnimationClip : null;
                AnimationMode.BeginSampling();
                foreach (var p in plan)
                {
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(p.variant.prefab, crowdGo.transform);
                    go.transform.SetPositionAndRotation(p.position, p.rotation);
                    go.transform.localScale *= p.scale;
                    placed.Add(go);
                    var anim = go.GetComponentInChildren<Animator>();
                    if (clip != null && anim != null && anim.avatar != null && anim.avatar.isHuman)
                        AnimationMode.SampleAnimationClip(anim.gameObject, clip, clip.length * p.animOffset);
                }
                AnimationMode.EndSampling();
                Debug.Log($"[Zombies] Crowd seed {o.crowdSeed}: {plan.Count} placed, {skipped} skipped " +
                          $"({plan.Count(p => p.cluster >= 0)} in {plan.Where(p => p.cluster >= 0).Select(p => p.cluster).Distinct().Count()} clusters)");

                // Same camera spots as the neighbourhood screenshots, plus the nearest cluster up close.
                ProjectSetup.Shot($"{ShotDir}/crowd_main_road.png", new Vector3(127.5f, 2.2f, 20f), Quaternion.LookRotation(new Vector3(0, -0.06f, 1f)), false, 0);
                ProjectSetup.Shot($"{ShotDir}/crowd_side_street.png", new Vector3(118f, 2.2f, 150f), Quaternion.LookRotation(new Vector3(-1f, -0.06f, 0)), false, 0);
                ProjectSetup.Shot($"{ShotDir}/crowd_oblique.png", new Vector3(190f, 120f, -60f), Quaternion.LookRotation(new Vector3(67.5f, 0, 150f) - new Vector3(190f, 120f, -60f)), false, 0);
                ProjectSetup.Shot($"{ShotDir}/crowd_overhead.png", new Vector3(70f, 300f, 150f), Quaternion.Euler(90, 0, 0), true, 165f);
                var clusters = plan.Where(p => p.cluster >= 0).GroupBy(p => p.cluster)
                    .Select(g => new Vector3(g.Average(p => p.position.x), g.Average(p => p.position.y), g.Average(p => p.position.z))).ToList();
                for (int i = 0; i < Mathf.Min(3, clusters.Count); i++)
                {
                    var c = clusters[i];
                    var cam = c + new Vector3(6f, 2.4f, -6f);
                    ProjectSetup.Shot($"{ShotDir}/crowd_cluster{i + 1}.png", cam, Quaternion.LookRotation(c + Vector3.up * 0.9f - cam), false, 0);
                }
            }
            finally
            {
                AnimationMode.StopAnimationMode();
                UnityEngine.Object.DestroyImmediate(crowdGo);
                // The neighbourhood scene is tracked in git: leave it exactly as it was.
                EditorSceneManager.OpenScene(NeighborhoodScene);
            }
        }

        internal static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            var parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }

    /// <summary>Clips copied into Assets/_Local/Zombies/Clips: Humanoid from their own skeleton, looping, in place.</summary>
    public class ZombieClipImporter : AssetPostprocessor
    {
        bool Ours => assetPath.StartsWith(SurvivorSetup.LocalRoot + "/Zombies/Clips/");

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
            var clips = mi.defaultClipAnimations;
            // Idles loop in place. Everything else (Mixamo swipes, bites, flinches) plays once and keeps its root
            // motion separate, so the zombie body can move by it during the action.
            bool idle = Path.GetFileName(assetPath).IndexOf("idle", StringComparison.OrdinalIgnoreCase) >= 0;
            foreach (var c in clips)
            {
                c.loopTime = idle;
                c.lockRootRotation = true;
                c.keepOriginalOrientation = true;
                c.lockRootHeightY = true;
                c.keepOriginalPositionY = !idle;
                c.heightFromFeet = idle;
                c.lockRootPositionXZ = idle;
            }
            mi.clipAnimations = clips;
        }
    }
}
