// UCU-Environment: builds Wave 1 Forest Biome HD tree AssetBundles in Unity 7:
//   - ucu_env_lowlands     (12 prefabs: shortAlder A/B, shortYew A/B, tallElm A/B x Spring & Fall)
//   - ucu_env_tundra_polar (16 prefabs: Tundra Frozen 9 + Polar Frozen 7)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class Wave1BundleBuilder
{
    public const string LowlandsBundle = "ucu_env_lowlands";
    public const string TundraPolarBundle = "ucu_env_tundra_polar";
    private const string Dir = "Assets/_UCPScratch";
    private const int MaxTextureSize = 2048;

    private sealed class PrefabSpec
    {
        public readonly string Bundle;
        public readonly string PrefabName;
        public readonly string FbxName;
        public readonly string BarkKind;    // Lowland, Tundra, PolarSnowy, PolarBirch
        public readonly string AtlasName;   // lowland_spring, lowland_fall, tundra_frozen, polar_frozen, or null
        public readonly float[] LodHeights;

        public PrefabSpec(string bundle, string prefabName, string fbxBase, string barkKind, string atlasName, float[] lodHeights = null)
        {
            Bundle = bundle;
            PrefabName = prefabName;
            FbxName = $"ucuMdlTree_{fbxBase}.fbx";
            BarkKind = barkKind;
            AtlasName = atlasName;
            LodHeights = lodHeights ?? new[] { 0.22f, 0.08f, 0.008f };
        }
    }

    private static readonly PrefabSpec[] Specs =
    {
        // ---- Lowlands (12 prefabs) ----
        new PrefabSpec(LowlandsBundle, "ucuPrfTree_shortAlder_lowland_spring_shapeA", "shortAlder_lowland_shapeA", "Lowland", "lowland_spring"),
        new PrefabSpec(LowlandsBundle, "ucuPrfTree_shortAlder_lowland_spring_shapeB", "shortAlder_lowland_shapeB", "Lowland", "lowland_spring"),
        new PrefabSpec(LowlandsBundle, "ucuPrfTree_shortAlder_lowland_fall_shapeA",   "shortAlder_lowland_shapeA", "Lowland", "lowland_fall"),
        new PrefabSpec(LowlandsBundle, "ucuPrfTree_shortAlder_lowland_fall_shapeB",   "shortAlder_lowland_shapeB", "Lowland", "lowland_fall"),

        new PrefabSpec(LowlandsBundle, "ucuPrfTree_shortYew_lowland_spring_shapeA",   "shortYew_lowland_shapeA",   "Lowland", "lowland_spring"),
        new PrefabSpec(LowlandsBundle, "ucuPrfTree_shortYew_lowland_spring_shapeB",   "shortYew_lowland_shapeB",   "Lowland", "lowland_spring"),
        new PrefabSpec(LowlandsBundle, "ucuPrfTree_shortYew_lowland_fall_shapeA",     "shortYew_lowland_shapeA",   "Lowland", "lowland_fall"),
        new PrefabSpec(LowlandsBundle, "ucuPrfTree_shortYew_lowland_fall_shapeB",     "shortYew_lowland_shapeB",   "Lowland", "lowland_fall"),

        new PrefabSpec(LowlandsBundle, "ucuPrfTree_tallElm_lowland_spring_shapeA",    "tallElm_shapeA",            "Lowland", "lowland_spring"),
        new PrefabSpec(LowlandsBundle, "ucuPrfTree_tallElm_lowland_spring_shapeB",    "tallElm_lowland_shapeB",    "Lowland", "lowland_spring"),
        new PrefabSpec(LowlandsBundle, "ucuPrfTree_tallElm_lowland_fall_shapeA",      "tallElm_shapeA",            "Lowland", "lowland_fall"),
        new PrefabSpec(LowlandsBundle, "ucuPrfTree_tallElm_lowland_fall_shapeB",      "tallElm_lowland_shapeB",    "Lowland", "lowland_fall"),

        // ---- Tundra Frozen (9 prefabs) ----
        new PrefabSpec(TundraPolarBundle, "ucuPrfTree_shortAlder_tundra_frozen_shapeA", "shortAlder_tundra_shapeA", "Tundra", "tundra_frozen"),
        new PrefabSpec(TundraPolarBundle, "ucuPrfTree_shortAlder_tundra_frozen_shapeB", "shortAlder_tundra_shapeB", "Tundra", "tundra_frozen"),
        new PrefabSpec(TundraPolarBundle, "ucuPrfTree_tallElm_tundra_frozen_shapeA",    "tallElm_shapeA",           "Tundra", "tundra_frozen"),
        new PrefabSpec(TundraPolarBundle, "ucuPrfTree_tallElm_tundra_frozen_shapeB",    "tallElm_tundra_shapeB",    "Tundra", "tundra_frozen"),
        new PrefabSpec(TundraPolarBundle, "ucuPrfTree_snowPine_tundra_frozen_shapeA",   "snowPine_tundra_shapeA",   "Tundra", "tundra_frozen"),
        new PrefabSpec(TundraPolarBundle, "ucuPrfTree_snowPine_tundra_frozen_shapeB",   "snowPine_tundra_shapeB",   "Tundra", "tundra_frozen"),
        new PrefabSpec(TundraPolarBundle, "ucuPrfTree_snowPine_tundra_frozen_shapeC",   "snowPine_tundra_shapeC",   "Tundra", "tundra_frozen"),
        new PrefabSpec(TundraPolarBundle, "ucuPrfTree_deadWood_tundra_frozen_shapeA",   "deadWood_shared_shapeB",   "Tundra", null),
        new PrefabSpec(TundraPolarBundle, "ucuPrfTree_deadWood_tundra_frozen_shapeB",   "deadWood_tundra_shapeB",   "Tundra", "tundra_frozen"),

        // ---- Polar Frozen (7 prefabs) ----
        new PrefabSpec(TundraPolarBundle, "ucuPrfTree_birch_polar_frozen_shapeA",       "birch_polar_shapeA",       "PolarBirch", "polar_frozen"),
        new PrefabSpec(TundraPolarBundle, "ucuPrfTree_snowPine_polar_frozen_shapeA",    "snowPine_polar_shapeA",    "PolarSnowy", "polar_frozen"),
        new PrefabSpec(TundraPolarBundle, "ucuPrfTree_snowPine_polar_frozen_shapeB",    "snowPine_polar_shapeB",    "PolarSnowy", "polar_frozen"),
        new PrefabSpec(TundraPolarBundle, "ucuPrfTree_snowPine_polar_frozen_shapeC",    "snowPine_polar_shapeC",    "PolarSnowy", "polar_frozen"),
        new PrefabSpec(TundraPolarBundle, "ucuPrfTree_deadWood_polar_frozen_shapeA",    "deadWood_polar_shapeA",    "PolarSnowy", null),
        new PrefabSpec(TundraPolarBundle, "ucuPrfTree_deadWood_polar_frozen_shapeB",    "deadWood_shared_shapeB",   "PolarSnowy", null),
        new PrefabSpec(TundraPolarBundle, "ucuPrfTree_deadWood_polar_frozen_shapeC",    "deadWood_polar_shapeC",    "PolarSnowy", null),
    };

    private static string DefaultOutDir()
        => Path.Combine(Path.GetDirectoryName(Application.dataPath), "UCPOutput");

    public static void BuildBatch()
    {
        int code = 0;
        try
        {
            string outDir = DefaultOutDir();
            string report = Build(outDir);
            File.WriteAllText(Path.Combine(outDir, "wave1-bundle-build.txt"), report);
            Debug.Log("[ucu-env-w1] " + report);
        }
        catch (Exception ex)
        {
            Debug.LogError("[ucu-env-w1] Build failed: " + ex);
            code = 1;
        }
        EditorApplication.Exit(code);
    }

    public static void ProbeBatch()
    {
        int code = 0;
        try
        {
            string outDir = DefaultOutDir();
            string report = Probe(outDir);
            File.WriteAllText(Path.Combine(outDir, "wave1-bundle-probe.txt"), report);
            Debug.Log("[ucu-env-w1] " + report);
        }
        catch (Exception ex)
        {
            Debug.LogError("[ucu-env-w1] Probe failed: " + ex);
            code = 1;
        }
        EditorApplication.Exit(code);
    }

    public static string Build(string outDir)
    {
        var log = new StringBuilder();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

        ConfigureModels(log);
        ConfigureTextures(log);

        Shader vegShader = Shader.Find("BT_Vegetation");
        if (vegShader == null)
            throw new InvalidOperationException("Shader 'BT_Vegetation' not found.");

        var barkMats = new Dictionary<string, Material>();
        foreach (string bark in new[] { "Lowland", "Tundra", "PolarSnowy", "PolarBirch" })
            barkMats[bark] = MakeBarkMaterial(vegShader, bark);

        var folMats = new Dictionary<string, Material>();
        foreach (string atlas in new[] { "lowland_spring", "lowland_fall", "tundra_frozen", "polar_frozen" })
            folMats[atlas] = MakeFoliageMaterial(vegShader, atlas);

        var byBundle = new Dictionary<string, List<string>>
        {
            [LowlandsBundle] = new List<string>(),
            [TundraPolarBundle] = new List<string>(),
        };

        foreach (PrefabSpec spec in Specs)
        {
            Material bark = barkMats[spec.BarkKind];
            Material fol = spec.AtlasName != null ? folMats[spec.AtlasName] : null;
            string prefabPath = BuildTreePrefab(spec, bark, fol, log);
            byBundle[spec.Bundle].Add(prefabPath);
        }

        AssetDatabase.SaveAssets();
        Directory.CreateDirectory(outDir);

        var builds = new[]
        {
            new AssetBundleBuild { assetBundleName = LowlandsBundle, assetNames = byBundle[LowlandsBundle].ToArray() },
            new AssetBundleBuild { assetBundleName = TundraPolarBundle, assetNames = byBundle[TundraPolarBundle].ToArray() },
        };
        var manifest = BuildPipeline.BuildAssetBundles(
            outDir, builds, BuildAssetBundleOptions.None, BuildTarget.StandaloneWindows64);
        if (manifest == null)
            throw new InvalidOperationException("BuildAssetBundles returned null manifest.");

        foreach (string bname in new[] { LowlandsBundle, TundraPolarBundle })
        {
            string bpath = Path.Combine(outDir, bname);
            if (!File.Exists(bpath))
                throw new FileNotFoundException("Expected bundle not written.", bpath);
            log.AppendLine($"BUILT {bpath} ({new FileInfo(bpath).Length:N0} bytes, {byBundle[bname].Count} prefabs)");
        }
        return log.ToString();
    }

    private static void ConfigureModels(StringBuilder log)
    {
        var uniqueFbx = new HashSet<string>(Specs.Select(s => s.FbxName), StringComparer.OrdinalIgnoreCase);
        foreach (string fbx in uniqueFbx)
        {
            string fbxPath = $"{Dir}/{fbx}";
            var mi = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (mi == null)
                throw new FileNotFoundException($"Missing staged FBX: {fbxPath}");
            mi.animationType = ModelImporterAnimationType.None;
            mi.importAnimation = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.CalculateMikk;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.isReadable = true;
            mi.SaveAndReimport();
        }
        log.AppendLine($"Configured {uniqueFbx.Count} Wave 1 FBX ModelImporters.");
    }

    private static void ConfigureTextures(StringBuilder log)
    {
        int count = 0;
        foreach (string bark in new[] { "Lowland", "Tundra", "PolarSnowy", "PolarBirch" })
        {
            string p = $"ucuTxrTree_bark{bark}";
            ConfigureTex($"{Dir}/{p}_alb.png", false, true,  false, false);
            ConfigureTex($"{Dir}/{p}_nrm.png", true,  false, false, false);
            ConfigureTex($"{Dir}/{p}_mtl.png", false, false, true,  false);
            ConfigureTex($"{Dir}/{p}_amb.png", false, false, false, false);
            count += 4;
        }
        foreach (string atlas in new[] { "lowland_spring", "lowland_fall", "tundra_frozen", "polar_frozen" })
        {
            string p = $"ucuTxrTree_{atlas}";
            ConfigureTex($"{Dir}/{p}_alb.png", false, true,  true,  true);
            ConfigureTex($"{Dir}/{p}_nrm.png", true,  false, false, false);
            ConfigureTex($"{Dir}/{p}_mtl.png", false, false, true,  false);
            ConfigureTex($"{Dir}/{p}_amb.png", false, false, false, false);
            ConfigureTex($"{Dir}/{p}_trs.png", false, false, false, false);
            count += 5;
        }
        log.AppendLine($"Configured {count} Wave 1 2K textures.");
    }

    private static void ConfigureTex(string path, bool isNormal, bool isSrgb, bool hasAlpha, bool preserveCoverage)
    {
        var ti = AssetImporter.GetAtPath(path) as TextureImporter;
        if (ti == null)
            throw new FileNotFoundException($"Missing staged texture: {path}");
        ti.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        ti.sRGBTexture = isSrgb;
        ti.alphaSource = hasAlpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
        ti.mipmapEnabled = true;
        ti.mipMapsPreserveCoverage = preserveCoverage;
        ti.alphaTestReferenceValue = 0.40f;
        ti.maxTextureSize = MaxTextureSize;
        ti.textureCompression = TextureImporterCompression.Compressed;
        ti.wrapMode = preserveCoverage ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
        ti.anisoLevel = 4;
        ti.SaveAndReimport();
    }

    private static Texture2D LoadTex(string name)
    {
        string path = $"{Dir}/{name}.png";
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (tex == null) throw new FileNotFoundException($"Failed to load texture: {path}");
        return tex;
    }

    private static Material MakeBarkMaterial(Shader vegShader, string barkKind)
    {
        string prefix = $"ucuTxrTree_bark{barkKind}";
        var mat = new Material(vegShader)
        {
            name = $"ucuMatTree_bark{barkKind}",
            enableInstancing = true,
            renderQueue = 2000,
        };
        mat.SetOverrideTag("RenderType", "Opaque");
        mat.DisableKeyword("_ALPHATEST_ON");
        mat.EnableKeyword("_NORMALMAP");
        mat.EnableKeyword("_METALLICGLOSSMAP");
        mat.SetColor("_Color", Color.white);
        mat.SetTexture("_MainTex", LoadTex($"{prefix}_alb"));
        mat.SetTexture("_BumpMap", LoadTex($"{prefix}_nrm"));
        mat.SetTexture("_MetallicGlossMap", LoadTex($"{prefix}_mtl"));
        mat.SetTexture("_OcclusionMap", LoadTex($"{prefix}_amb"));
        mat.SetFloat("_BumpScale", 1.0f);
        mat.SetFloat("_OcclusionStrength", 0.45f);
        mat.SetFloat("_Cutoff", 0.0f);
        mat.SetFloat("_Glossiness", 0.2f);
        mat.SetFloat("_Metallic", 0.0f);
        mat.SetFloat("_Mode", 0f);
        mat.SetFloat("_ZWrite", 1f);
        ApplyWind(mat, isBark: true);
        return SaveMat(mat);
    }

    private static Material MakeFoliageMaterial(Shader vegShader, string atlas)
    {
        string prefix = $"ucuTxrTree_{atlas}";
        var mat = new Material(vegShader)
        {
            name = $"ucuMatTree_{atlas}",
            enableInstancing = true,
            renderQueue = 2450,
        };
        mat.SetOverrideTag("RenderType", "TransparentCutout");
        mat.EnableKeyword("_ALPHATEST_ON");
        mat.EnableKeyword("_NORMALMAP");
        mat.EnableKeyword("_METALLICGLOSSMAP");
        mat.SetColor("_Color", Color.white);
        mat.SetTexture("_MainTex", LoadTex($"{prefix}_alb"));
        mat.SetTexture("_BumpMap", LoadTex($"{prefix}_nrm"));
        mat.SetTexture("_MetallicGlossMap", LoadTex($"{prefix}_mtl"));
        mat.SetTexture("_OcclusionMap", LoadTex($"{prefix}_amb"));
        mat.SetTexture("_Transmission", LoadTex($"{prefix}_trs"));
        mat.SetFloat("_BumpScale", 0.85f);
        mat.SetFloat("_OcclusionStrength", 0.38f);
        mat.SetFloat("_Cutoff", atlas == "polar_frozen" ? 0.36f : 0.40f);
        mat.SetFloat("_Glossiness", 0.26f);
        mat.SetFloat("_Metallic", 0.0f);
        mat.SetFloat("_Mode", 1f);
        mat.SetFloat("_ZWrite", 1f);
        ApplyWind(mat, isBark: false);
        return SaveMat(mat);
    }

    private static void ApplyWind(Material mat, bool isBark)
    {
        mat.SetFloat("_TrunkStiffness", 0.72f);
        mat.SetFloat("_FrondStiffness", isBark ? 0.0f : 0.68f);
        mat.SetFloat("windSpeed", 1.0f);
        mat.SetFloat("_mainBendFalloff", 0.02f);
        mat.SetFloat("_mainBendSpeed", 0.25f);
        mat.SetFloat("_mainBendStrength", 0.22f);
        mat.SetFloat("_branchBendSize", 18.0f);
        mat.SetFloat("_branchBendSpeed", 0.14f);
        mat.SetFloat("_branchBendStrength", isBark ? 0.04f : 0.08f);
        mat.SetFloat("_branchBendVariation", 0.5f);
        mat.SetFloat("_edgeBendSize", 5.0f);
        mat.SetFloat("_edgeBendSpeed", 0.14f);
        mat.SetFloat("_edgeBendStrength", isBark ? 0.0f : 0.08f);
    }

    private static Material SaveMat(Material mat)
    {
        string path = $"{Dir}/{mat.name}.mat";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mat, path);
        return AssetDatabase.LoadAssetAtPath<Material>(path);
    }

    private static string BuildTreePrefab(PrefabSpec spec, Material barkMat, Material folMat, StringBuilder log)
    {
        string fbxPath = $"{Dir}/{spec.FbxName}";
        var meshesByLod = new Dictionary<int, Mesh>();
        foreach (Mesh m in AssetDatabase.LoadAllAssetsAtPath(fbxPath).OfType<Mesh>())
        {
            if (m.name.EndsWith("LOD0", StringComparison.OrdinalIgnoreCase)) meshesByLod[0] = m;
            else if (m.name.EndsWith("LOD1", StringComparison.OrdinalIgnoreCase)) meshesByLod[1] = m;
            else if (m.name.EndsWith("LOD2", StringComparison.OrdinalIgnoreCase)) meshesByLod[2] = m;
        }
        if (meshesByLod.Count != 3)
            throw new InvalidOperationException($"FBX {fbxPath} expected 3 LODs, found {meshesByLod.Count}.");

        var root = new GameObject(spec.PrefabName);
        var lg = root.AddComponent<LODGroup>();
        var lods = new LOD[3];
        for (int i = 0; i < 3; i++)
        {
            Mesh mesh = meshesByLod[i];
            var child = new GameObject($"{spec.PrefabName}_LOD{i}");
            child.transform.SetParent(root.transform, false);
            child.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = child.AddComponent<MeshRenderer>();
            if (mesh.subMeshCount >= 2 && folMat != null)
                mr.sharedMaterials = new[] { barkMat, folMat };
            else
                mr.sharedMaterials = new[] { barkMat };
            lods[i] = new LOD(spec.LodHeights[i], new Renderer[] { mr });
        }
        lg.SetLODs(lods);
        lg.RecalculateBounds();

        string prefabPath = $"{Dir}/{spec.PrefabName}.prefab";
        AssetDatabase.DeleteAsset(prefabPath);
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        UnityEngine.Object.DestroyImmediate(root);
        return prefabPath;
    }

    private static string Probe(string outDir)
    {
        var log = new StringBuilder();
        int totalVerified = 0;
        foreach (string bname in new[] { LowlandsBundle, TundraPolarBundle })
        {
            string bpath = Path.Combine(outDir, bname);
            var ab = AssetBundle.LoadFromFile(bpath);
            if (ab == null) throw new InvalidOperationException($"Failed to load {bpath}");
            try
            {
                var bspecs = Specs.Where(s => s.Bundle == bname).ToArray();
                int verified = 0;
                foreach (PrefabSpec spec in bspecs)
                {
                    var go = ab.LoadAsset<GameObject>(spec.PrefabName);
                    if (go == null) throw new InvalidOperationException($"Missing {spec.PrefabName} in {bname}");
                    var lg = go.GetComponent<LODGroup>();
                    if (lg == null || lg.lodCount != 3) throw new InvalidOperationException($"Invalid LODGroup on {spec.PrefabName}");
                    var lods = lg.GetLODs();
                    int expectedSubs = spec.AtlasName != null ? 2 : 1;
                    for (int l = 0; l < 3; l++)
                    {
                        var r = lods[l].renderers[0];
                        var mf = r.GetComponent<MeshFilter>();
                        if (mf.sharedMesh.subMeshCount != expectedSubs || r.sharedMaterials.Length != expectedSubs)
                            throw new InvalidOperationException($"{spec.PrefabName} LOD{l} submesh mismatch {mf.sharedMesh.subMeshCount}/{r.sharedMaterials.Length} vs {expectedSubs}");
                        if (r.sharedMaterials[0].IsKeywordEnabled("_ALPHATEST_ON"))
                            throw new InvalidOperationException($"{spec.PrefabName} LOD{l} bark has _ALPHATEST_ON");
                        if (expectedSubs == 2 && !r.sharedMaterials[1].IsKeywordEnabled("_ALPHATEST_ON"))
                            throw new InvalidOperationException($"{spec.PrefabName} LOD{l} foliage missing _ALPHATEST_ON");
                    }
                    verified++;
                }
                log.AppendLine($"PROBE PASS [{bname}]: {verified}/{bspecs.Length} prefabs verified.");
                totalVerified += verified;
            }
            finally { ab.Unload(true); }
        }
        log.AppendLine($"WAVE 1 PROBE PASS: {totalVerified}/{Specs.Length} total prefabs verified.");
        return log.ToString();
    }
}
