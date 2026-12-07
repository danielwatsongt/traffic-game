
using System;
using System.IO;
using Commute.Gameplay;
using Commute.Presentation;
using Commute.Simulation;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Commute.Editor
{
    public static class CommuteBuild
    {
        private const string ScenePath = "Assets/FirstCommute.unity";
        private const string MaterialPath = "Assets/PrototypeMaterial.mat";
        private const string PipelinePath = "Assets/CommutePipeline.asset";
        private const string RendererPath = "Assets/CommuteRenderer.asset";

        [MenuItem("Commute/Set up prototype")]
        public static void Setup()
        {
            EditorSettings.serializationMode = SerializationMode.ForceText;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath(
                "ProjectSettings/ProjectSettings.asset")[0]);
            settings.FindProperty("activeInputHandler").intValue = 1;
            settings.ApplyModifiedPropertiesWithoutUndo();
            PlayerSettings.productName = "Be There in Five";
            PlayerSettings.companyName = "Traffic Game";
            PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
            PlayerSettings.runInBackground = true;

            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            if (pipeline == null)
            {
                var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, RendererPath);
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
            }
            GraphicsSettings.defaultRenderPipeline = pipeline;
            if (!File.Exists("Assets/Resources/FirstCommuteWorld.json")) ExportWorld();

            var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, MaterialPath);
            }
            if (!File.Exists(ScenePath))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene);
                var root = new GameObject("First Commute");
                root.AddComponent<CommuteGame>().MaterialTemplate = material;
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
        }

        [MenuItem("Commute/Export default world definition")]
        public static void ExportWorld()
        {
            Directory.CreateDirectory("Assets/Resources");
            const string path = "Assets/Resources/FirstCommuteWorld.json";
            var city = City.FirstCommute();
            city.Bake();
            File.WriteAllText(path, JsonUtility.ToJson(WorldDefinition.Capture(city), true));
            AssetDatabase.ImportAsset(path);
        }

        [MenuItem("Commute/Build Windows player")]
        public static void Windows()
        {
            Setup();
            var args = Environment.GetCommandLineArgs();
            int output = Array.IndexOf(args, "-commute-build-path");
            string path = output >= 0 && output + 1 < args.Length
                ? args[output + 1] : "Builds/BeThereInFive/BeThereInFive.exe";
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
            var report = BuildPipeline.BuildPlayer(new[] { ScenePath },
                path, BuildTarget.StandaloneWindows64, BuildOptions.None);
            if (report.summary.result != BuildResult.Succeeded)
                throw new InvalidOperationException("Player build " + report.summary.result);
            Debug.Log("Commute Windows build passed: " + report.summary.totalSize + " bytes");
        }
    }
}


