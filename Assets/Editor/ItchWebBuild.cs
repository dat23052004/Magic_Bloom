using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class ItchWebBuild
{
    [MenuItem("Tools/Magic Bloom/Build itch.io WebGL")]
    public static void Build()
    {
        if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.WebGL)
            throw new BuildFailedException("Switch the active build platform to Web before building.");

        const string output = "Builds/MagicBloom";
        const string archive = "Builds/MagicBloom-WebGL.zip";
        var oldTemplate = PlayerSettings.WebGL.template;
        var oldCompression = PlayerSettings.WebGL.compressionFormat;
        var oldFallback = PlayerSettings.WebGL.decompressionFallback;
        try
        {
            PlayerSettings.WebGL.template = "PROJECT:Itch";
            PlayerSettings.WebGL.compressionFormat = WebGLCompressionFormat.Gzip;
            PlayerSettings.WebGL.decompressionFallback = true;

            var report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Game/Scenes/SampleScene.unity" },
                locationPathName = output,
                target = BuildTarget.WebGL,
                options = BuildOptions.None
            });
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException("Magic Bloom WebGL build failed.");

            using (var zip = new ZipArchive(File.Create(archive), ZipArchiveMode.Create))
            {
                zip.CreateEntryFromFile(Path.Combine(output, "index.html"), "index.html");
                foreach (string folder in new[] { "Build", "StreamingAssets" })
                {
                    string root = Path.Combine(output, folder);
                    if (!Directory.Exists(root)) continue;
                    foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
                    {
                        string name = file.Substring(output.Length + 1).Replace('\\', '/');
                        zip.CreateEntryFromFile(file, name);
                    }
                }
            }
            Debug.Log("Itch package ready at " + Path.GetFullPath(archive));
        }
        finally
        {
            PlayerSettings.WebGL.template = oldTemplate;
            PlayerSettings.WebGL.compressionFormat = oldCompression;
            PlayerSettings.WebGL.decompressionFallback = oldFallback;
        }
    }
}
