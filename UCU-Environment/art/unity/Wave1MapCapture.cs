// UCU-Environment: Headless Unity 7 ACES-tonemapped Before/After capture for Wave 1 biomes
// (Lowlands, Tundra, Polar) using real MoodController + SkyScattering + BTFinalComposite.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BattleTech.Rendering;
using BattleTech.Rendering.Mood;
using BattleTech.Rendering.Trees;
using UCU.URP;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class Wave1MapCapture
{
    private static readonly Dictionary<string, string> RetailToHd = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        // Lowlands
        ["envPrfTree_shortAlder_lowland_spring_shapeA_destruct_whole"] = "ucuPrfTree_shortAlder_lowland_spring_shapeA",
        ["envPrfTree_shortAlder_lowland_spring_shapeB_destruct_whole"] = "ucuPrfTree_shortAlder_lowland_spring_shapeB",
        ["envPrfTree_shortAlder_lowland_fall_shapeA_destruct_whole"]   = "ucuPrfTree_shortAlder_lowland_fall_shapeA",
        ["envPrfTree_shortAlder_lowland_fall_shapeB_destruct_whole"]   = "ucuPrfTree_shortAlder_lowland_fall_shapeB",
        ["envPrfTree_shortYew_lowland_spring_shapeA_destruct_whole"]   = "ucuPrfTree_shortYew_lowland_spring_shapeA",
        ["envPrfTree_shortYew_lowland_spring_shapeB_destruct_whole"]   = "ucuPrfTree_shortYew_lowland_spring_shapeB",
        ["envPrfTree_shortYew_lowland_fall_shapeA_destruct_whole"]     = "ucuPrfTree_shortYew_lowland_fall_shapeA",
        ["envPrfTree_shortYew_lowland_fall_shapeB_destruct_whole"]     = "ucuPrfTree_shortYew_lowland_fall_shapeB",
        ["envPrfTree_tallElm_lowland_spring_shapeA_destruct_whole"]    = "ucuPrfTree_tallElm_lowland_spring_shapeA",
        ["envPrfTree_tallElm_lowland_spring_shapeB_destruct_whole"]    = "ucuPrfTree_tallElm_lowland_spring_shapeB",
        ["envPrfTree_tallElm_lowland_fall_shapeA_destruct_whole"]      = "ucuPrfTree_tallElm_lowland_fall_shapeA",
        ["envPrfTree_tallElm_lowland_fall_shapeB_destruct_whole"]      = "ucuPrfTree_tallElm_lowland_fall_shapeB",
        // Tundra
        ["envPrfTree_shortAlder_tundra_frozen_shapeA_destruct_whole"]  = "ucuPrfTree_shortAlder_tundra_frozen_shapeA",
        ["envPrfTree_shortAlder_tundra_frozen_shapeB_destruct_whole"]  = "ucuPrfTree_shortAlder_tundra_frozen_shapeB",
        ["envPrfTree_tallElm_tundra_frozen_shapeA_destruct_whole"]     = "ucuPrfTree_tallElm_tundra_frozen_shapeA",
        ["envPrfTree_tallElm_tundra_frozen_shapeB_destruct_whole"]     = "ucuPrfTree_tallElm_tundra_frozen_shapeB",
        ["envPrfTree_snowPine_tundra_frozen_shapeA_destruct_whole"]    = "ucuPrfTree_snowPine_tundra_frozen_shapeA",
        ["envPrfTree_snowPine_tundra_frozen_shapeB_destruct_whole"]    = "ucuPrfTree_snowPine_tundra_frozen_shapeB",
        ["envPrfTree_snowPine_tundra_frozen_shapeC_destruct_whole"]    = "ucuPrfTree_snowPine_tundra_frozen_shapeC",
        ["envPrfTree_deadWood_tundra_frozen_shapeA_destruct_whole"]    = "ucuPrfTree_deadWood_tundra_frozen_shapeA",
        ["envPrfTree_deadWood_tundra_frozen_shapeB_destruct_whole"]    = "ucuPrfTree_deadWood_tundra_frozen_shapeB",
        // Polar
        ["envPrfTree_birch_polar_frozen_shapeA_destruct_whole"]        = "ucuPrfTree_birch_polar_frozen_shapeA",
        ["envPrfTree_snowPine_polar_frozen_shapeA_destruct_whole"]     = "ucuPrfTree_snowPine_polar_frozen_shapeA",
        ["envPrfTree_snowPine_polar_frozen_shapeB_destruct_whole"]     = "ucuPrfTree_snowPine_polar_frozen_shapeB",
        ["envPrfTree_snowPine_polar_frozen_shapeC_destruct_whole"]     = "ucuPrfTree_snowPine_polar_frozen_shapeC",
        ["envPrfTree_deadWood_polar_frozen_shapeA_destruct_whole"]     = "ucuPrfTree_deadWood_polar_frozen_shapeA",
        ["envPrfTree_deadWood_polar_frozen_shapeB_destruct_whole"]     = "ucuPrfTree_deadWood_polar_frozen_shapeB",
        ["envPrfTree_deadWood_polar_frozen_shapeC_destruct_whole"]     = "ucuPrfTree_deadWood_polar_frozen_shapeC",
    };

    private static string GetArg(string flag)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (args[i] == flag) return args[i + 1];
        return null;
    }

    public static void CaptureBatch()
    {
        int code = 0;
        int errorCount = 0;
        var errorLines = new List<string>();
        Application.LogCallback onLog = (msg, stack, type) =>
        {
            if (type == LogType.Error || type == LogType.Exception || type == LogType.Assert)
            {
                if (msg != null && msg.Contains("Static Batching is not supported by Surface Cache GI"))
                    return;
                errorCount++;
                if (errorLines.Count < 20) errorLines.Add($"[{type}] {msg}");
            }
        };
        Application.logMessageReceived += onLog;

        string scenePath = GetArg("-ucuScene");
        string moodName  = GetArg("-ucuMood") ?? "VerdantDayFoggy";
        string tag       = GetArg("-ucuTag") ?? "wave1";
        string bundlePath = GetArg("-ucuBundle");
        string outDir    = GetArg("-ucuOut");
        string phase     = (GetArg("-ucuPhase") ?? "after").ToLowerInvariant();
        AssetBundle ab = null;
        Terrain terrain = null;
        TreePrototype[] originalProtos = null;

        try
        {
            ShaderUtil.allowAsyncCompilation = false;
            if (string.IsNullOrEmpty(scenePath) || string.IsNullOrEmpty(outDir))
                throw new ArgumentException("Required args: -ucuScene <assetPath> -ucuOut <dir>");
            Directory.CreateDirectory(outDir);

            EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Single);
            // Edit-mode batchmode does not run HBS runtime decal mesh builders, leaving empty "Decal Mesh" filters
            // whose null index buffers cause URP RenderGraph to abort on Arctic/Tundra maps. Disable only empty decal renderers.
            int skippedEmptyDecals = 0;
            foreach (var mf in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            {
                var m = mf.sharedMesh;
                if (m != null && m.name == "Decal Mesh" && (m.subMeshCount == 0 || m.GetIndexCount(0) == 0))
                {
                    var mr = mf.GetComponent<MeshRenderer>();
                    if (mr != null && mr.enabled) { mr.enabled = false; skippedEmptyDecals++; }
                }
            }
            if (skippedEmptyDecals > 0)
                Debug.Log($"[ucu-w1-capture] Disabled {skippedEmptyDecals} uninitialized Edit-mode 'Decal Mesh' renderer(s).");

            terrain = Terrain.activeTerrain ?? UnityEngine.Object.FindFirstObjectByType<Terrain>();
            if (terrain == null || terrain.terrainData == null)
                throw new InvalidOperationException("No active Terrain in " + scenePath);

            Vector3 groveFocus = FindMixedTreeGrove(terrain);
            Debug.Log($"[ucu-w1-capture] tag={tag} phase={phase} scene={scenePath} focus={groveFocus} totalInstances={terrain.terrainData.treeInstances.Length}");

            int swapped = 0;
            int totalProtos = terrain.terrainData.treePrototypes.Length;
            if (phase == "after")
            {
                ab = AssetBundle.LoadFromFile(bundlePath);
                if (ab == null) throw new InvalidOperationException("Failed to load bundle: " + bundlePath);
                Shader liveVeg = Resources.Load<Shader>("hbs-shaders/bt-vegetation") ?? Shader.Find("BT_Vegetation");
                TreePrototype[] protos = terrain.terrainData.treePrototypes;
                originalProtos = new TreePrototype[protos.Length];
                for (int i = 0; i < protos.Length; i++)
                {
                    originalProtos[i] = new TreePrototype { prefab = protos[i].prefab, bendFactor = protos[i].bendFactor };
                    if (protos[i].prefab != null && RetailToHd.TryGetValue(protos[i].prefab.name, out string hdName))
                    {
                        var hdPrefab = ab.LoadAsset<GameObject>(hdName);
                        if (hdPrefab != null)
                        {
                            if (liveVeg != null) RebindVegShader(hdPrefab, liveVeg);
                            protos[i].prefab = hdPrefab;
                            swapped++;
                        }
                    }
                }
                terrain.terrainData.treePrototypes = protos;
                Debug.Log($"[ucu-w1-capture] Swapped {swapped}/{protos.Length} TerrainData tree prototypes.");
                if (swapped == 0)
                    throw new InvalidOperationException("Expected at least 1 TerrainData tree prototype to swap in after phase, got 0.");
            }

            GameObject camRoot = null;
            Camera cam = null;
            var camPrefab = Resources.Load<GameObject>("internal/GameCamera");
            if (camPrefab != null)
            {
                camRoot = UnityEngine.Object.Instantiate(camPrefab);
                camRoot.name = "UCU_Wave1CaptureCam";
                cam = camRoot.GetComponentInChildren<Camera>(true);
                foreach (var mb in camRoot.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (mb == null) continue;
                    string tn = mb.GetType().Name;
                    if (tn == "CameraControl" || tn == "DebugFlyCameraControl") mb.enabled = false;
                }
            }
            if (cam == null)
            {
                camRoot = new GameObject("UCU_Wave1CaptureCam");
                cam = camRoot.AddComponent<Camera>();
            }
            cam.gameObject.tag = "MainCamera";
            cam.enabled = true;
            cam.fieldOfView = 42f;
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 2000f;
            cam.cullingMask &= ~((1 << 23) | (1 << 20) | (1 << 25));
            BTUrpCameraBridge.ApplyRenderer(cam);

            ApplyMood(cam, moodName);

            var rtTrees = cam.GetComponent<RenderTrees>() ?? cam.gameObject.AddComponent<RenderTrees>();
            rtTrees.enabled = true;
            rtTrees.distanceRange = 850f;
            rtTrees.shadowCastingDistance = 500f;

            int tacMag = RenderView(cam, rtTrees,
                groveFocus + new Vector3(-52f, 62f, -52f),
                groveFocus + new Vector3(0f, 7f, 0f),
                Path.Combine(outDir, $"unity_{tag}_{phase}_tactical.png"), 1920, 1080);

            Vector3 clsOff = tag == "lowlands" ? new Vector3(-22f, 18f, -22f) : new Vector3(-28f, 23f, -28f);
            float clsLookY = tag == "lowlands" ? 8.0f : 9.0f;
            int clsMag = RenderView(cam, rtTrees,
                groveFocus + clsOff,
                groveFocus + new Vector3(0f, clsLookY, 0f),
                Path.Combine(outDir, $"unity_{tag}_{phase}_closeup.png"), 1920, 1080);

            UnityEngine.Object.DestroyImmediate(camRoot);

            string summary = $"CAPTURE OK [{tag}/{phase}]: swapped={swapped}/{totalProtos} mood={moodName} focus={groveFocus} magentaPx=(tac={tacMag},cls={clsMag}) consoleErrors={errorCount}";
            if (errorLines.Count > 0) summary += "\n" + string.Join("\n", errorLines);
            File.WriteAllText(Path.Combine(outDir, $"capture-report-{tag}-{phase}.txt"), summary);
            Debug.Log("[ucu-w1-capture] " + summary);
            if (errorCount > 0 || tacMag > 0 || clsMag > 0) code = 2;
        }
        catch (Exception ex)
        {
            Debug.LogError("[ucu-w1-capture] Failed: " + ex);
            code = 1;
        }
        finally
        {
            if (terrain != null && terrain.terrainData != null && originalProtos != null)
                terrain.terrainData.treePrototypes = originalProtos;
            RenderTrees.ClearStaticData();
            QuadTreePrototype.ClearStaticData();
            if (ab != null) ab.Unload(true);
            Application.logMessageReceived -= onLog;
        }
        EditorApplication.Exit(code);
    }

    private static void RebindVegShader(GameObject prefab, Shader liveVeg)
    {
        foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
        {
            foreach (Material m in r.sharedMaterials)
            {
                if (m == null) continue;
                int q = m.renderQueue;
                bool at = m.IsKeywordEnabled("_ALPHATEST_ON");
                m.shader = liveVeg;
                m.renderQueue = q;
                if (at) m.EnableKeyword("_ALPHATEST_ON");
                else m.DisableKeyword("_ALPHATEST_ON");
            }
        }
    }

    private static Vector3 FindMixedTreeGrove(Terrain terrain)
    {
        var td = terrain.terrainData;
        var protos = td.treePrototypes;
        var insts = td.treeInstances;
        Vector3 tPos = terrain.transform.position;
        Vector3 tSize = td.size;
        var cells = new Dictionary<(int, int), (int count, HashSet<int> species, Vector3 sum)>();
        for (int i = 0; i < insts.Length; i++)
        {
            int pIdx = insts[i].prototypeIndex;
            if (pIdx < 0 || pIdx >= protos.Length || protos[pIdx].prefab == null) continue;
            if (!protos[pIdx].prefab.name.Contains("envPrfTree_")) continue;
            Vector3 wp = new Vector3(
                insts[i].position.x * tSize.x + tPos.x,
                insts[i].position.y * tSize.y + tPos.y,
                insts[i].position.z * tSize.z + tPos.z);
            var key = ((int)Mathf.Floor(wp.x / 40f), (int)Mathf.Floor(wp.z / 40f));
            if (!cells.TryGetValue(key, out var val)) val = (0, new HashSet<int>(), Vector3.zero);
            val.count++;
            val.species.Add(pIdx);
            val.sum += wp;
            cells[key] = val;
        }
        int bestScore = -1;
        Vector3 bestPos = tPos + new Vector3(tSize.x * 0.5f, 0f, tSize.z * 0.5f);
        foreach (var kv in cells)
        {
            int score = kv.Value.count + kv.Value.species.Count * 14;
            if (score > bestScore)
            {
                bestScore = score;
                bestPos = kv.Value.sum / kv.Value.count;
            }
        }
        bestPos.y = terrain.SampleHeight(bestPos) + tPos.y;
        return bestPos;
    }

    private static void ApplyMood(Camera cam, string moodName)
    {
        var settings = Resources.Load<MoodSettings>("Moods/" + moodName);
        var mood = UnityEngine.Object.FindFirstObjectByType<MoodController>();
        if (mood != null && settings != null)
        {
            mood.currentMood = settings;
            var applyM = typeof(MoodController).GetMethod("ApplyMoodSettings", BindingFlags.NonPublic | BindingFlags.Instance);
            if (applyM != null) applyM.Invoke(mood, new object[] { true, false });
            else mood.CurrentMood = settings;
        }
        var sky = cam.GetComponent<SkyScattering>();
        if (sky != null)
        {
            if (settings != null) sky.skySettings = settings.skySettings;
            sky.cameraHeight = Mathf.Max(20f, cam.transform.position.y);
            sky.RebuildSkyLUTs(sky.cameraHeight);
            sky.ApplyUrpGlobals();
            cam.clearFlags = CameraClearFlags.Skybox;
        }
        BTUrpCameraBridge.InvalidateMoodCache();
        BTUrpLightBridge.SyncAllNow();
        cam.allowHDR = true;
        float ev = (settings != null && settings.tonemapSettings.EV >= 1f) ? settings.tonemapSettings.EV : 15f;
        Shader.SetGlobalFloat("_EV", ev);
        Shader.SetGlobalVector("_WhiteBalance", Vector4.one);
        RenderSettings.ambientMode = AmbientMode.Skybox;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        var skyMat = RenderSettings.skybox;
        if (skyMat != null) skyMat.EnableKeyword("_SUNDISK_NONE");
        DynamicGI.UpdateEnvironment();
        if (skyMat != null) skyMat.DisableKeyword("_SUNDISK_NONE");
    }

    private static int RenderView(Camera cam, RenderTrees rtTrees, Vector3 pos, Vector3 target, string pngPath, int w, int h)
    {
        cam.transform.position = pos;
        cam.transform.LookAt(target, Vector3.up);
        var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        cam.targetTexture = rt;
        Action<ScriptableRenderContext, Camera> onBegin = (ctx, c) =>
        {
            if (c == cam && rtTrees.drawTrees)
            {
                rtTrees.ApplyUrp(cam);
                ForceSubmitVisibleNodes(rtTrees, cam);
            }
        };
        RenderPipelineManager.beginCameraRendering += onBegin;
        try { cam.Render(); cam.Render(); }
        finally { RenderPipelineManager.beginCameraRendering -= onBegin; }

        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        tex.Apply();
        Color32[] px = tex.GetPixels32();
        int mag = 0;
        for (int i = 0; i < px.Length; i++)
            if (px[i].r > 235 && px[i].g < 20 && px[i].b > 235) mag++;
        File.WriteAllBytes(pngPath, tex.EncodeToPNG());
        RenderTexture.active = prev;
        cam.targetTexture = null;
        UnityEngine.Object.DestroyImmediate(tex);
        UnityEngine.Object.DestroyImmediate(rt);
        Debug.Log($"[ucu-w1-capture] Wrote {pngPath} (magentaPx={mag})");
        return mag;
    }

    private static void ForceSubmitVisibleNodes(RenderTrees rtTrees, Camera cam)
    {
        var qt = typeof(RenderTrees).GetField("_quadTree", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(rtTrees);
        if (qt == null) return;
        var cg = typeof(QuadTree).GetField("treeCullingGroup", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(qt) as CullingGroup;
        if (cg != null)
        {
            var spheres = typeof(QuadTree).GetField("cullingSpheres", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(qt) as BoundingSphere[];
            if (spheres != null)
                for (int i = 0; i < spheres.Length; i++)
                    if (cg.IsVisible(i)) return;
        }
        var nodes = typeof(QuadTree).GetField("quadTreeNodes", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(qt) as System.Collections.IList;
        if (nodes == null || nodes.Count == 0) return;
        Plane[] planes = GeometryUtility.CalculateFrustumPlanes(cam);
        var proc = nodes[0].GetType().GetMethod("ProcessDrawCommands", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        var boundsF = nodes[0].GetType().GetField("nodeBounds", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
        if (proc == null || boundsF == null) return;
        for (int i = 0; i < nodes.Count; i++)
        {
            Bounds nb = (Bounds)boundsF.GetValue(nodes[i]);
            if (GeometryUtility.TestPlanesAABB(planes, nb))
                proc.Invoke(nodes[i], new object[] { planes, cam.transform.position, rtTrees.distanceRange, cam });
        }
    }
}
