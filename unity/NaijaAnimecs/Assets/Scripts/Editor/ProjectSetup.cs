#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Naija.EditorTools
{
    /// <summary>
    /// One-click project setup:  Naija > Configure Project.
    /// Also runnable headless:  Unity -batchmode -quit -projectPath . -executeMethod Naija.EditorTools.ProjectSetup.Run
    /// The game bootstraps itself (App.cs) so the scene only needs to exist; no objects are required in it.
    /// </summary>
    public static class ProjectSetup
    {
        const string ScenePath = "Assets/Scenes/Main.unity";

        [MenuItem("Naija/Configure Project")]
        public static void Run()
        {
            PlayerSettings.companyName = "Naija Animecs";
            PlayerSettings.productName = "Naija Animecs";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.allowedAutorotateToLandscapeLeft = false;
            PlayerSettings.allowedAutorotateToLandscapeRight = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.Android, "com.naijaanimecs.game");
            PlayerSettings.SetApplicationIdentifier(BuildTargetGroup.iOS, "com.naijaanimecs.game");
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel24;

            Directory.CreateDirectory("Assets/Scenes");
            if (!File.Exists(ScenePath))
            {
                var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
                EditorSceneManager.SaveScene(scene, ScenePath);
            }
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            Debug.Log("Naija Animecs project configured: portrait, Main scene added to the build.");
        }
    }
}
#endif
