using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEditor.XR.Management;
using UnityEditor.XR.Management.Metadata;
using UnityEditor.XR.OpenXR.Features;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Management;
using UnityEngine.XR.OpenXR;

namespace QuestChess.EditorTools
{
    /// <summary>Recreates everything that is derived: import settings, materials, the scene and the builds. Menu: Quest Chess.</summary>
    public static class ProjectBuilder
    {
        const string Mats = "Assets/Materials", Gen = "Assets/Settings", ScenePath = "Assets/Scenes/Main.unity";
        static readonly string[] PieceNames = { "Pawn", "Knight", "Bishop", "Rook", "Queen", "King" };
        static readonly List<Material> made = new List<Material>();

        [MenuItem("Quest Chess/Rebuild project")]
        public static void Setup()
        {
            foreach (string d in new[] { Mats, Gen, "Assets/Scenes" }) Directory.CreateDirectory(d);
            ImportText();
            ImportSettings();
            Pipeline();
            Player();
            Xr();
            Scene();
            AssetDatabase.SaveAssets();
            Debug.Log("QUESTCHESS setup complete");
        }

        static void ImportText()
        {
            if (Directory.Exists("Assets/TextMesh Pro")) return;
            string p = Path.GetFullPath("Packages/com.unity.ugui/Package Resources/TMP Essential Resources.unitypackage");
            MethodInfo m = typeof(AssetDatabase).GetMethod("ImportPackageImmediately", BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Public, null, new[] { typeof(string) }, null);
            if (m == null) throw new Exception("Cannot import the text package automatically. Use Window > TextMeshPro > Import TMP Essential Resources.");
            m.Invoke(null, new object[] { p });
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        }

        static void ImportSettings()
        {
            AssetDatabase.StartAssetEditing();
            try
            {
                foreach (string g in AssetDatabase.FindAssets("t:Model", new[] { "Assets/Models" }))
                {
                    var mi = (ModelImporter)AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(g));
                    mi.animationType = ModelImporterAnimationType.None; mi.importAnimation = false; mi.importCameras = false; mi.importLights = false; mi.importBlendShapes = false;
                    mi.isReadable = false; bool shards = mi.assetPath.Contains("_Shards");
                    mi.importNormals = shards ? ModelImporterNormals.Calculate : ModelImporterNormals.Import; if (shards) mi.normalSmoothingAngle = 48; mi.importTangents = ModelImporterTangents.CalculateMikk;
                    mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
                    mi.meshCompression = ModelImporterMeshCompression.Off; mi.optimizeMeshPolygons = mi.optimizeMeshVertices = true;
                    if (AssetDatabase.WriteImportSettingsIfDirty(mi.assetPath)) mi.SaveAndReimport();
                }
                foreach (string g in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Textures" }))
                {
                    string p = AssetDatabase.GUIDToAssetPath(g);
                    var ti = (TextureImporter)AssetImporter.GetAtPath(p);
                    bool n = p.Contains("_nor_");
                    ti.textureType = n ? TextureImporterType.NormalMap : TextureImporterType.Default;
                    ti.wrapMode = p.Contains("Thumbs") ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                    ti.maxTextureSize = p.Contains("Thumbs") ? 512 : 1024; ti.anisoLevel = 4; ti.mipmapEnabled = true;
                    if (AssetDatabase.WriteImportSettingsIfDirty(p)) ti.SaveAndReimport();
                }
            }
            finally { AssetDatabase.StopAssetEditing(); }
        }

        static void Pipeline()
        {
            string rp = Gen + "/Renderer.asset", ap = Gen + "/Pipeline.asset";
            var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rp);
            if (!data) { data = ScriptableObject.CreateInstance<UniversalRendererData>(); AssetDatabase.CreateAsset(data, rp); }
            var asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(ap);
            if (!asset) { asset = UniversalRenderPipelineAsset.Create(data); AssetDatabase.CreateAsset(asset, ap); }
            asset.supportsHDR = false; asset.msaaSampleCount = 4; asset.supportsCameraOpaqueTexture = false; asset.supportsCameraDepthTexture = false;
            asset.shadowDistance = 13; asset.shadowCascadeCount = 1; asset.renderScale = 1; asset.useSRPBatcher = true;
            var so = new SerializedObject(asset);
            Set(so, "m_MainLightShadowmapResolution", 2048); Set(so, "m_AdditionalLightsRenderingMode", 0); Set(so, "m_SoftShadowsSupported", 1);
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
            GraphicsSettings.defaultRenderPipeline = asset;
            for (int i = 0; i < QualitySettings.names.Length; i++) { QualitySettings.SetQualityLevel(i, false); QualitySettings.renderPipeline = asset; QualitySettings.vSyncCount = 0; QualitySettings.lodBias = 1.6f; }
        }

        static void Set(SerializedObject o, string name, int v)
        {
            SerializedProperty p = o.FindProperty(name);
            if (p == null) { Debug.LogWarning("Missing setting " + name); return; }
            if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = v != 0; else p.intValue = v;
        }

        static void Player()
        {
            PlayerSettings.companyName = "QuestChess"; PlayerSettings.productName = "Quest Chess"; PlayerSettings.bundleVersion = "0.2.0";
            PlayerSettings.colorSpace = ColorSpace.Linear; PlayerSettings.runInBackground = true;
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed; PlayerSettings.defaultScreenWidth = 1280; PlayerSettings.defaultScreenHeight = 720; PlayerSettings.resizableWindow = true;
            var so = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
            Set(so, "activeInputHandler", 1); // the newer Input System only
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ---------------------------------------------------------------- headset
        public static bool AndroidReady { get { return BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android); } }

        static void Xr()
        {
            // OpenXR creates this asset from its settings window; without a window it must be asked to.
            Type t = typeof(FeatureHelpers).Assembly.GetType("UnityEditor.XR.OpenXR.OpenXRPackageSettings");
            object pkg = t.GetMethod("GetOrCreateInstance", BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic).Invoke(null, null);
            MethodInfo per = t.GetMethod("GetSettingsForBuildTargetGroup", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            per.Invoke(pkg, new object[] { BuildTargetGroup.Standalone });
            FeatureHelpers.RefreshFeatures(BuildTargetGroup.Standalone);
            if (AndroidReady) Quest(per, pkg); else Debug.Log("QUESTCHESS setup: Android Build Support is not installed, headset settings skipped");
            EditorUtility.SetDirty((UnityEngine.Object)pkg);
        }

        static void Quest(MethodInfo per, object pkg)
        {
            const BuildTargetGroup g = BuildTargetGroup.Android;
            NamedBuildTarget n = NamedBuildTarget.Android;
            PlayerSettings.SetApplicationIdentifier(n, "com.questchess.game");
            PlayerSettings.SetScriptingBackend(n, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.bundleVersionCode = 2;
            PlayerSettings.Android.forceInternetPermission = true; // for playing a friend on the same Wi-Fi
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            EditorUserBuildSettings.androidBuildSubtarget = MobileTextureSubtarget.ASTC;

            XRGeneralSettingsPerBuildTarget all;
            if (!EditorBuildSettings.TryGetConfigObject(XRGeneralSettings.k_SettingsKey, out all) || !all)
            {
                Directory.CreateDirectory("Assets/XR");
                all = ScriptableObject.CreateInstance<XRGeneralSettingsPerBuildTarget>();
                AssetDatabase.CreateAsset(all, "Assets/XR/XRGeneralSettingsPerBuildTarget.asset");
                EditorBuildSettings.AddConfigObject(XRGeneralSettings.k_SettingsKey, all, true);
            }
            if (!all.HasSettingsForBuildTarget(g)) all.CreateDefaultSettingsForBuildTarget(g);
            if (!all.HasManagerSettingsForBuildTarget(g)) all.CreateDefaultManagerSettingsForBuildTarget(g);
            all.SettingsForBuildTarget(g).InitManagerOnStart = true;
            if (!XRPackageMetadataStore.AssignLoader(all.ManagerSettingsForBuildTarget(g), "UnityEngine.XR.OpenXR.OpenXRLoader", g)) throw new Exception("Could not enable OpenXR for the headset");

            var xr = (OpenXRSettings)per.Invoke(pkg, new object[] { g });
            FeatureHelpers.RefreshFeatures(g);
            xr.renderMode = OpenXRSettings.RenderMode.SinglePassInstanced;
            string[] wanted = { "MetaQuestFeature", "OculusTouchControllerProfile", "MetaQuestTouchPlusControllerProfile" };
            var on = new List<string>();
            foreach (var x in xr.GetFeatures())
            {
                bool want = wanted.Contains(x.GetType().Name);
                if (want) { x.enabled = true; on.Add(x.GetType().Name); EditorUtility.SetDirty(x); }
            }
            foreach (string w in wanted) if (!on.Contains(w)) throw new Exception("OpenXR feature not found: " + w);
            EditorUtility.SetDirty(xr); EditorUtility.SetDirty(all);
            Debug.Log("QUESTCHESS setup: headset ready with " + string.Join(", ", on));
        }

        [MenuItem("Quest Chess/Build for Quest")]
        public static void BuildQuest()
        {
            if (!AndroidReady) throw new Exception("Add Android Build Support to this Unity version in Unity Hub first.");
            Build(BuildTarget.Android, "Build/Quest/QuestChess.apk", BuildOptions.None);
        }

        // ---------------------------------------------------------------- materials
        static Material Mat(string name, string shader)
        {
            string p = Mats + "/" + name + ".mat";
            Shader s = Shader.Find(shader);
            if (!s) throw new Exception("Shader not found: " + shader);
            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
            if (!m) { m = new Material(s); AssetDatabase.CreateAsset(m, p); }
            m.shader = s; m.name = name;
            EditorUtility.SetDirty(m);
            if (!made.Contains(m)) made.Add(m);
            return m;
        }

        static Texture2D Tex(string id, string kind) { return AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/PolyHaven/" + id + "_" + kind + ".jpg"); }

        static void Lit(string name, Color c, float metal, float smooth, string tex = null, float tile = 1, Color? emit = null, bool bump = false)
        {
            Material m = Mat(name, "Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", c); m.SetFloat("_Metallic", metal); m.SetFloat("_Smoothness", smooth);
            Texture2D t = tex == null ? null : Tex(tex, "diff");
            m.SetTexture("_BaseMap", t); m.SetTextureScale("_BaseMap", Vector2.one * tile);
            Texture2D n = bump ? Tex(tex, "nor_gl") : null;
            m.SetTexture("_BumpMap", n); m.SetFloat("_BumpScale", 0.7f);
            if (n) m.EnableKeyword("_NORMALMAP"); else m.DisableKeyword("_NORMALMAP");
            if (emit.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emit.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
            else m.DisableKeyword("_EMISSION");
        }

        static readonly Dictionary<string, float> means = new Dictionary<string, float>();
        static float Mean(string id)
        {
            float v;
            if (means.TryGetValue(id, out v)) return v;
            var t = new Texture2D(2, 2);
            t.LoadImage(File.ReadAllBytes("Assets/Textures/PolyHaven/" + id + "_diff.jpg"));
            Color32[] px = t.GetPixels32(); double s = 0; int n = 0;
            for (int i = 0; i < px.Length; i += 37, n++) s += ((Color)px[i]).linear.grayscale;
            UnityEngine.Object.DestroyImmediate(t);
            return means[id] = (float)(s / n);
        }

        static void World(string name, string tex, float tile = 0.3f, float detail = 0.7f, float emit = 0, float pulse = 0, float sway = 0, float caustic = 0, float gloss = 0, bool twoSided = false)
        {
            Material m = Mat(name, "QuestChess/World");
            m.SetTexture("_Tex", tex == null ? null : Tex(tex, "diff"));
            m.SetFloat("_Mean", tex == null ? 0.214f : Mean(tex)); // the built-in grey fallback is 0.214 in linear light
            m.SetFloat("_Tile", tile); m.SetFloat("_Detail", tex == null ? 0 : detail); m.SetFloat("_Emit", emit); m.SetFloat("_Pulse", pulse);
            m.SetFloat("_Sway", sway); m.SetFloat("_Caustic", caustic); m.SetFloat("_Gloss", gloss); m.SetFloat("_Cull", twoSided ? 0 : 2);
        }

        static Material Sky(string world, Color top, Color mid, Color low, float curve, Color sun, float size, float glow, float clouds = 0, float stars = 0, float surface = 0, Color? cloud = null)
        {
            Material m = Mat("Sky " + world, "QuestChess/Sky");
            made.Remove(m);
            m.SetColor("_Top", top); m.SetColor("_Mid", mid); m.SetColor("_Low", low); m.SetFloat("_Curve", curve); m.SetColor("_SunColor", sun);
            m.SetFloat("_SunSize", size); m.SetFloat("_SunGlow", glow); m.SetFloat("_Clouds", clouds); m.SetFloat("_Stars", stars); m.SetFloat("_Surface", surface);
            m.SetColor("_CloudColor", cloud ?? Color.white);
            return m;
        }

        static Material Glow(string name, BlendMode src, BlendMode dst, CompareFunction z, int queue)
        {
            Material m = Mat(name, "QuestChess/Glow");
            made.Remove(m);
            m.SetFloat("_Src", (float)src); m.SetFloat("_Dst", (float)dst); m.SetFloat("_ZTest", (float)z); m.renderQueue = queue;
            return m;
        }

        static Color C(float r, float g, float b) { return new Color(r, g, b); }

        static void Materials()
        {
            made.Clear();
            Color gold = C(1f, 0.72f, 0.28f), copper = C(0.93f, 0.50f, 0.33f);
            Lit("White.Body", C(1f, 0.96f, 0.87f), 0, 0.72f, "marble_01", 0.8f); Lit("White.Trim", gold, 1, 0.80f); Lit("White.Gem", C(0.05f, 0.20f, 0.95f), 0.2f, 0.95f, emit: C(0.01f, 0.06f, 0.45f)); Lit("White.Core", C(0.86f, 0.80f, 0.68f), 0, 0.15f);
            Lit("Black.Body", C(0.12f, 0.105f, 0.14f), 0.1f, 0.84f, "marble_01", 0.8f); Lit("Black.Trim", copper, 1, 0.76f); Lit("Black.Gem", C(0.95f, 0.04f, 0.05f), 0.2f, 0.95f, emit: C(0.50f, 0.01f, 0.01f)); Lit("Black.Core", C(0.24f, 0.11f, 0.12f), 0, 0.15f);
            Lit("Board.Light", C(0.98f, 0.90f, 0.76f), 0, 0.66f, "marble_01", 0.35f); Lit("Board.Dark", C(0.27f, 0.13f, 0.10f), 0, 0.70f, "marble_01", 0.35f);
            Lit("Board.Trim", gold, 1, 0.76f); Lit("Board.Gem", C(0.02f, 0.75f, 0.45f), 0.2f, 0.95f, emit: C(0, 0.20f, 0.09f)); Lit("Board.Frame", C(0.10f, 0.24f, 0.21f), 0.1f, 0.72f, "marble_01", 0.5f);
            Lit("Props.Steel", C(0.34f, 0.36f, 0.40f), 1, 0.68f); Lit("Props.Trim", gold, 1, 0.78f); Lit("Props.Gem", C(0.02f, 0.75f, 0.45f), 0.2f, 0.95f, emit: C(0, 0.30f, 0.14f));
            Lit("Props.Leather", C(0.26f, 0.12f, 0.06f), 0, 0.35f); Lit("Props.Wood", C(0.62f, 0.36f, 0.20f), 0, 0.38f, "bark_brown_02", 1.2f, null, true); Lit("Props.Rope", C(0.72f, 0.60f, 0.40f), 0, 0.1f);

            World("Everest.Ground", "snow_02", 0.30f, 0.55f, gloss: 0.12f); World("Everest.Rock", "aerial_rocks_02", 0.55f, 0.75f); World("Everest.Cloth", null, sway: 0.16f, twoSided: true); World("Everest.Glow", null, emit: 0.30f, gloss: 0.8f);
            World("Ocean.Ground", "coast_sand_01", 0.35f, 0.75f, caustic: 0.85f); World("Ocean.Rock", "aerial_rocks_02", 0.45f, 0.7f, caustic: 0.6f); World("Ocean.Kelp", null, sway: 0.75f, caustic: 0.3f, twoSided: true);
            World("Ocean.Coral", null, emit: 0.10f, caustic: 0.5f); World("Ocean.Glow", null, emit: 0.7f, pulse: 0.4f, twoSided: true); World("Ocean.Wood", "bark_brown_02", 0.5f, 0.8f, caustic: 0.4f);
            World("Volcano.Ground", "aerial_rocks_02", 0.28f, 0.8f); World("Volcano.Rock", "aerial_rocks_02", 0.5f, 0.6f, gloss: 0.18f); World("Volcano.Glow", null, emit: 1);
            Mat("Volcano.Lava", "QuestChess/Lava");
            World("Moon.Ground", "moon_01", 0.22f, 0.75f); World("Moon.Rock", "moon_01", 0.4f, 0.7f); World("Moon.Glow", null, emit: 0.85f, pulse: 0.35f, gloss: 0.7f); World("Moon.Metal", null, gloss: 0.8f); World("Moon.Planet", null, emit: 0.08f); World("Moon.Ring", null, emit: 0.35f, twoSided: true);
            World("Forest.Ground", "forrest_ground_01", 0.30f, 0.85f); World("Forest.Rock", "aerial_rocks_02", 0.5f, 0.6f); World("Forest.Bark", "bark_brown_02", 0.45f, 0.8f); World("Forest.Leaves", null, emit: 0.04f, sway: 0.05f, twoSided: true); World("Forest.Glow", null, emit: 0.75f, pulse: 0.3f); World("Forest.Water", null, gloss: 1);
        }

        // ---------------------------------------------------------------- scene
        static GameObject Model(string path)
        {
            var g = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/" + path + ".fbx");
            if (!g) throw new Exception("Missing model " + path);
            return g;
        }

        static void Scene()
        {
            Materials();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("Quest Chess");
            var a = root.AddComponent<GameAssets>();
            a.pieces = PieceNames.Select(n => Model("Pieces/" + n)).ToArray();
            a.shards = PieceNames.Select(n => Model("Pieces/" + n + "_Shards")).ToArray();
            a.board = Model("Props/Board"); a.pedestal = Model("Props/Pedestal"); a.hammer = Model("Props/Hammer");
            a.barrel = Model("Props/Cannon_Barrel"); a.carriage = Model("Props/Cannon_Carriage"); a.bomb = Model("Props/Bomb");
            var sky = new Dictionary<string, Material>
            {
                { "Everest", Sky("Everest", C(0.05f, 0.20f, 0.55f), C(0.72f, 0.83f, 0.95f), C(0.72f, 0.83f, 0.95f), 0.55f, C(1f, 0.93f, 0.78f), 0.05f, 0.5f, 0.30f) },
                { "Ocean", Sky("Ocean", C(0.10f, 0.55f, 0.70f), C(0.02f, 0.21f, 0.33f), C(0.01f, 0.10f, 0.17f), 1.3f, C(0.6f, 0.95f, 1f), 0, 0.25f, surface: 0.8f) },
                { "Volcano", Sky("Volcano", C(0.03f, 0.015f, 0.03f), C(0.36f, 0.09f, 0.03f), C(0.25f, 0.06f, 0.02f), 0.45f, C(1f, 0.35f, 0.1f), 0, 0.25f, 0.65f, 0.15f, 0, C(0.09f, 0.035f, 0.035f)) },
                { "Moon", Sky("Moon", C(0.004f, 0.004f, 0.015f), C(0.02f, 0.015f, 0.05f), C(0.01f, 0.01f, 0.02f), 0.5f, C(1f, 0.96f, 0.9f), 0.03f, 0.2f, 0, 1) },
                { "Forest", Sky("Forest", C(0.20f, 0.45f, 0.62f), C(0.52f, 0.66f, 0.52f), C(0.25f, 0.34f, 0.22f), 0.6f, C(1f, 0.90f, 0.62f), 0.05f, 0.6f, 0.35f) },
            };
            a.worlds = WorldDef.All.Select(w => new GameAssets.WorldModel
            {
                id = w.Id, far = Model("Worlds/" + w.Id), near = Model("Worlds/" + w.Id + "_Near"), sky = sky[w.Id],
                thumb = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Textures/Thumbs/" + w.Id + ".jpg"),
                walk = WalkBaker.Bake(w.Id, Model("Worlds/" + w.Id), Model("Worlds/" + w.Id + "_Near"))
            }).ToArray();
            a.glowAlpha = Glow("Glow alpha", BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, CompareFunction.LessEqual, 3000);
            a.glowAdd = Glow("Glow add", BlendMode.SrcAlpha, BlendMode.One, CompareFunction.LessEqual, 3050);
            a.overlay = Glow("Overlay", BlendMode.SrcAlpha, BlendMode.OneMinusSrcAlpha, CompareFunction.Always, 4000);
            a.materials = made.ToArray();

            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional; sun.shadows = LightShadows.Soft; sun.transform.rotation = Quaternion.Euler(40, 210, 0);
            sun.shadowBias = 0.02f; sun.shadowNormalBias = 0.25f;
            root.AddComponent<GameDirector>().sun = sun;

            // Fog must be on in the saved scene or Unity strips the fog shader variants from builds.
            RenderSettings.fog = true; RenderSettings.fogMode = FogMode.ExponentialSquared; RenderSettings.fogDensity = 0.005f;
            RenderSettings.skybox = sky["Everest"]; RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        // ---------------------------------------------------------------- builds
        [MenuItem("Quest Chess/Build Windows preview")]
        public static void BuildWindows() { Build(BuildTarget.StandaloneWindows64, "Build/Windows/QuestChess.exe", BuildOptions.Development); }

        static void Build(BuildTarget target, string path, BuildOptions options)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            BuildReport r = BuildPipeline.BuildPlayer(new[] { ScenePath }, path, target, options);
            Debug.Log("QUESTCHESS build " + r.summary.result + " errors=" + r.summary.totalErrors + " MB=" + r.summary.totalSize / 1048576 + " s=" + (int)r.summary.totalTime.TotalSeconds);
            if (r.summary.result != BuildResult.Succeeded) throw new BuildFailedException("Build failed");
        }

        /// <summary>Command-line entry: set the project up, then build the Windows preview.</summary>
        public static void SetupAndBuildWindows() { Setup(); BuildWindows(); }
    }
}
