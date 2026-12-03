#if UNITY_EDITOR
using System.IO;
using System.IO.Compression;
using UnityEditor;
using UnityEngine;

// Tools → Dragon Flight → Zip Build: упаковывает готовую сборку в Builds/Toothless.zip,
// чтобы перенести игру на компьютер с капсулой одним файлом.
public static class ZipBuild
{
    [MenuItem("Tools/Dragon Flight/Zip Build")]
    static void Zip()
    {
        string builds = Path.GetFullPath(Path.Combine(Application.dataPath, "../Builds"));
        string source = Path.Combine(builds, "Toothless");
        string zip = Path.Combine(builds, "Toothless.zip");
        if (!File.Exists(Path.Combine(source, "Toothless.exe")))
        {
            Debug.LogError("[Zip] Нет сборки в " + source + " — сначала Build Windows");
            return;
        }
        if (File.Exists(zip)) File.Delete(zip);

        var files = Directory.GetFiles(source, "*", SearchOption.AllDirectories);
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            for (int i = 0; i < files.Length; i++)
            {
                string relative = files[i].Substring(source.Length + 1).Replace('\\', '/');
                if (relative.Contains("DoNotShip")) continue;   // отладочные файлы, игре не нужны
                EditorUtility.DisplayProgressBar("Zip Build", relative, i / (float)files.Length);
                archive.CreateEntryFromFile(files[i], "Toothless/" + relative, System.IO.Compression.CompressionLevel.Optimal);
            }
        }
        EditorUtility.ClearProgressBar();

        Debug.Log($"[Zip] Готово: {zip} ({new FileInfo(zip).Length / (1024f * 1024f):F0} МБ)");
        EditorUtility.RevealInFinder(zip);
    }
}
#endif
