using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor.Android;
using UnityEngine;

namespace Rostok.Editor
{
    /// <summary>Enforces the offline Android player manifest after Unity permission scanning.</summary>
    public sealed class RostokAndroidOffline : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 10000;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            string manifest = Path.Combine(path, "src/main/AndroidManifest.xml");
            var document = XDocument.Load(manifest);
            XNamespace android = "http://schemas.android.com/apk/res/android";
            var permissions = document.Root.Elements("uses-permission")
                .Where(element => (string)element.Attribute(android + "name") == "android.permission.INTERNET")
                .ToArray();
            foreach (var permission in permissions) permission.Remove();
            if (permissions.Length > 0) document.Save(manifest);
            Debug.Log($"ROSTOK_ANDROID_OFFLINE: Removed {permissions.Length} automatically detected INTERNET permission(s) from generated player manifest.");
        }
    }
}
