#if UNITY_ANDROID
using System.IO;
using UnityEditor.Android;

namespace Hadal.EditorTools
{
    /// <summary>
    /// Adds what the in-app updater needs to the generated unityLibrary manifest: the
    /// REQUEST_INSTALL_PACKAGES permission and the ApkProvider (Assets/Plugins/Android).
    /// A Google Play build gets neither and loses the updater's Java classes too: Play forbids
    /// apps that install APKs themselves, and updates come from the store.
    /// </summary>
    public sealed class HadalAndroidManifest : IPostGenerateGradleAndroidProject
    {
        public int callbackOrder => 10;

        public void OnPostGenerateGradleAndroidProject(string path)
        {
            if (HadalBuild.PlayStoreBuild)
            {
                foreach (var name in new[] { "HadalUpdater.java", "ApkProvider.java" })
                    foreach (var file in Directory.GetFiles(path, name, SearchOption.AllDirectories))
                        File.Delete(file);
                return;
            }

            var manifestPath = Path.Combine(path, "src", "main", "AndroidManifest.xml");
            var manifest = File.ReadAllText(manifestPath);
            if (manifest.Contains("com.cicibyte.hadal.ApkProvider"))
                return;

            manifest = manifest.Replace("<application",
                "<uses-permission android:name=\"android.permission.REQUEST_INSTALL_PACKAGES\" />\n  <application");
            manifest = manifest.Replace("</application>",
                "  <provider android:name=\"com.cicibyte.hadal.ApkProvider\" android:authorities=\"${applicationId}.apkprovider\"" +
                " android:exported=\"false\" android:grantUriPermissions=\"true\" />\n  </application>");
            File.WriteAllText(manifestPath, manifest);
        }
    }
}
#endif
