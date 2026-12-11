#if PW_STORM_PRESENT
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;

namespace SyntyGame.StormTools
{
    /// <summary>
    /// Makes Synty's Shader Graphs work with STORM's GPU instancing, the way STORM's user guide (7.1) says to do it by
    /// hand: a "_Storm_Enabled" boolean keyword, and the Storm_Indirect sub graph between the object-space position and
    /// the vertex Position block (keyword Off = the original position, On = Storm_Indirect's).
    ///
    /// The graphs live in the git-ignored Synty folder, so this patches them in place on each machine; a re-import of
    /// the Synty pack undoes it, and running this again redoes it. Patched graphs are skipped. Originals are copied to
    /// Library/SyntyGame/StormShaderBackups first.
    ///
    /// Why this lives outside our asmdefs: STORM's editor code compiles into Assembly-CSharp-Editor, which an asmdef
    /// cannot reference, and the PW_STORM_PRESENT guard keeps machines without STORM compiling.
    /// </summary>
    public static class StormShaderPatch
    {
        /// <summary>Opaque/surface graphs our world meshes use. Particles, decals, skies and characters are left alone.</summary>
        public static readonly string[] SyntyGraphs =
        {
            "Assets/Synty/PolygonGeneric/Shaders/Generic_Basic.shadergraph",
            "Assets/Synty/PolygonGeneric/Shaders/Generic_Basic_Bloody.shadergraph",
            "Assets/Synty/PolygonGeneric/Shaders/Generic_Basic_Specular.shadergraph",
            "Assets/Synty/PolygonGeneric/Shaders/Generic_Basic_Specular_Bloody.shadergraph",
            "Assets/Synty/PolygonGeneric/Shaders/Generic_Standard.shadergraph",
            "Assets/Synty/PolygonGeneric/Shaders/PolygonShader.shadergraph",
            "Assets/Synty/PolygonGeneric/Shaders/PolygonShaderTransparent.shadergraph",
            "Assets/Synty/PolygonGeneric/Shaders/Triplanar_Basic.shadergraph",
            "Assets/Synty/PolygonNature/Shaders/SyntyStudios_LOD.shadergraph",
            "Assets/Synty/PolygonNature/Shaders/SyntyStudios_Moss.shadergraph",
            "Assets/Synty/PolygonNature/Shaders/SyntyStudios_Trees.shadergraph",
            "Assets/Synty/PolygonNature/Shaders/SyntyStudios_Vines.shadergraph",
            "Assets/Synty/PNB_Core/Shaders/Foliage.shadergraph",
        };

        const string StormIndirectGuid = "2774973d1b0c49049bdd0ca1c5d6684c"; // Storm/Scripts/Shaders/Storm_Indirect.shadersubgraph
        const int SubGraphInSlot = 1988078255; // its "Object Space Position" input
        const string KeywordRef = "_STORM_ENABLED";
        static string BackupDir => Path.Combine("Library", "SyntyGame", "StormShaderBackups");

        public static void BatchRun()
        {
            try
            {
                int bad = PatchAll();
                EditorApplication.Exit(bad > 0 ? 2 : 0);
            }
            catch (Exception e) { Debug.LogException(e); EditorApplication.Exit(1); }
        }

        [MenuItem("SyntyGame/Storm/Make Synty Shaders STORM-Ready")]
        public static void MenuRun() => PatchAll();

        /// <returns>How many graphs failed.</returns>
        public static int PatchAll()
        {
            if (string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(StormIndirectGuid)))
            {
                Debug.LogError("[StormShaders] STORM's Storm_Indirect sub graph is missing. Is STORM installed?");
                return 1;
            }
            int patched = 0, skipped = 0, failed = 0;
            foreach (var path in SyntyGraphs)
            {
                if (!File.Exists(path)) { Debug.Log($"[StormShaders] Not in this project, skipping: {path}"); continue; }
                try
                {
                    string result = PatchFile(path);
                    Debug.Log($"[StormShaders] {Path.GetFileName(path)}: {result}");
                    if (result.StartsWith("patched")) patched++; else skipped++;
                }
                catch (Exception e)
                {
                    failed++;
                    Debug.LogError($"[StormShaders] {path} failed: {e}");
                }
            }
            AssetDatabase.Refresh();
            Debug.Log($"[StormShaders] Done: {patched} patched, {skipped} already STORM-ready, {failed} failed.");
            return failed;
        }

        static string PatchFile(string path)
        {
            string text = File.ReadAllText(path);
            var chunks = Regex.Split(text.Trim(), @"\r?\n[ \t]*\r?\n(?=\{)");
            var objs = chunks.Select(c => JObject.Parse(c)).ToList();
            var graph = objs[0];
            if ((string)graph["m_Type"] != "UnityEditor.ShaderGraph.GraphData")
                throw new Exception("first object is not GraphData");

            JObject ById(string id) => objs.FirstOrDefault(o => (string)o["m_ObjectId"] == id);

            if (objs.Any(o => (string)o["m_Type"] == "UnityEditor.ShaderGraph.ShaderKeyword" &&
                              ((string)o["m_DefaultReferenceName"] == KeywordRef || (string)o["m_OverrideReferenceName"] == KeywordRef)))
                return "already STORM-ready";

            // The vertex Position block and its input slot.
            JObject posBlock = null;
            foreach (var b in (JArray)graph["m_VertexContext"]["m_Blocks"])
            {
                var o = ById((string)b["m_Id"]);
                if (o != null && (string)o["m_SerializedDescriptor"] == "VertexDescription.Position") { posBlock = o; break; }
            }
            if (posBlock == null) throw new Exception("no vertex Position block");
            var posBlockSlot = ById((string)posBlock["m_Slots"][0]["m_Id"]);
            int posBlockSlotId = (int)posBlockSlot["m_Id"];
            string posBlockId = (string)posBlock["m_ObjectId"];

            var edges = (JArray)graph["m_Edges"];
            var existing = edges.FirstOrDefault(e => (string)e["m_InputSlot"]["m_Node"]["m_Id"] == posBlockId &&
                                                     (int)e["m_InputSlot"]["m_SlotId"] == posBlockSlotId);

            // Where the original position comes from: whatever already feeds the block, else a new object-space Position node.
            string srcNode; int srcSlot;
            float x = -900f, y = -300f;
            var added = new List<JObject>();
            if (existing != null)
            {
                srcNode = (string)existing["m_OutputSlot"]["m_Node"]["m_Id"];
                srcSlot = (int)existing["m_OutputSlot"]["m_SlotId"];
                existing.Remove();
            }
            else
            {
                string slot = NewId();
                srcNode = NewId(); srcSlot = 0;
                added.Add(Node("UnityEditor.ShaderGraph.PositionNode", srcNode, "Position", x, y, 206, 131, new[] { slot }, sgVersion: 1,
                    extra: new JObject { ["synonyms"] = new JArray("location"), ["m_Precision"] = 1, ["m_PreviewMode"] = 2, ["m_Space"] = 0, ["m_PositionSource"] = 0 }));
                added.Add(Slot("Vector3MaterialSlot", slot, 0, "Out", 1, "Out", vec3: true));
            }

            // Keyword: Boolean, Shader Feature, Local, all stages (as in STORM's own graphs).
            string kwId = NewId();
            added.Add(new JObject
            {
                ["m_SGVersion"] = 1,
                ["m_Type"] = "UnityEditor.ShaderGraph.ShaderKeyword",
                ["m_ObjectId"] = kwId,
                ["m_Guid"] = new JObject { ["m_GuidSerialized"] = Guid.NewGuid().ToString() },
                ["m_Name"] = "STORM_ENABLED",
                ["m_DefaultRefNameVersion"] = 1,
                ["m_RefNameGeneratedByDisplayName"] = "STORM_ENABLED",
                ["m_DefaultReferenceName"] = KeywordRef,
                ["m_OverrideReferenceName"] = "",
                ["m_GeneratePropertyBlock"] = true,
                ["m_UseCustomSlotLabel"] = false,
                ["m_CustomSlotLabel"] = "",
                ["m_DismissedVersion"] = 0,
                ["m_KeywordType"] = 0,
                ["m_KeywordDefinition"] = 0,
                ["m_KeywordScope"] = 0,
                ["m_KeywordStages"] = 63,
                ["m_Entries"] = new JArray(),
                ["m_Value"] = 0,
                ["m_IsEditable"] = true,
            });

            // Storm_Indirect sub graph node.
            string subId = NewId(), subIn = NewId(), subOut = NewId();
            var sub = Node("UnityEditor.ShaderGraph.SubGraphNode", subId, "Storm_Indirect", x + 250, y - 120, 332, 94, new[] { subIn, subOut }, sgVersion: 0);
            sub["m_SerializedSubGraph"] = "{\n    \"subGraph\": {\n        \"fileID\": -5475051401550479605,\n        \"guid\": \"" + StormIndirectGuid + "\",\n        \"type\": 3\n    }\n}";
            sub["m_PropertyGuids"] = new JArray("501b7414-2d2a-4404-a726-338e36d553ec");
            sub["m_PropertyIds"] = new JArray(SubGraphInSlot);
            sub["m_Dropdowns"] = new JArray();
            sub["m_DropdownSelectedEntries"] = new JArray();
            added.Add(sub);
            added.Add(Slot("Vector3MaterialSlot", subIn, SubGraphInSlot, "Object Space Position", 0, "Vector3_314C8600", vec3: true));
            added.Add(Slot("Vector3MaterialSlot", subOut, 1, "Object Space Position", 1, "ObjectSpacePosition", vec3: true));

            // Keyword node: Out(0), On(1), Off(2).
            string kwNode = NewId(), kOut = NewId(), kOn = NewId(), kOff = NewId();
            var kn = Node("UnityEditor.ShaderGraph.KeywordNode", kwNode, "STORM_ENABLED", x + 650, y, 150, 118, new[] { kOut, kOn, kOff }, sgVersion: 0);
            kn["m_Keyword"] = new JObject { ["m_Id"] = kwId };
            added.Add(kn);
            added.Add(Slot("DynamicVectorMaterialSlot", kOut, 0, "Out", 1, "Out"));
            added.Add(Slot("DynamicVectorMaterialSlot", kOn, 1, "On", 0, "On"));
            added.Add(Slot("DynamicVectorMaterialSlot", kOff, 2, "Off", 0, "Off"));

            edges.Add(Edge(srcNode, srcSlot, subId, SubGraphInSlot));
            edges.Add(Edge(srcNode, srcSlot, kwNode, 2));
            edges.Add(Edge(subId, 1, kwNode, 1));
            edges.Add(Edge(kwNode, 0, posBlockId, posBlockSlotId));

            var nodes = (JArray)graph["m_Nodes"];
            foreach (var o in added)
                if (((string)o["m_Type"]).EndsWith("Node")) nodes.Add(new JObject { ["m_Id"] = o["m_ObjectId"] });
            ((JArray)graph["m_Keywords"]).Add(new JObject { ["m_Id"] = kwId });
            var cats = (JArray)graph["m_CategoryData"];
            if (cats != null && cats.Count > 0)
            {
                var cat = ById((string)cats[0]["m_Id"]);
                ((JArray)cat?["m_ChildObjectList"])?.Add(new JObject { ["m_Id"] = kwId });
            }

            objs.AddRange(added);

            Directory.CreateDirectory(BackupDir);
            string backup = Path.Combine(BackupDir, Path.GetFileName(path));
            if (!File.Exists(backup)) File.Copy(path, backup);

            var sb = new StringBuilder();
            for (int i = 0; i < objs.Count; i++)
            {
                if (i > 0) sb.Append("\n\n");
                sb.Append(Serialize(objs[i]));
            }
            sb.Append("\n\n");
            File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
            return existing != null ? "patched (kept its existing position input)" : "patched";
        }

        static string NewId() => Guid.NewGuid().ToString("N");

        static JObject Node(string type, string id, string name, float x, float y, float w, float h, string[] slots, int sgVersion, JObject extra = null)
        {
            var o = new JObject
            {
                ["m_SGVersion"] = sgVersion,
                ["m_Type"] = type,
                ["m_ObjectId"] = id,
                ["m_Group"] = new JObject { ["m_Id"] = "" },
                ["m_Name"] = name,
                ["m_DrawState"] = new JObject
                {
                    ["m_Expanded"] = true,
                    ["m_Position"] = new JObject { ["serializedVersion"] = "2", ["x"] = x, ["y"] = y, ["width"] = w, ["height"] = h },
                },
                ["m_Slots"] = new JArray(slots.Select(s => new JObject { ["m_Id"] = s })),
                ["synonyms"] = new JArray(),
                ["m_Precision"] = 0,
                ["m_PreviewExpanded"] = false,
                ["m_DismissedVersion"] = 0,
                ["m_PreviewMode"] = 0,
                ["m_CustomColors"] = new JObject { ["m_SerializableColors"] = new JArray() },
            };
            if (extra != null) foreach (var p in extra.Properties()) o[p.Name] = p.Value;
            return o;
        }

        static JObject Slot(string type, string id, int slotId, string display, int slotType, string shaderName, bool vec3 = false)
        {
            JObject V() => vec3 ? new JObject { ["x"] = 0f, ["y"] = 0f, ["z"] = 0f } : new JObject { ["x"] = 0f, ["y"] = 0f, ["z"] = 0f, ["w"] = 0f };
            var o = new JObject
            {
                ["m_SGVersion"] = 0,
                ["m_Type"] = "UnityEditor.ShaderGraph." + type,
                ["m_ObjectId"] = id,
                ["m_Id"] = slotId,
                ["m_DisplayName"] = display,
                ["m_SlotType"] = slotType,
                ["m_Hidden"] = false,
                ["m_ShaderOutputName"] = shaderName,
                ["m_StageCapability"] = 3,
                ["m_Value"] = V(),
                ["m_DefaultValue"] = V(),
            };
            if (vec3) o["m_Labels"] = new JArray();
            return o;
        }

        static JObject Edge(string outNode, int outSlot, string inNode, int inSlot) => new JObject
        {
            ["m_OutputSlot"] = new JObject { ["m_Node"] = new JObject { ["m_Id"] = outNode }, ["m_SlotId"] = outSlot },
            ["m_InputSlot"] = new JObject { ["m_Node"] = new JObject { ["m_Id"] = inNode }, ["m_SlotId"] = inSlot },
        };

        static string Serialize(JObject o)
        {
            using var sw = new StringWriter();
            using (var w = new JsonTextWriter(sw) { Formatting = Formatting.Indented, Indentation = 4, IndentChar = ' ' })
                o.WriteTo(w);
            return sw.ToString().Replace("\r\n", "\n");
        }
    }
}
#endif
