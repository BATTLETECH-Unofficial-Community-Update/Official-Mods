// Headless Unity 7 Editor AssetBundle builder for UCU-Environment Wave 2 Biomes:
//   - ucu_env_jungle   (4 prefabs: shortficus A, tallficus A, shortPalm A, tallPalm B)
//   - ucu_env_desert   (10 prefabs: bluePaloVerde A-C, ironWood A-C, utahJuniper A-D)
//   - ucu_env_badlands (6 prefabs: largeDead A-B, smallDead A-D)
// Staged into <UnityProject>/Assets/_UCPScratch/Editor/ by build-wave2-bundles.ps1 and cleaned up afterwards.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class Wave2BundleBuilder
{
    private const string Dir = "Assets/_UCPScratch";
    private const string JungleBundle = "ucu_env_jungle";
    private const string DesertBundle = "ucu_env_desert";
    private const string BadlandsBundle = "ucu_env_badlands";
    private static readonly string[] AllBundles = { JungleBundle, DesertBundle, BadlandsBundle };

    private sealed class PrefabSpec
    {
        public readonly string Bundle;
        public readonly string PrefabName;
        public readonly string FbxName;
        public readonly string BarkKind;
        public readonly string AtlasName; // null for 1-submesh pure 3D deadwood

        public PrefabSpec(string bundle, string prefabName, string fbxName, string barkKind, string atlasName)
        {
            Bundle = bundle;
            PrefabName = prefabName;
            FbxName = fbxName;
            BarkKind = barkKind;
            AtlasName = atlasName;
        }
    }

    private static readonly PrefabSpec[] Specs =
    {
        // ---- Jungle Tropical (4 prefabs -> ucu_env_jungle) ----
        new PrefabSpec(JungleBundle, "ucuPrfTree_shortficus_jungle_tropical_shapeA", "ucuMdlTree_shortficus_jungle_shapeA.fbx", "JungleFicus", "jungle_tropical"),
        new PrefabSpec(JungleBundle, "ucuPrfTree_tallficus_jungle_tropical_shapeA",  "ucuMdlTree_tallficus_jungle_shapeA.fbx",  "JungleFicus", "jungle_tropical"),
        new PrefabSpec(JungleBundle, "ucuPrfTree_shortPalm_jungle_tropical_shapeA",  "ucuMdlTree_shortPalm_jungle_shapeA.fbx",  "JunglePalm",  "jungle_tropical"),
        new PrefabSpec(JungleBundle, "ucuPrfTree_tallPalm_jungle_tropical_shapeB",   "ucuMdlTree_tallPalm_jungle_shapeB.fbx",   "JunglePalm",  "jungle_tropical"),

        // ---- Desert Parched (10 prefabs -> ucu_env_desert) ----
        new PrefabSpec(DesertBundle, "ucuPrfTree_bluePaloVerde_desert_parched_shapeA", "ucuMdlTree_bluePaloVerde_desert_shapeA.fbx", "DesertPaloVerde", "desert_parched"),
        new PrefabSpec(DesertBundle, "ucuPrfTree_bluePaloVerde_desert_parched_shapeB", "ucuMdlTree_bluePaloVerde_desert_shapeB.fbx", "DesertPaloVerde", "desert_parched"),
        new PrefabSpec(DesertBundle, "ucuPrfTree_bluePaloVerde_desert_parched_shapeC", "ucuMdlTree_bluePaloVerde_desert_shapeC.fbx", "DesertPaloVerde", "desert_parched"),
        new PrefabSpec(DesertBundle, "ucuPrfTree_ironWood_desert_parched_shapeA",      "ucuMdlTree_ironWood_desert_shapeA.fbx",      "DesertFurrow",    null),
        new PrefabSpec(DesertBundle, "ucuPrfTree_ironWood_desert_parched_shapeB",      "ucuMdlTree_ironWood_desert_shapeB.fbx",      "DesertFurrow",    null),
        new PrefabSpec(DesertBundle, "ucuPrfTree_ironWood_desert_parched_shapeC",      "ucuMdlTree_ironWood_desert_shapeC.fbx",      "DesertFurrow",    null),
        new PrefabSpec(DesertBundle, "ucuPrfTree_utahJuniper_desert_parched_shapeA",   "ucuMdlTree_utahJuniper_desert_shapeA.fbx",   "DesertSmooth",    "desert_parched"),
        new PrefabSpec(DesertBundle, "ucuPrfTree_utahJuniper_desert_parched_shapeB",   "ucuMdlTree_utahJuniper_desert_shapeB.fbx",   "DesertSmooth",    "desert_parched"),
        new PrefabSpec(DesertBundle, "ucuPrfTree_utahJuniper_desert_parched_shapeC",   "ucuMdlTree_utahJuniper_desert_shapeC.fbx",   "DesertSmooth",    "desert_parched"),
        new PrefabSpec(DesertBundle, "ucuPrfTree_utahJuniper_desert_parched_shapeD",   "ucuMdlTree_utahJuniper_desert_shapeD.fbx",   "DesertSmooth",    "desert_parched"),

        // ---- Badlands Parched (6 prefabs -> ucu_env_badlands) ----
        new PrefabSpec(BadlandsBundle, "ucuPrfTree_largeDead_badlands_parched_shapeA", "ucuMdlTree_largeDead_badlands_shapeA.fbx", "BadlandsPale", null),
        new PrefabSpec(BadlandsBundle, "ucuPrfTree_largeDead_badlands_parched_shapeB", "ucuMdlTree_largeDead_badlands_shapeB.fbx", "BadlandsPale", null),
        new PrefabSpec(BadlandsBundle, "ucuPrfTree_smallDead_badlands_parched_shapeA", "ucuMdlTree_smallDead_badlands_shapeA.fbx", "BadlandsDark", null),
        new PrefabSpec(BadlandsBundle, "ucuPrfTree_smallDead_badlands_parched_shapeB", "ucuMdlTree_smallDead_badlands_shapeB.fbx", "BadlandsDark", null),
        new PrefabSpec(BadlandsBundle, "ucuPrfTree_smallDead_badlands_parched_shapeC", "ucuMdlTree_smallDead_badlands_shapeC.fbx", "BadlandsDark", "badlands_parched"),
        new PrefabSpec(BadlandsBundle, "ucuPrfTree_smallDead_badlands_parched_shapeD", "ucuMdlTree_smallDead_badlands_shapeD.fbx", "BadlandsDark", "badlands_parched"),
    };

    private static readonly string[] BarkKinds =
    {
        "JungleFicus", "JunglePalm", "DesertPaloVerde", "DesertSmooth", "DesertFurrow", "BadlandsDark", "BadlandsPale"
    };

    private static readonly (string Name, float Cutoff)[] Atlases =
    {
        ("jungle_tropical", 0.40f),
        ("desert_parched", 0.46f),
        ("badlands_parched", 0.46f),
    };

    public static void BuildBatch()
    {
        int code = 0;
        try
        {
            string outDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "UCPOutput");
            string log = Build(outDir);
            Debug.Log("[ucu-env-w2] " + log);
        }
        catch (Exception ex)
        {
            Debug.LogError("[ucu-env-w2] Build failed: " + ex);
            code = 1;
        }
        EditorApplication.Exit(code);
    }

    public static void ProbeBatch()
    {
        int code = 0;
        try
        {
            string outDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "UCPOutput");
            string report = Probe(outDir);
            File.WriteAllText(Path.Combine(outDir, "wave2-bundle-probe.txt"), report);
            Debug.Log("[ucu-env-w2] " + report);
        }
        catch (Exception ex)
        {
            Debug.LogError("[ucu-env-w2] Probe failed: " + ex);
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
        foreach (string bark in BarkKinds)
            barkMats[bark] = MakeBarkMaterial(vegShader, bark);

        var folMats = new Dictionary<string, Material>();
        foreach (var (atlas, cutoff) in Atlases)
            folMats[atlas] = MakeFoliageMaterial(vegShader, atlas, cutoff);

        var byBundle = new Dictionary<string, List<string>>();
        foreach (string bname in AllBundles)
            byBundle[bname] = new List<string>();

        foreach (PrefabSpec spec in Specs)
        {
            Material bark = barkMats[spec.BarkKind];
            Material fol = spec.AtlasName != null ? folMats[spec.AtlasName] : null;
            string prefabPath = BuildTreePrefab(spec, bark, fol, log);
            byBundle[spec.Bundle].Add(prefabPath);
        }

        AssetDatabase.SaveAssets();
        Directory.CreateDirectory(outDir);

        var builds = AllBundles
            .Select(bname => new AssetBundleBuild { assetBundleName = bname, assetNames = byBundle[bname].ToArray() })
            .ToArray();
        var manifest = BuildPipeline.BuildAssetBundles(
            outDir, builds, BuildAssetBundleOptions.None, BuildTarget.StandaloneWindows64);
        if (manifest == null)
            throw new InvalidOperationException("BuildAssetBundles returned null manifest.");

        foreach (string bname in AllBundles)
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
        log.AppendLine($"Configured {uniqueFbx.Count} Wave 2 FBX ModelImporters.");
    }

    private static void ConfigureTextures(StringBuilder log)
    {
        int count = 0;
        foreach (string bark in BarkKinds)
        {
            ConfigureTex($"{Dir}/ucuTxrTree_bark{bark}_alb.png", isNormal: false, sRGB: true,  clamp: false, hasAlpha: false, alphaIsTransparency: false);
            ConfigureTex($"{Dir}/ucuTxrTree_bark{bark}_nrm.png", isNormal: true,  sRGB: false, clamp: false, hasAlpha: false, alphaIsTransparency: false);
            ConfigureTex($"{Dir}/ucuTxrTree_bark{bark}_mtl.png", isNormal: false, sRGB: false, clamp: false, hasAlpha: true,  alphaIsTransparency: false);
            ConfigureTex($"{Dir}/ucuTxrTree_bark{bark}_amb.png", isNormal: false, sRGB: false, clamp: false, hasAlpha: false, alphaIsTransparency: false);
            count += 4;
        }
        foreach (var (atlas, cutoff) in Atlases)
        {
            ConfigureTex($"{Dir}/ucuTxrTree_{atlas}_alb.png", isNormal: false, sRGB: true,  clamp: true, hasAlpha: true,  alphaIsTransparency: true,  alphaCutoff: cutoff);
            ConfigureTex($"{Dir}/ucuTxrTree_{atlas}_nrm.png", isNormal: true,  sRGB: false, clamp: true, hasAlpha: false, alphaIsTransparency: false);
            ConfigureTex($"{Dir}/ucuTxrTree_{atlas}_mtl.png", isNormal: false, sRGB: false, clamp: true, hasAlpha: true,  alphaIsTransparency: false);
            ConfigureTex($"{Dir}/ucuTxrTree_{atlas}_amb.png", isNormal: false, sRGB: false, clamp: true, hasAlpha: false, alphaIsTransparency: false);
            ConfigureTex($"{Dir}/ucuTxrTree_{atlas}_trs.png", isNormal: false, sRGB: false, clamp: true, hasAlpha: false, alphaIsTransparency: false);
            count += 5;
        }
        log.AppendLine($"Configured {count} Wave 2 2K texture importers.");
    }

    private static void ConfigureTex(string assetPath, bool isNormal, bool sRGB, bool clamp, bool hasAlpha, bool alphaIsTransparency, float alphaCutoff = 0.45f)
    {
        var ti = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (ti == null)
            throw new FileNotFoundException($"Missing staged texture: {assetPath}");
        ti.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        ti.sRGBTexture = sRGB;
        ti.alphaSource = hasAlpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
        ti.alphaIsTransparency = alphaIsTransparency;
        ti.mipMapsPreserveCoverage = alphaIsTransparency;
        ti.alphaTestReferenceValue = alphaCutoff;
        ti.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
        ti.filterMode = FilterMode.Trilinear;
        ti.anisoLevel = 8;
        ti.maxTextureSize = 2048;
        ti.textureCompression = TextureImporterCompression.CompressedHQ;
        ti.SaveAndReimport();
    }

    private static Material MakeBarkMaterial(Shader shader, string barkKind)
    {
        string matPath = $"{Dir}/ucuMatTree_bark{barkKind}.mat";
        var mat = new Material(shader) { name = $"ucuMatTree_bark{barkKind}" };
        mat.SetTexture("_MainTex", LoadTex($"{Dir}/ucuTxrTree_bark{barkKind}_alb.png"));
        mat.SetTexture("_BumpMap", LoadTex($"{Dir}/ucuTxrTree_bark{barkKind}_nrm.png"));
        mat.SetTexture("_MetallicGlossMap", LoadTex($"{Dir}/ucuTxrTree_bark{barkKind}_mtl.png"));
        mat.SetTexture("_OcclusionMap", LoadTex($"{Dir}/ucuTxrTree_bark{barkKind}_amb.png"));
        mat.SetColor("_Color", Color.white);
        mat.SetFloat("_Cutoff", 0.5f);
        mat.SetFloat("_BumpScale", 1.0f);
        mat.SetFloat("_Glossiness", 0.20f);
        mat.SetFloat("_Metallic", 0.0f);
        mat.SetFloat("_OcclusionStrength", 1.0f);
        mat.SetFloat("_Mode", 0f);
        mat.SetFloat("_ZWrite", 1f);
        mat.SetFloat("_MatID", 1f);
        mat.SetFloat("_StippleAlpha", 1f);
        ApplyWind(mat, isBark: true);

        mat.DisableKeyword("_ALPHATEST_ON");
        mat.EnableKeyword("_NORMALMAP");
        mat.EnableKeyword("_METALLICGLOSSMAP");
        mat.SetOverrideTag("RenderType", "Opaque");
        mat.renderQueue = 2000;
        mat.enableInstancing = true;

        AssetDatabase.DeleteAsset(matPath);
        AssetDatabase.CreateAsset(mat, matPath);
        return AssetDatabase.LoadAssetAtPath<Material>(matPath);
    }

    private static Material MakeFoliageMaterial(Shader shader, string atlasName, float cutoff)
    {
        string matPath = $"{Dir}/ucuMatTree_{atlasName}.mat";
        var mat = new Material(shader) { name = $"ucuMatTree_{atlasName}" };
        mat.SetTexture("_MainTex", LoadTex($"{Dir}/ucuTxrTree_{atlasName}_alb.png"));
        mat.SetTexture("_BumpMap", LoadTex($"{Dir}/ucuTxrTree_{atlasName}_nrm.png"));
        mat.SetTexture("_MetallicGlossMap", LoadTex($"{Dir}/ucuTxrTree_{atlasName}_mtl.png"));
        mat.SetTexture("_OcclusionMap", LoadTex($"{Dir}/ucuTxrTree_{atlasName}_amb.png"));
        mat.SetTexture("_Transmission", LoadTex($"{Dir}/ucuTxrTree_{atlasName}_trs.png"));
        mat.SetColor("_Color", Color.white);
        mat.SetFloat("_Cutoff", cutoff);
        mat.SetFloat("_BumpScale", 0.90f);
        mat.SetFloat("_Glossiness", 0.28f);
        mat.SetFloat("_Metallic", 0.0f);
        mat.SetFloat("_OcclusionStrength", 0.65f);
        mat.SetFloat("_Mode", 1f);
        mat.SetFloat("_ZWrite", 1f);
        mat.SetFloat("_MatID", 1f);
        mat.SetFloat("_StippleAlpha", 1f);
        ApplyWind(mat, isBark: false);

        mat.EnableKeyword("_ALPHATEST_ON");
        mat.EnableKeyword("_NORMALMAP");
        mat.EnableKeyword("_METALLICGLOSSMAP");
        mat.SetOverrideTag("RenderType", "TransparentCutout");
        mat.renderQueue = 2450;
        mat.enableInstancing = true;

        AssetDatabase.DeleteAsset(matPath);
        AssetDatabase.CreateAsset(mat, matPath);
        return AssetDatabase.LoadAssetAtPath<Material>(matPath);
    }

    private static void ApplyWind(Material mat, bool isBark)
    {
        // Identical _TrunkStiffness on bark & foliage prevents canopy shear in wind;
        // explicit _FrondStiffness matches Highlands & Wave 1 wind response.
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

    private static Texture2D LoadTex(string path)
    {
        var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        if (tex == null)
            throw new FileNotFoundException($"Texture failed to load: {path}");
        return tex;
    }

    private static string BuildTreePrefab(PrefabSpec spec, Material barkMat, Material foliageMat, StringBuilder log)
    {
        string fbxPath = $"{Dir}/{spec.FbxName}";
        UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
        var meshesByLod = new Mesh[3];
        foreach (UnityEngine.Object obj in subAssets)
        {
            if (obj is Mesh m)
            {
                if (m.name.EndsWith("LOD0", StringComparison.OrdinalIgnoreCase)) meshesByLod[0] = m;
                else if (m.name.EndsWith("LOD1", StringComparison.OrdinalIgnoreCase)) meshesByLod[1] = m;
                else if (m.name.EndsWith("LOD2", StringComparison.OrdinalIgnoreCase)) meshesByLod[2] = m;
            }
        }
        if (meshesByLod[0] == null || meshesByLod[1] == null || meshesByLod[2] == null)
            throw new InvalidOperationException($"Missing LOD0/1/2 meshes in {fbxPath}.");

        var root = new GameObject(spec.PrefabName);
        var lg = root.AddComponent<LODGroup>();
        var lods = new LOD[3];
        float[] thresholds = { 0.14f, 0.045f, 0.008f };

        for (int i = 0; i < 3; i++)
        {
            var child = new GameObject($"{spec.PrefabName}_LOD{i}");
            child.transform.SetParent(root.transform, false);
            var mf = child.AddComponent<MeshFilter>();
            mf.sharedMesh = meshesByLod[i];
            var mr = child.AddComponent<MeshRenderer>();
            mr.sharedMaterials = meshesByLod[i].subMeshCount >= 2 && foliageMat != null
                ? new[] { barkMat, foliageMat }
                : new[] { barkMat };
            lods[i] = new LOD(thresholds[i], new Renderer[] { mr });
        }
        lg.SetLODs(lods);
        lg.RecalculateBounds();

        string prefabPath = $"{Dir}/{spec.PrefabName}.prefab";
        AssetDatabase.DeleteAsset(prefabPath);
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        UnityEngine.Object.DestroyImmediate(root);
        return prefabPath;
    }

    public static string Probe(string outDir)
    {
        var sb = new StringBuilder();
        int totalOk = 0;
        foreach (string bname in AllBundles)
        {
            string bpath = Path.Combine(outDir, bname);
            var expected = Specs.Where(s => s.Bundle == bname).ToArray();
            var ab = AssetBundle.LoadFromFile(bpath);
            if (ab == null)
                throw new InvalidOperationException($"AssetBundle.LoadFromFile returned null for {bpath}");
            try
            {
                int ok = 0;
                foreach (PrefabSpec spec in expected)
                {
                    var go = ab.LoadAsset<GameObject>(spec.PrefabName);
                    if (go == null)
                        throw new InvalidOperationException($"Missing prefab {spec.PrefabName} in {bname}");
                    var lg = go.GetComponent<LODGroup>();
                    if (lg == null || lg.lodCount != 3)
                        throw new InvalidOperationException($"Invalid LODGroup on {spec.PrefabName}");
                    LOD[] lods = lg.GetLODs();
                    for (int l = 0; l < 3; l++)
                    {
                        var mr = lods[l].renderers[0] as MeshRenderer;
                        var mf = mr.GetComponent<MeshFilter>();
                        if (mf == null || mf.sharedMesh == null || mf.sharedMesh.vertexCount == 0)
                            throw new InvalidOperationException($"Empty mesh on {spec.PrefabName} LOD{l}");
                        int expectedSubs = spec.AtlasName != null ? 2 : 1;
                        if (mf.sharedMesh.subMeshCount != expectedSubs)
                            throw new InvalidOperationException($"{spec.PrefabName} LOD{l} expected {expectedSubs} submeshes, got {mf.sharedMesh.subMeshCount}");
                        if (mr.sharedMaterials.Length != expectedSubs)
                            throw new InvalidOperationException($"{spec.PrefabName} LOD{l} material count mismatch");
                        if (mr.sharedMaterials[0].IsKeywordEnabled("_ALPHATEST_ON"))
                            throw new InvalidOperationException($"{spec.PrefabName} LOD{l} bark material has _ALPHATEST_ON enabled!");
                        if (expectedSubs == 2 && !mr.sharedMaterials[1].IsKeywordEnabled("_ALPHATEST_ON"))
                            throw new InvalidOperationException($"{spec.PrefabName} LOD{l} foliage material missing _ALPHATEST_ON!");
                    }
                    ok++;
                    totalOk++;
                }
                sb.AppendLine($"PROBE PASS [{bname}]: {ok}/{expected.Length} prefabs verified.");
            }
            finally
            {
                ab.Unload(true);
            }
        }
        sb.AppendLine($"WAVE 2 PROBE PASS: {totalOk}/{Specs.Length} total prefabs verified.");
        return sb.ToString();
    }
}
