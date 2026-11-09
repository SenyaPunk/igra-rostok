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
            // Result delivery requires the player to remain in the calling task.
            // Unity's default singleTask activity otherwise cancels startActivityForResult.
            foreach (var activity in document.Descendants("activity"))
                if (((string)activity.Attribute(android + "name") ?? "").Contains("UnityPlayer"))
                    activity.SetAttributeValue(android + "launchMode", "singleTop");
            document.Save(manifest);
            // The OS launch screen already uses PlayerSettings' paper colour. Keep the
            // Android window behind Unity's first rendered menu frame the same colour.
            string resources = Path.Combine(path, "src/main/res");
            foreach (string styles in Directory.GetFiles(resources, "styles.xml", SearchOption.AllDirectories))
            {
                var theme = XDocument.Load(styles);
                bool changed = false;
                foreach (var item in theme.Descendants("item"))
                    if ((string)item.Attribute("name") == "android:windowBackground" && item.Value == "@android:color/black")
                    { item.Value = "@color/staticSplashScreenBackgroundColor"; changed = true; }
                if (changed) theme.Save(styles);
            }
            Debug.Log($"ROSTOK_ANDROID_OFFLINE: Removed {permissions.Length} automatically detected INTERNET permission(s) from generated player manifest.");
        }
    }
}
