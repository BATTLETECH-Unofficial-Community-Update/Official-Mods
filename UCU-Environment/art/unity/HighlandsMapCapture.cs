// UCU-Environment: Headless Unity 7 batchmode before/after capture on mapArena_bigLoch_vHigh.
// Tests the real RenderTrees -> QuadTreePrototype -> QuadTreeData 2-submesh indirect render path
// with the live BT_Vegetation shader (never saves the scene or mutates TerrainData on disk).
// Run once with -ucuPhase before and once with -ucuPhase after so each capture executes in a clean
// single-frame Editor batchmode context (no queued camera=null draw commands leaking across OnDisable).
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

public static class HighlandsMapCapture
{
    private const string ScenePath = "Assets/Level Design/Maps/mapArena_bigLoch_vHigh/mapArena_bigLoch_vHigh.unity";

    private static readonly Dictionary<string, string> RetailToHd = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["envPrfTree_tallPine_highland_spring_shapeA_destruct_whole"] = "ucuPrfTree_tallPine_highland_spring_shapeA",
        ["envPrfTree_tallPine_highland_spring_shapeB_destruct_whole"] = "ucuPrfTree_tallPine_highland_spring_shapeB",
        ["envPrfTree_tallPine_highland_spring_shapeC_destruct_whole"] = "ucuPrfTree_tallPine_highland_spring_shapeC",
        ["envPrfTree_tallPine_highland_spring_shapeD_destruct_whole"] = "ucuPrfTree_tallPine_highland_spring_shapeD",
        ["envPrfTree_tallPine_highland_spring_shapeE_destruct_whole"] = "ucuPrfTree_tallPine_highland_spring_shapeE",
        ["envPrfTree_tallPine_highland_spring_shapeF_destruct_whole"] = "ucuPrfTree_tallPine_highland_spring_shapeF",
        ["envPrfTree_tallPine_highland_fall_shapeA_destruct_whole"] = "ucuPrfTree_tallPine_highland_fall_shapeA",
        ["envPrfTree_tallPine_highland_fall_shapeB_destruct_whole"] = "ucuPrfTree_tallPine_highland_fall_shapeB",
        ["envPrfTree_tallPine_highland_fall_shapeC_destruct_whole"] = "ucuPrfTree_tallPine_highland_fall_shapeC",
        ["envPrfTree_tallPine_highland_fall_shapeD_destruct_whole"] = "ucuPrfTree_tallPine_highland_fall_shapeD",
        ["envPrfTree_tallPine_highland_fall_shapeE_destruct_whole"] = "ucuPrfTree_tallPine_highland_fall_shapeE",
        ["envPrfTree_tallPine_highland_fall_shapeF_destruct_whole"] = "ucuPrfTree_tallPine_highland_fall_shapeF",
        ["envPrfTree_tallScotsPine_highland_spring_shapeB_destruct_whole"] = "ucuPrfTree_tallScotsPine_highland_spring_shapeB",
        ["envPrfTree_tallScotsPine_highland_fall_shapeB_destruct_whole"] = "ucuPrfTree_tallScotsPine_highland_fall_shapeB",
        ["envPrfTree_shortScotsPine_highland_spring_shapeA_destruct_whole"] = "ucuPrfTree_shortScotsPine_highland_spring_shapeA",
        ["envPrfTree_shortScotsPine_highland_fall_shapeA_destruct_whole"] = "ucuPrfTree_shortScotsPine_highland_fall_shapeA",
        ["envPrfTree_shortOak_highland_spring_shapeA_destruct_whole"] = "ucuPrfTree_shortOak_highland_spring_shapeA",
        ["envPrfTree_shortOak_highland_spring_shapeB_destruct_whole"] = "ucuPrfTree_shortOak_highland_spring_shapeB",
        ["envPrfTree_shortOak_highland_fall_shapeA_destruct_whole"] = "ucuPrfTree_shortOak_highland_fall_shapeA",
        ["envPrfTree_shortOak_highland_fall_shapeB_destruct_whole"] = "ucuPrfTree_shortOak_highland_fall_shapeB",
        ["envPrfTree_mountainAsh_highland_spring_shapeB_destruct_whole"] = "ucuPrfTree_mountainAsh_highland_spring_shapeB",
        ["envPrfTree_mountainAsh_highland_fall_shapeB_destruct_whole"] = "ucuPrfTree_mountainAsh_highland_fall_shapeB",
        ["envPrfTree_mountainAsh_highland_spring_shapeA_destruct_whole"] = "ucuPrfTree_mountainAsh_highland_spring_shapeB",
        ["envPrfTree_mountainAsh_highland_fall_shapeA_destruct_whole"] = "ucuPrfTree_mountainAsh_highland_fall_shapeB",
        ["envPrfTree_tallFallenPine_highland_spring_shapeA"] = "ucuPrfTree_tallFallenPine_highland_spring_shapeA",
        ["envPrfTree_tallFallenPine_highland_fall_shapeA"] = "ucuPrfTree_tallFallenPine_highland_fall_shapeA",
        ["envPrfTree_tallPineStump_highland_spring_shapeA"] = "ucuPrfTree_tallPineStump_highland_spring_shapeA",
        ["envPrfTree_tallPineStump_highland_fall_shapeA"] = "ucuPrfTree_tallPineStump_highland_fall_shapeA",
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
                    return; // unrelated Unity 7 Edit-mode Surface Cache GI assert on static scene props
                errorCount++;
                if (errorLines.Count < 20) errorLines.Add($"[{type}] {msg}");
            }
        };
        Application.logMessageReceived += onLog;

        string bundlePath = GetArg("-ucuBundle");
        string outDir = GetArg("-ucuOut");
        string phase = (GetArg("-ucuPhase") ?? "after").ToLowerInvariant();
        AssetBundle ab = null;
        Terrain terrain = null;
        TreePrototype[] originalProtos = null;

        try
        {
            ShaderUtil.allowAsyncCompilation = false;
            if (string.IsNullOrEmpty(outDir))
                throw new ArgumentException("Required arg: -ucuOut <dir>");
            Directory.CreateDirectory(outDir);

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            terrain = Terrain.activeTerrain ?? UnityEngine.Object.FindFirstObjectByType<Terrain>();
            if (terrain == null || terrain.terrainData == null)
                throw new InvalidOperationException("No active Terrain found in " + ScenePath);

            Vector3 groveFocus = FindMixedTreeGrove(terrain);
            Debug.Log($"[ucu-capture] phase={phase} groveFocus={groveFocus} totalTreeInstances={terrain.terrainData.treeInstances.Length}");

            int swapped = 0;
            int totalProtos = terrain.terrainData.treePrototypes.Length;
            if (phase == "after")
            {
                if (string.IsNullOrEmpty(bundlePath))
                    throw new ArgumentException("Required arg for after phase: -ucuBundle <path>");
                ab = AssetBundle.LoadFromFile(bundlePath);
                if (ab == null)
                    throw new InvalidOperationException("Failed to load bundle: " + bundlePath);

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
                Debug.Log($"[ucu-capture] Swapped {swapped}/{protos.Length} TerrainData tree prototypes to HD 2-submesh prefabs.");
            }

            // Instantiate retail GameCamera (carrying SkyScattering + RenderTrees + URP camera rig)
            // and apply authentic Highlands mood ("VerdantDayFoggy") so lighting & sky match in-game!
            GameObject camRoot = null;
            Camera cam = null;
            var camPrefab = Resources.Load<GameObject>("internal/GameCamera");
            if (camPrefab != null)
            {
                camRoot = UnityEngine.Object.Instantiate(camPrefab);
                camRoot.name = "UCU_CaptureGameCamera";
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
                camRoot = new GameObject("UCU_CaptureCam");
                cam = camRoot.AddComponent<Camera>();
            }
            cam.gameObject.tag = "MainCamera"; // Required by QuadTree's CullingGroup.targetCamera = Camera.main
            cam.enabled = true;
            cam.fieldOfView = 42f;
            cam.nearClipPlane = 0.5f;
            cam.farClipPlane = 2000f;
            cam.cullingMask &= ~((1 << 23) | (1 << 20) | (1 << 25)); // exclude Reflector, Space, Starmap
            BTUrpCameraBridge.ApplyRenderer(cam);

            ApplyHighlandsMood(cam, "VerdantDayFoggy");

            var rtTrees = cam.GetComponent<RenderTrees>() ?? cam.gameObject.AddComponent<RenderTrees>();
            rtTrees.enabled = true;
            rtTrees.distanceRange = 850f;
            rtTrees.shadowCastingDistance = 500f;

            int tacMag = RenderView(cam, rtTrees,
                groveFocus + new Vector3(-52f, 62f, -52f),
                groveFocus + new Vector3(0f, 7f, 0f),
                Path.Combine(outDir, $"unity_bigloch_{phase}_tactical.png"), 1920, 1080);

            int clsMag = RenderView(cam, rtTrees,
                groveFocus + new Vector3(-22f, 18f, -22f),
                groveFocus + new Vector3(0f, 8.5f, 0f),
                Path.Combine(outDir, $"unity_bigloch_{phase}_closeup.png"), 1920, 1080);

            UnityEngine.Object.DestroyImmediate(camRoot);

            string summary = $"CAPTURE OK [{phase}]: swapped={swapped}/{totalProtos} focus={groveFocus} magentaPx=(tac={tacMag},cls={clsMag}) consoleErrors={errorCount}";
            if (errorLines.Count > 0) summary += "\n" + string.Join("\n", errorLines);
            File.WriteAllText(Path.Combine(outDir, $"capture-report-{phase}.txt"), summary);
            Debug.Log("[ucu-capture] " + summary);
            if (errorCount > 0 || tacMag > 0 || clsMag > 0) code = 2;
        }
        catch (Exception ex)
        {
            Debug.LogError("[ucu-capture] Failed: " + ex);
            code = 1;
        }
        finally
        {
            if (terrain != null && terrain.terrainData != null && originalProtos != null)
            {
                // Restore original retail TerrainData prototypes immediately (never dirty the repo asset!)
                terrain.terrainData.treePrototypes = originalProtos;
            }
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

        var cellCounts = new Dictionary<(int, int), (int count, HashSet<int> species, Vector3 sum)>();
        for (int i = 0; i < insts.Length; i++)
        {
            int pIdx = insts[i].prototypeIndex;
            if (pIdx < 0 || pIdx >= protos.Length || protos[pIdx].prefab == null) continue;
            string pname = protos[pIdx].prefab.name;
            if (!pname.Contains("envPrfTree_") || pname.Contains("Stump") || pname.Contains("Fallen")) continue;

            Vector3 wp = new Vector3(
                insts[i].position.x * tSize.x + tPos.x,
                insts[i].position.y * tSize.y + tPos.y,
                insts[i].position.z * tSize.z + tPos.z);
            var key = ((int)Mathf.Floor(wp.x / 40f), (int)Mathf.Floor(wp.z / 40f));
            if (!cellCounts.TryGetValue(key, out var val))
                val = (0, new HashSet<int>(), Vector3.zero);
            val.count++;
            val.species.Add(pIdx);
            val.sum += wp;
            cellCounts[key] = val;
        }

        int bestScore = -1;
        Vector3 bestPos = tPos + new Vector3(tSize.x * 0.5f, 0f, tSize.z * 0.5f);
        foreach (var kv in cellCounts)
        {
            int score = kv.Value.count + kv.Value.species.Count * 12;
            if (score > bestScore)
            {
                bestScore = score;
                bestPos = kv.Value.sum / kv.Value.count;
            }
        }
        bestPos.y = terrain.SampleHeight(bestPos) + tPos.y;
        return bestPos;
    }

    private static void ApplyHighlandsMood(Camera cam, string moodName)
    {
        var settings = Resources.Load<MoodSettings>("Moods/" + moodName);
        var mood = UnityEngine.Object.FindFirstObjectByType<MoodController>();
        if (mood != null && settings != null)
        {
            mood.currentMood = settings;
            var applyM = typeof(MoodController).GetMethod("ApplyMoodSettings", BindingFlags.NonPublic | BindingFlags.Instance);
            if (applyM != null)
            {
                applyM.Invoke(mood, new object[] { true, false });
            }
            else
            {
                mood.CurrentMood = settings;
            }
        }
        else
        {
            EnsureDirectionalLight();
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
        else
        {
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.54f, 0.64f, 0.74f, 1f);
        }

        BTUrpCameraBridge.InvalidateMoodCache();
        BTUrpLightBridge.SyncAllNow();
        // Publish mood EV & white balance globals so BTFinalCompositeFeature executes real retail exposure + ACES tonemapping!
        cam.allowHDR = true;
        float ev = (settings != null && settings.tonemapSettings.EV >= 1f)
            ? settings.tonemapSettings.EV
            : 15f;
        Shader.SetGlobalFloat("_EV", ev);
        Shader.SetGlobalVector("_WhiteBalance", Vector4.one);
        RenderSettings.ambientMode = AmbientMode.Skybox;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
        var skyMat = RenderSettings.skybox;
        if (skyMat != null) skyMat.EnableKeyword("_SUNDISK_NONE");
        DynamicGI.UpdateEnvironment();
        if (skyMat != null) skyMat.DisableKeyword("_SUNDISK_NONE");
        Debug.Log($"[ucu-capture] Applied mood={moodName} EV={ev} moodCtrl={(mood != null)} skyComp={(sky != null)} skybox={(RenderSettings.skybox != null ? RenderSettings.skybox.name : "null")}");
    }

    private static void EnsureDirectionalLight()
    {
        var lights = UnityEngine.Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude);
        foreach (var l in lights)
            if (l.type == LightType.Directional && l.enabled && l.intensity > 0.2f) return;
        var go = new GameObject("UCU_CaptureSun");
        var dl = go.AddComponent<Light>();
        dl.type = LightType.Directional;
        dl.color = new Color(1.0f, 0.96f, 0.90f);
        dl.intensity = 1.6f;
        dl.shadows = LightShadows.Soft;
        go.transform.rotation = Quaternion.Euler(42f, 135f, 0f);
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
        try
        {
            cam.Render();
            cam.Render();
        }
        finally
        {
            RenderPipelineManager.beginCameraRendering -= onBegin;
        }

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
        Debug.Log($"[ucu-capture] Wrote {pngPath} (magentaPx={mag})");
        return mag;
    }

    private static void ForceSubmitVisibleNodes(RenderTrees rtTrees, Camera cam)
    {
        var qtField = typeof(RenderTrees).GetField("_quadTree", BindingFlags.Instance | BindingFlags.NonPublic);
        object qt = qtField?.GetValue(rtTrees);
        if (qt == null) return;
        var cgField = typeof(QuadTree).GetField("treeCullingGroup", BindingFlags.Instance | BindingFlags.NonPublic);
        var cg = cgField?.GetValue(qt) as CullingGroup;
        if (cg != null)
        {
            var spheresField = typeof(QuadTree).GetField("cullingSpheres", BindingFlags.Instance | BindingFlags.NonPublic);
            var spheres = spheresField?.GetValue(qt) as BoundingSphere[];
            if (spheres != null)
            {
                for (int i = 0; i < spheres.Length; i++)
                    if (cg.IsVisible(i)) return;
            }
        }
        var nodesField = typeof(QuadTree).GetField("quadTreeNodes", BindingFlags.Instance | BindingFlags.NonPublic);
        var nodes = nodesField?.GetValue(qt) as System.Collections.IList;
        if (nodes == null) return;
        Plane[] planes = GeometryUtility.CalculateFrustumPlanes(cam);
        var proc = nodes.Count > 0 ? nodes[0].GetType().GetMethod("ProcessDrawCommands", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null;
        var boundsField = nodes.Count > 0 ? nodes[0].GetType().GetField("nodeBounds", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic) : null;
        if (proc == null || boundsField == null) return;
        for (int i = 0; i < nodes.Count; i++)
        {
            Bounds nb = (Bounds)boundsField.GetValue(nodes[i]);
            if (GeometryUtility.TestPlanesAABB(planes, nb))
                proc.Invoke(nodes[i], new object[] { planes, cam.transform.position, rtTrees.distanceRange, cam });
        }
    }
}
