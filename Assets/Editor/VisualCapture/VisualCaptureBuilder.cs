using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace PostSchool.Tools.VisualCapture
{
    /// <summary>
    /// Builds the Windows Standalone Player used by the real screenshot job. It uses the committed
    /// EditorBuildSettings scenes and adds no capture scene, so the screenshots come from exactly the
    /// build a player would run. The runtime capture driver stays dormant unless the Player is
    /// launched with -ps-capture-dir.
    /// </summary>
    public static class VisualCaptureBuilder
    {
        private const string BuildArg = "-ps-capture-build";
        private const string ExecutableName = "PostSchool.exe";

        public static void Build()
        {
            string directory = ValueAfter(Environment.GetCommandLineArgs(), BuildArg)
                ?? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "VisualCapture"));
            directory = Path.GetFullPath(directory);
            Directory.CreateDirectory(directory);

            string[] scenes = EditorBuildSettings.scenes
                .Where(scene => scene.enabled)
                .Select(scene => scene.path)
                .ToArray();
            if (scenes.Length < 2)
            {
                throw new InvalidOperationException("The visual-capture Player needs the Boot and Prototype scenes enabled.");
            }

            string executable = Path.Combine(directory, ExecutableName);
            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = executable,
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            if (report == null || report.summary.result != BuildResult.Succeeded)
            {
                string result = report == null ? "no build report" : report.summary.result.ToString();
                throw new InvalidOperationException("Visual-capture Player build failed: " + result);
            }

            string info = string.Join(Environment.NewLine, new[]
            {
                "{",
                "  \"source\": \"Unity Standalone Player build\",",
                $"  \"unityVersion\": \"{Application.unityVersion}\",",
                $"  \"scenes\": {JsonArray(scenes)},",
                $"  \"executable\": \"{ExecutableName}\"",
                "}",
            });
            File.WriteAllText(Path.Combine(directory, "capture_build_info.json"), info);
            Debug.Log("Visual-capture Player built at " + executable);
        }

        private static string JsonArray(string[] values)
        {
            return "[" + string.Join(", ", values.Select(value => "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"")) + "]";
        }

        private static string ValueAfter(string[] args, string flag)
        {
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            }
            return null;
        }
    }
}
