#if PW_STORM_PRESENT
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Unity.Profiling;

namespace SyntyGame.StormTools
{
    /// <summary>
    /// Plays the plain and the STORM copy of the neighbourhood one after the other, flies the same camera path in
    /// each (a street-level walk, then a high orbit over the whole quadrant), and logs frame times, draw stats and
    /// screenshots. Runs in the normal (windowed) editor so the GPU really draws:
    ///
    ///   Unity.exe -projectPath . -executeMethod SyntyGame.StormTools.StormBenchmark.Run -logFile bench.log
    ///
    /// Results: Logs/claude/bench_*.txt and Screenshots/storm/*.png. The editor quits when done.
    /// </summary>
    [InitializeOnLoad]
    public static class StormBenchmark
    {
        const string QueueKey = "SyntyGame.StormBench.Queue";
        const string ExitKey = "SyntyGame.StormBench.ExitWhenDone";
        public static string OutDir => Path.Combine("Screenshots", "storm");

        static StormBenchmark()
        {
            EditorApplication.playModeStateChanged -= OnPlayMode;
            EditorApplication.playModeStateChanged += OnPlayMode;
        }

        public static void Run() => Start(true);

        [MenuItem("SyntyGame/Storm/Benchmark Plain vs STORM")]
        public static void RunFromMenu() => Start(false);

        static void Start(bool exitWhenDone)
        {
            SessionState.SetString(QueueKey, StormNeighborhood.BaseScene + "|" + StormNeighborhood.StormScene);
            SessionState.SetBool(ExitKey, exitWhenDone);
            Directory.CreateDirectory(OutDir);
            Directory.CreateDirectory("Logs/claude");
            Next();
        }

        static void Next()
        {
            var q = SessionState.GetString(QueueKey, "");
            if (string.IsNullOrEmpty(q))
            {
                Debug.Log("[StormBench] All done.");
                if (SessionState.GetBool(ExitKey, false)) EditorApplication.Exit(0);
                return;
            }
            var parts = q.Split('|').ToList();
            string scene = parts[0];
            parts.RemoveAt(0);
            SessionState.SetString(QueueKey, string.Join("|", parts));
            SessionState.SetString("SyntyGame.StormBench.Current", scene);
            EditorSceneManager.OpenScene(scene, OpenSceneMode.Single);
            Debug.Log("[StormBench] Playing " + scene);
            EditorApplication.isPlaying = true;
        }

        static void OnPlayMode(PlayModeStateChange s)
        {
            string current = SessionState.GetString("SyntyGame.StormBench.Current", "");
            if (string.IsNullOrEmpty(current)) return;
            if (s == PlayModeStateChange.EnteredPlayMode)
            {
                var go = new GameObject("StormBenchRunner");
                var r = go.AddComponent<StormBenchRunner>();
                r.Label = Path.GetFileNameWithoutExtension(current).Replace("Neighborhood_M1_", "").ToLowerInvariant();
            }
            else if (s == PlayModeStateChange.EnteredEditMode)
            {
                SessionState.SetString("SyntyGame.StormBench.Current", "");
                EditorApplication.delayCall += Next;
            }
        }
    }

    public class StormBenchRunner : MonoBehaviour
    {
        public string Label = "run";
        const float Warmup = 4f, WalkTime = 16f, OrbitTime = 12f;
        Camera cam;
        RenderTexture rt;
        Bounds area;
        float t0;
        readonly List<float> walk = new(), orbit = new();
        readonly List<int> batches = new(), setpass = new();
        readonly List<long> tris = new();
        readonly HashSet<int> shots = new();
        string phase = "warmup";
        ProfilerRecorder recBatches, recSetPass, recTris;

        void Start()
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;
            var root = GameObject.Find(SyntyGame.World.NeighborhoodSceneBuilder.RootName);
            var cols = root != null ? root.GetComponentsInChildren<Collider>() : new Collider[0];
            area = cols.Length > 0 ? cols[0].bounds : new Bounds(Vector3.zero, new Vector3(100, 10, 100));
            foreach (var c in cols) area.Encapsulate(c.bounds);

            rt = new RenderTexture(1920, 1080, 24) { name = "StormBenchRT" };
            var go = new GameObject("StormBenchCamera");
            cam = go.AddComponent<Camera>();
            cam.targetTexture = rt;
            cam.farClipPlane = 1500f;
            cam.depth = 100;
            go.tag = "MainCamera";
            recBatches = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
            recSetPass = ProfilerRecorder.StartNew(ProfilerCategory.Render, "SetPass Calls Count");
            recTris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");
            t0 = Time.realtimeSinceStartup;
        }

        void LateUpdate()
        {
            foreach (var c in Camera.allCameras)
                if (c != cam) { c.enabled = false; if (c.CompareTag("MainCamera")) c.tag = "Untagged"; }

            float t = Time.realtimeSinceStartup - t0;
            float dt = Time.unscaledDeltaTime;
            Vector3 c0 = area.center;
            if (t < Warmup + WalkTime)
            {
                // Down the middle of the quadrant along its long side, at eye height.
                float u = Mathf.Clamp01((t - Warmup) / WalkTime);
                bool longZ = area.size.z >= area.size.x;
                Vector3 a = longZ ? new Vector3(c0.x, 1.7f, area.min.z + 5) : new Vector3(area.min.x + 5, 1.7f, c0.z);
                Vector3 b = longZ ? new Vector3(c0.x, 1.7f, area.max.z - 5) : new Vector3(area.max.x - 5, 1.7f, c0.z);
                cam.transform.position = Vector3.Lerp(a, b, u);
                cam.transform.rotation = Quaternion.LookRotation(b - a) * Quaternion.Euler(0, Mathf.Sin(u * 12f) * 35f, 0);
                if (t >= Warmup) { phase = "walk"; walk.Add(dt); Sample(); Shot(t - Warmup, new[] { 2f, 8f }, "walk"); }
            }
            else if (t < Warmup + WalkTime + OrbitTime)
            {
                phase = "orbit";
                float u = (t - Warmup - WalkTime) / OrbitTime;
                float r = Mathf.Max(area.extents.x, area.extents.z) * 1.1f;
                float ang = u * Mathf.PI * 2f;
                cam.transform.position = c0 + new Vector3(Mathf.Cos(ang) * r, 70f, Mathf.Sin(ang) * r);
                cam.transform.LookAt(new Vector3(c0.x, 0, c0.z));
                orbit.Add(dt); Sample(); Shot(t - Warmup - WalkTime, new[] { 1f, 6f }, "orbit");
            }
            else if (phase != "done")
            {
                phase = "done";
                Write();
                EditorApplication.isPlaying = false;
            }
        }

        void Sample()
        {
            batches.Add((int)recBatches.LastValue);
            setpass.Add((int)recSetPass.LastValue);
            tris.Add(recTris.LastValue);
        }

        void Shot(float t, float[] at, string name)
        {
            for (int i = 0; i < at.Length; i++)
            {
                int key = name.GetHashCode() * 31 + i;
                if (t < at[i] || shots.Contains(key)) continue;
                shots.Add(key);
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(StormBenchmark.OutDir, $"{Label}_{name}_{i}.png"), tex.EncodeToPNG());
                Destroy(tex);
            }
        }

        static string Stats(List<float> ts)
        {
            if (ts.Count == 0) return "no frames";
            var ms = ts.Select(x => x * 1000f).OrderBy(x => x).ToList();
            float avg = ms.Average();
            float p99 = ms[Mathf.Min(ms.Count - 1, (int)(ms.Count * 0.99f))];
            float worst1 = ms.Skip((int)(ms.Count * 0.99f)).DefaultIfEmpty(ms.Last()).Average();
            return $"frames={ms.Count} avg={avg:F2}ms ({1000f / avg:F0} fps) median={ms[ms.Count / 2]:F2}ms p99={p99:F2}ms 1%low={1000f / worst1:F0}fps";
        }

        void Write()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"label={Label} area={area.size.x:F0}x{area.size.z:F0}m gpu={SystemInfo.graphicsDeviceName} api={SystemInfo.graphicsDeviceType}");
            sb.AppendLine("walk  " + Stats(walk));
            sb.AppendLine("orbit " + Stats(orbit));
            if (batches.Count > 0)
                sb.AppendLine($"draw  batches avg={batches.Average():F0} max={batches.Max()} setpass avg={setpass.Average():F0} tris avg={tris.Average() / 1e6:F2}M");
            int renderers = FindObjectsByType<Renderer>().Count(r => r.enabled && r.gameObject.activeInHierarchy);
            sb.AppendLine($"unity-drawn renderers in scene={renderers}");
            File.WriteAllText($"Logs/claude/bench_{Label}.txt", sb.ToString());
            Debug.Log("[StormBench] " + sb);
        }

        void OnDestroy() { if (rt != null) rt.Release(); recBatches.Dispose(); recSetPass.Dispose(); recTris.Dispose(); }
    }
}
#endif
