using UnityEditor;
using UnityEngine;
using Rostok.Gameplay.Levels;
namespace Rostok.Editor
{
    public static class RostokPlantingResources
    {
        public static void Prepare()
        {
            const string root="Assets/Rostok/";
            var pot=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(root+"Art/Models/Plants/22-planter-round.glb"));
            foreach(var renderer in pot.GetComponentsInChildren<MeshRenderer>())
                if(!renderer.name.Contains("Container")&&!renderer.name.Contains("Soil")&&!renderer.name.Contains("Trim"))Object.DestroyImmediate(renderer.gameObject);
            pot.name="PlantingReceiver";PrefabUtility.SaveAsPrefabAsset(pot,root+"Resources/PlantingReceiver.prefab");Object.DestroyImmediate(pot);
            var sprout=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(root+"Art/Models/Plants/01-seedling-two.glb"));
            sprout.name="PlantingSeedling";PrefabUtility.SaveAsPrefabAsset(sprout,root+"Resources/PlantingSeedling.prefab");Object.DestroyImmediate(sprout);AssetDatabase.SaveAssets();
        }
        public static void PrepareAndBuild(){Prepare();LevelSceneBuilder.BuildCapturePlayer();}
    }
}
