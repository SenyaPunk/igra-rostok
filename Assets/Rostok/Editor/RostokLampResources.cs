using UnityEditor;
using UnityEngine;
using Rostok.Gameplay.Levels;
namespace Rostok.Editor
{
    public static class RostokLampResources
    {
        public static void Prepare()
        {
            const string root="Assets/Rostok/";
            var model=AssetDatabase.LoadAssetAtPath<GameObject>(root+"Art/Models/Environment/30-lamp-wall.glb");
            var chain=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(root+"Art/Models/Environment/29-lamp-hanging.glb"));
            var lamp=Object.Instantiate(model);lamp.name="ConservatoryWallLamp";ArtFixtureGeometry.AddLampLink(lamp.transform,chain);
            var column=Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(root+"Art/Models/Environment/12-column-tall.glb"));column.name="ConservatoryMountColumn";
            PrefabUtility.SaveAsPrefabAsset(column,root+"Resources/ConservatoryMountColumn.prefab");Object.DestroyImmediate(column);
            PrefabUtility.SaveAsPrefabAsset(lamp,root+"Resources/ConservatoryWallLamp.prefab");Object.DestroyImmediate(lamp);Object.DestroyImmediate(chain);AssetDatabase.SaveAssets();
        }
    }
}
