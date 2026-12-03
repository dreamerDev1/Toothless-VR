#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Tools → Dragon Flight → Build Windows: собирает игру в папку Builds/Toothless рядом с Assets.
// Запуск: Builds/Toothless/Toothless.exe (шлем подключён через Quest Link, Meta Quest Link открыт).
public static class BuildWindows
{
    [MenuItem("Tools/Dragon Flight/Build Windows")]
    static void Build()
    {
        string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Builds/Toothless"));
        var options = new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = Path.Combine(folder, "Toothless.exe"),
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
        };

        var report = BuildPipeline.BuildPlayer(options);
        var summary = report.summary;
        if (summary.result == BuildResult.Succeeded)
        {
            Debug.Log($"[Build] Готово за {summary.totalTime.TotalMinutes:F1} мин, {summary.totalSize / (1024f * 1024f):F0} МБ: {options.locationPathName}");
            EditorUtility.RevealInFinder(options.locationPathName);
        }
        else
        {
            Debug.LogError($"[Build] Не собралось: {summary.result}, ошибок {summary.totalErrors}. Подробности выше в Console.");
        }
    }
}
#endif
