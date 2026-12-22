// UCU-Environment: builds the Highlands biome HD tree AssetBundle (ucu_env_highlands) in the UCU Unity 7 project.
//
// Inputs staged into Assets/_UCPScratch/:
//   - ucuMdlTree_*.fbx  (13 unique Highlands tree meshes, each containing LOD0 / LOD1 / LOD2)
//   - ucuTxrTree_*.png  (2K seamless bark PBR sets + 2K Spring/Fall conifer & deciduous foliage atlases)
// Output:
//   - <outDir>/ucu_env_highlands (copied into Official-Mods/UCU-Environment/bundle/)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class EnvironmentBundleBuilder
{
    public const string BundleName = "ucu_env_highlands";
    private const string Dir = "Assets/_UCPScratch";
    private const int MaxTextureSize = 2048;

    private sealed class TreeSpec
    {
        public readonly string Species;
        public readonly string Shape;
        public readonly string BarkKind;    // "Conifer" or "Deciduous"
        public readonly string AtlasKind;   // "conifer", "deciduous", or null (stump)
        public readonly float[] LodHeights;

        public TreeSpec(string species, string shape, string barkKind, string atlasKind, float[] lodHeights = null)
        {
            Species = species;
            Shape = shape;
            BarkKind = barkKind;
            AtlasKind = atlasKind;
            LodHeights = lodHeights ?? new[] { 0.22f, 0.08f, 0.008f };
        }

        public string FbxName => $"ucuMdlTree_{Species}_{Shape}.fbx";
        public string PrefabName(string season) => $"ucuPrfTree_{Species}_highland_{season}_{Shape}";
    }

    private static readonly TreeSpec[] Specs =
    {
        new TreeSpec("tallPine", "shapeA", "Conifer", "conifer"),
        new TreeSpec("tallPine", "shapeB", "Conifer", "conifer"),
        new TreeSpec("tallPine", "shapeC", "Conifer", "conifer"),
        new TreeSpec("tallPine", "shapeD", "Conifer", "conifer"),
        new TreeSpec("tallPine", "shapeE", "Conifer", "conifer"),
        new TreeSpec("tallPine", "shapeF", "Conifer", "conifer"),
        new TreeSpec("tallScotsPine", "shapeB", "ScotsPine", "conifer"),
        new TreeSpec("shortScotsPine", "shapeA", "ScotsPine", "conifer"),
        new TreeSpec("shortOak", "shapeA", "Deciduous", "deciduous"),
        new TreeSpec("shortOak", "shapeB", "Deciduous", "deciduous"),
        new TreeSpec("mountainAsh", "shapeB", "Deciduous", "deciduous"),
        new TreeSpec("tallFallenPine", "shapeA", "Conifer", "conifer", new[] { 0.18f, 0.06f, 0.005f }),
        new TreeSpec("tallPineStump", "shapeA", "Conifer", null, new[] { 0.15f, 0.05f, 0.005f }),
    };

    private static readonly string[] Seasons = { "spring", "fall" };

    [MenuItem("UCP/Build UCU-Environment Highlands Bundle")]
    private static void Menu() => Debug.Log(Build(DefaultOutDir()));

    private static string DefaultOutDir()
        => Path.Combine(Path.GetDirectoryName(Application.dataPath), "UCPOutput");

    public static void BuildBatch()
    {
        int code = 0;
        try
        {
            string outDir = DefaultOutDir();
            string report = Build(outDir);
            File.WriteAllText(Path.Combine(outDir, "highlands-bundle-build.txt"), report);
            Debug.Log("[ucu-env] " + report);
        }
        catch (Exception ex)
        {
            Debug.LogError("[ucu-env] Build failed: " + ex);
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
            string bundlePath = Path.Combine(outDir, BundleName);
            string report = Probe(bundlePath);
            File.WriteAllText(Path.Combine(outDir, "highlands-bundle-probe.txt"), report);
            Debug.Log("[ucu-env] " + report);
        }
        catch (Exception ex)
        {
            Debug.LogError("[ucu-env] Probe failed: " + ex);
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
            throw new InvalidOperationException("Shader 'BT_Vegetation' not found in project.");

        var barkMats = new Dictionary<string, Material>
        {
            ["Conifer"] = MakeBarkMaterial(vegShader, "Conifer"),
            ["ScotsPine"] = MakeBarkMaterial(vegShader, "ScotsPine"),
            ["Deciduous"] = MakeBarkMaterial(vegShader, "Deciduous"),
        };

        var foliageMats = new Dictionary<string, Material>();
        foreach (string atlas in new[] { "conifer", "deciduous" })
        {
            foreach (string season in Seasons)
            {
                string key = $"{atlas}_{season}";
                foliageMats[key] = MakeFoliageMaterial(vegShader, atlas, season);
            }
        }

        var prefabPaths = new List<string>();
        foreach (TreeSpec spec in Specs)
        {
            foreach (string season in Seasons)
            {
                Material bark = barkMats[spec.BarkKind];
                Material foliage = spec.AtlasKind != null ? foliageMats[$"{spec.AtlasKind}_{season}"] : null;
                string prefabPath = BuildTreePrefab(spec, season, bark, foliage, log);
                prefabPaths.Add(prefabPath);
            }
        }

        AssetDatabase.SaveAssets();
        Directory.CreateDirectory(outDir);

        var build = new AssetBundleBuild
        {
            assetBundleName = BundleName,
            assetNames = prefabPaths.ToArray(),
        };
        var manifest = BuildPipeline.BuildAssetBundles(
            outDir,
            new[] { build },
            BuildAssetBundleOptions.None,
            BuildTarget.StandaloneWindows64);

        if (manifest == null)
            throw new InvalidOperationException("BuildAssetBundles returned null manifest.");

        string bundlePath = Path.Combine(outDir, BundleName);
        if (!File.Exists(bundlePath))
            throw new FileNotFoundException("Expected AssetBundle not written.", bundlePath);

        long bytes = new FileInfo(bundlePath).Length;
        log.AppendLine($"BUILT {bundlePath} ({bytes:N0} bytes, {prefabPaths.Count} prefabs)");
        return log.ToString();
    }

    private static void ConfigureModels(StringBuilder log)
    {
        foreach (TreeSpec spec in Specs)
        {
            string fbxPath = $"{Dir}/{spec.FbxName}";
            var mi = AssetImporter.GetAtPath(fbxPath) as ModelImporter;
            if (mi == null)
                throw new FileNotFoundException($"Missing staged FBX: {fbxPath}");
            mi.animationType = ModelImporterAnimationType.None;
            mi.importAnimation = false;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importNormals = ModelImporterNormals.Import;      // Preserve Blender canopy-dome custom split normals!
            mi.importTangents = ModelImporterTangents.CalculateMikk;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.isReadable = true;                                // Required if QuadTreeData.GenerateCombinedMesh runs on small props
            mi.SaveAndReimport();
        }
        log.AppendLine($"Configured {Specs.Length} FBX ModelImporters (imported custom normals).");
    }

    private static void ConfigureTextures(StringBuilder log)
    {
        int count = 0;
        foreach (string bark in new[] { "Conifer", "ScotsPine", "Deciduous" })
        {
            string prefix = $"ucuTxrTree_bark{bark}";
            ConfigureTex($"{Dir}/{prefix}_alb.png", isNormal: false, isSrgb: true, hasAlpha: false, preserveCoverage: false);
            ConfigureTex($"{Dir}/{prefix}_nrm.png", isNormal: true,  isSrgb: false, hasAlpha: false, preserveCoverage: false);
            ConfigureTex($"{Dir}/{prefix}_mtl.png", isNormal: false, isSrgb: false, hasAlpha: true,  preserveCoverage: false);
            ConfigureTex($"{Dir}/{prefix}_amb.png", isNormal: false, isSrgb: false, hasAlpha: false, preserveCoverage: false);
            count += 4;
        }

        foreach (string atlas in new[] { "conifer", "deciduous" })
        {
            foreach (string season in Seasons)
            {
                string prefix = $"ucuTxrTree_{atlas}_highland_{season}";
                ConfigureTex($"{Dir}/{prefix}_alb.png", isNormal: false, isSrgb: true,  hasAlpha: true,  preserveCoverage: true);
                ConfigureTex($"{Dir}/{prefix}_nrm.png", isNormal: true,  isSrgb: false, hasAlpha: false, preserveCoverage: false);
                ConfigureTex($"{Dir}/{prefix}_mtl.png", isNormal: false, isSrgb: false, hasAlpha: true,  preserveCoverage: false);
                ConfigureTex($"{Dir}/{prefix}_amb.png", isNormal: false, isSrgb: false, hasAlpha: false, preserveCoverage: false);
                ConfigureTex($"{Dir}/{prefix}_trs.png", isNormal: false, isSrgb: false, hasAlpha: false, preserveCoverage: false);
                count += 5;
            }
        }
        log.AppendLine($"Configured {count} 2K textures (mipMapsPreserveCoverage enabled on foliage albedos).");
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
        ti.alphaTestReferenceValue = 0.42f;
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
        if (tex == null)
            throw new FileNotFoundException($"Failed to load texture asset: {path}");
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
        ApplyWindParams(mat, isBark: true);

        return SaveMaterialAsset(mat);
    }

    private static Material MakeFoliageMaterial(Shader vegShader, string atlasKind, string season)
    {
        string prefix = $"ucuTxrTree_{atlasKind}_highland_{season}";
        var mat = new Material(vegShader)
        {
            name = $"ucuMatTree_{atlasKind}_highland_{season}",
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
        mat.SetFloat("_Cutoff", 0.40f);
        mat.SetFloat("_Glossiness", 0.28f);
        mat.SetFloat("_Metallic", 0.0f);
        mat.SetFloat("_Mode", 1f);
        mat.SetFloat("_ZWrite", 1f);
        ApplyWindParams(mat, isBark: false);

        return SaveMaterialAsset(mat);
    }

    private static void ApplyWindParams(Material mat, bool isBark)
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

    private static Material SaveMaterialAsset(Material mat)
    {
        string path = $"{Dir}/{mat.name}.mat";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mat, path);
        return AssetDatabase.LoadAssetAtPath<Material>(path);
    }

    private static string BuildTreePrefab(TreeSpec spec, string season, Material barkMat, Material foliageMat, StringBuilder log)
    {
        string fbxPath = $"{Dir}/{spec.FbxName}";
        UnityEngine.Object[] subAssets = AssetDatabase.LoadAllAssetsAtPath(fbxPath);
        var meshesByLod = new Dictionary<int, Mesh>();
        var foundNames = new List<string>();
        foreach (Mesh m in subAssets.OfType<Mesh>())
        {
            foundNames.Add(m.name);
            if (m.name.EndsWith("LOD0", StringComparison.OrdinalIgnoreCase)) meshesByLod[0] = m;
            else if (m.name.EndsWith("LOD1", StringComparison.OrdinalIgnoreCase)) meshesByLod[1] = m;
            else if (m.name.EndsWith("LOD2", StringComparison.OrdinalIgnoreCase)) meshesByLod[2] = m;
        }
        if (meshesByLod.Count != 3)
            throw new InvalidOperationException($"FBX {fbxPath} expected 3 LOD meshes (LOD0..2), found {meshesByLod.Count}: [{string.Join(", ", foundNames)}].");

        string prefabName = spec.PrefabName(season);
        var root = new GameObject(prefabName);
        var lodGroup = root.AddComponent<LODGroup>();
        var lods = new LOD[3];

        for (int i = 0; i < 3; i++)
        {
            Mesh mesh = meshesByLod[i];
            var child = new GameObject($"{prefabName}_LOD{i}");
            child.transform.SetParent(root.transform, false);
            var mf = child.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = child.AddComponent<MeshRenderer>();
            if (mesh.subMeshCount >= 2 && foliageMat != null)
                mr.sharedMaterials = new[] { barkMat, foliageMat };
            else
                mr.sharedMaterials = new[] { barkMat };
            lods[i] = new LOD(spec.LodHeights[i], new Renderer[] { mr });
        }

        lodGroup.SetLODs(lods);
        lodGroup.RecalculateBounds();

        string prefabPath = $"{Dir}/{prefabName}.prefab";
        AssetDatabase.DeleteAsset(prefabPath);
        PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
        UnityEngine.Object.DestroyImmediate(root);

        Bounds b0 = meshesByLod[0].bounds;
        if (season == "spring")
        {
            log.AppendLine(
                $"  {spec.Species}_{spec.Shape}: sub={meshesByLod[0].subMeshCount} " +
                $"LOD0={meshesByLod[0].triangles.Length / 3} LOD1={meshesByLod[1].triangles.Length / 3} LOD2={meshesByLod[2].triangles.Length / 3} " +
                $"bounds=({b0.size.x:F2}, {b0.size.y:F2}, {b0.size.z:F2}) minY={b0.min.y:F2}");
        }
        return prefabPath;
    }

    private static string Probe(string bundlePath)
    {
        var log = new StringBuilder();
        var ab = AssetBundle.LoadFromFile(bundlePath);
        if (ab == null)
            throw new InvalidOperationException($"AssetBundle.LoadFromFile returned null for {bundlePath}");
        try
        {
            string[] names = ab.GetAllAssetNames();
            log.AppendLine($"PROBE {bundlePath}: {names.Length} assets");
            int verified = 0;
            foreach (TreeSpec spec in Specs)
            {
                foreach (string season in Seasons)
                {
                    string pname = spec.PrefabName(season);
                    var go = ab.LoadAsset<GameObject>(pname);
                    if (go == null)
                        throw new InvalidOperationException($"Missing prefab {pname} in bundle.");
                    var lg = go.GetComponent<LODGroup>();
                    if (lg == null || lg.lodCount != 3)
                        throw new InvalidOperationException($"Prefab {pname} invalid LODGroup (count={lg?.lodCount}).");
                    LOD[] lods = lg.GetLODs();
                    for (int l = 0; l < 3; l++)
                    {
                        var r = lods[l].renderers[0];
                        var mf = r.GetComponent<MeshFilter>();
                        if (mf == null || mf.sharedMesh == null)
                            throw new InvalidOperationException($"Prefab {pname} LOD{l} missing mesh.");
                        int expectedSubs = spec.AtlasKind != null ? 2 : 1;
                        if (mf.sharedMesh.subMeshCount != expectedSubs || r.sharedMaterials.Length != expectedSubs)
                            throw new InvalidOperationException(
                                $"Prefab {pname} LOD{l} expected {expectedSubs} submeshes/mats, got {mf.sharedMesh.subMeshCount}/{r.sharedMaterials.Length}.");
                        if (r.sharedMaterials[0].IsKeywordEnabled("_ALPHATEST_ON"))
                            throw new InvalidOperationException($"Prefab {pname} LOD{l} bark submesh 0 unexpectedly has _ALPHATEST_ON.");
                        if (expectedSubs == 2 && !r.sharedMaterials[1].IsKeywordEnabled("_ALPHATEST_ON"))
                            throw new InvalidOperationException($"Prefab {pname} LOD{l} foliage submesh 1 missing _ALPHATEST_ON.");
                    }
                    verified++;
                }
            }
            log.AppendLine($"PROBE PASS: {verified}/{Specs.Length * Seasons.Length} prefabs verified (LOD0-2, submesh counts, opaque bark + cutout foliage).");
            return log.ToString();
        }
        finally
        {
            ab.Unload(true);
        }
    }
}
