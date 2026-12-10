#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Tools → Dragon Flight → Build To Flash Drive (D:): собирает игру в Builds/Toothless
// и копирует её на флешку в D:\Toothless (файлы заменяются новыми).
public static class BuildToFlash
{
    const string FlashFolder = @"D:\Toothless";

    [MenuItem("Tools/Dragon Flight/Build To Flash Drive (D:)")]
    static void BuildAndCopy()
    {
        var drive = new DriveInfo("D");
        if (!drive.IsReady)
        {
            Debug.LogError("[Build] Флешка D: не найдена — вставь её и запусти ещё раз");
            return;
        }

        string folder = Path.GetFullPath(Path.Combine(Application.dataPath, "../Builds/Toothless"));
        var options = new BuildPlayerOptions
        {
            scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray(),
            locationPathName = Path.Combine(folder, "Toothless.exe"),
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
        };

        var summary = BuildPipeline.BuildPlayer(options).summary;
        if (summary.result != BuildResult.Succeeded)
        {
            Debug.LogError($"[Build] Не собралось: {summary.result}, ошибок {summary.totalErrors}");
            return;
        }
        Debug.Log($"[Build] Собрано за {summary.totalTime.TotalMinutes:F1} мин");

        int copied = CopyFolder(folder, FlashFolder);
        Debug.Log($"[Build] Скопировано на флешку: {copied} файлов → {FlashFolder}\\Toothless.exe");
        EditorUtility.RevealInFinder(Path.Combine(FlashFolder, "Toothless.exe"));
    }

    static int CopyFolder(string from, string to)
    {
        int count = 0;
        foreach (string file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            string relative = file.Substring(from.Length + 1);
            if (relative.Contains("DoNotShip")) continue;              // служебные файлы отладки, игре не нужны
            if (relative.StartsWith("Toothless" + Path.DirectorySeparatorChar)) continue;   // старая вложенная копия
            string target = Path.Combine(to, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            EditorUtility.DisplayProgressBar("Копирую на флешку", relative, count / 500f);
            File.Copy(file, target, true);
            count++;
        }
        EditorUtility.ClearProgressBar();
        return count;
    }
}
#endif
