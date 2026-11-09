using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Rostok.Editor
{
    /// <summary>Opt-in static batching for the two immobile greenhouse hierarchies.</summary>
    public static class RostokMobileBatching
    {
        static readonly string[] ScenePaths =
        {
            "Assets/Rostok/Scenes/MainMenu.unity",
            "Assets/Rostok/Scenes/Tutorial.unity"
        };
        static readonly string[] EnvironmentRoots = { "Conservatory corner", "Conservatory corridor" };

        [MenuItem("Rostok/Optimize static mobile environment")]
        public static void Apply()
        {
            // Preserve the current editor setup and never discard an unsaved scene.
            for (int i = 0; i < SceneManager.sceneCount; i++)
                if (SceneManager.GetSceneAt(i).isDirty)
                    throw new InvalidOperationException("Save open scenes before applying mobile batching.");
            var setup = EditorSceneManager.GetSceneManagerSetup();
            PlayerSettings.SetStaticBatchingForPlatform(BuildTarget.StandaloneLinux64, true);
            PlayerSettings.SetStaticBatchingForPlatform(BuildTarget.Android, true);
            PlayerSettings.SetStaticBatchingForPlatform(BuildTarget.iOS, true);
            try
            {
                for (int i = 0; i < ScenePaths.Length; i++)
                {
                    var scene = EditorSceneManager.OpenScene(ScenePaths[i], OpenSceneMode.Single);
                    var environment = scene.GetRootGameObjects().SingleOrDefault(go => go.name == EnvironmentRoots[i]);
                    if (!environment)
                        throw new InvalidOperationException("Missing static environment root " + EnvironmentRoots[i] + " in " + ScenePaths[i]);
                    int changed = 0;
                    var descendants = environment.GetComponentsInChildren<Transform>(true);
                    foreach (var child in descendants)
                    {
                        var go = child.gameObject;
                        if (child.GetComponentInParent<Rostok.Gameplay.Levels.ReceiverPedestalSupport>()) continue;
                        var flags = GameObjectUtility.GetStaticEditorFlags(go);
                        if ((flags & StaticEditorFlags.BatchingStatic) != 0) continue;
                        GameObjectUtility.SetStaticEditorFlags(go, flags | StaticEditorFlags.BatchingStatic);
                        if (PrefabUtility.IsPartOfPrefabInstance(go))
                            PrefabUtility.RecordPrefabInstancePropertyModifications(go);
                        changed++;
                    }
                    if (changed > 0)
                    {
                        EditorSceneManager.MarkSceneDirty(scene);
                        if (!EditorSceneManager.SaveScene(scene))
                            throw new InvalidOperationException("Could not save batching flags in " + ScenePaths[i]);
                    }
                    Debug.Log($"ROSTOK_MOBILE_BATCHING: scene={scene.name}; root={environment.name}; objects={descendants.Length}; renderers={environment.GetComponentsInChildren<MeshRenderer>(true).Length}; flagsChanged={changed}; static batching enabled. Animated gameplay objects are outside this hierarchy.");
                }
                AssetDatabase.SaveAssets();
            }
            finally
            {
                // A fresh batchmode editor can report an empty/untitled setup with no active scene.
                // RestoreSceneManagerSetup rejects that state; leave a clean empty scene instead.
                bool canRestore = setup.Length > 0
                    && setup.Count(entry => entry.isActive) == 1
                    && setup.Any(entry => entry.isLoaded && entry.isActive)
                    && setup.All(entry => !string.IsNullOrEmpty(entry.path)
                        && AssetDatabase.LoadAssetAtPath<SceneAsset>(entry.path) != null);
                if (canRestore) EditorSceneManager.RestoreSceneManagerSetup(setup);
                else EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            }
        }
    }
}
