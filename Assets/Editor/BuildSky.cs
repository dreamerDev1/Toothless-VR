#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools → Dragon Flight → Sky: ставит небо с облаками из пакета #NVJOB Dynamic Sky.
// Купол неба едет за Беззубиком, облака подкрашены в цвет солнца.
public static class BuildSky
{
    const string SkyDir = "Assets/#NVJOB Dynamic Sky/Examples Sky/";
    const string CloudsCopy = "Assets/Environment/Materials/SkyClouds.mat";
    const string ObjectName = "Dynamic Sky";

    [MenuItem("Tools/Dragon Flight/Sky/Sky 1 (Day)")] static void Sky1Day() => Build("Sky 1 (Day)");
    [MenuItem("Tools/Dragon Flight/Sky/Sky 2 (Day)")] static void Sky2Day() => Build("Sky 2 (Day)");
    [MenuItem("Tools/Dragon Flight/Sky/Sky 1 (Red)")] static void Sky1Red() => Build("Sky 1 (Red)");
    [MenuItem("Tools/Dragon Flight/Sky/Sky 2 (Red)")] static void Sky2Red() => Build("Sky 2 (Red)");
    [MenuItem("Tools/Dragon Flight/Sky/Sky 1 (Night)")] static void Sky1Night() => Build("Sky 1 (Night)");
    [MenuItem("Tools/Dragon Flight/Sky/Sky 2 (Night)")] static void Sky2Night() => Build("Sky 2 (Night)");
    [MenuItem("Tools/Dragon Flight/Sky/Без облаков")] static void NoSky() => Remove();

    public static void Build(string skyName)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{SkyDir}{skyName}/{skyName}.prefab");
        if (prefab == null)
        {
            Debug.LogError($"[Sky] Нет префаба {SkyDir}{skyName}/{skyName}.prefab");
            return;
        }
        Remove();

        var sky = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        Undo.RegisterCreatedObjectUndo(sky, "Sky");
        sky.name = ObjectName;

        var flight = GameObject.Find("Flight");
        var script = sky.GetComponent<DynamicSky>();
        if (script != null && flight != null)
        {
            var so = new SerializedObject(script);
            so.FindProperty("player").objectReferenceValue = flight.transform;
            so.ApplyModifiedPropertiesWithoutUndo();
            sky.transform.position = new Vector3(flight.transform.position.x, sky.transform.position.y, flight.transform.position.z);
        }

        // Купол горизонта перекрывал дальние скалы. Вместо него облака
        // сами тают к горизонту (в шейдере), а дымку даёт туман
        var horizon = sky.transform.Find("Horizon");
        if (horizon != null) horizon.gameObject.SetActive(false);

        // Облака подкрашены в цвет солнца
        var clouds = sky.transform.Find("Clouds");
        var renderer = clouds != null ? clouds.GetComponent<MeshRenderer>() : null;
        if (renderer != null)
        {
            FitDome(clouds, 1450f, 600f);
            var copy = new Material(renderer.sharedMaterial);
            var sun = RenderSettings.sun;
            Color tint = Color.Lerp(Color.white, sun != null ? sun.color : Color.white, 0.6f);
            tint.a = copy.GetColor("_Color").a;
            copy.SetColor("_Color", tint);

            // Чем ниже солнце, тем темнее облака с другой стороны неба и ярче возле солнца
            float sunHeight = sun != null ? -sun.transform.forward.y : 1f;
            float evening = 1f - Mathf.Clamp01((sunHeight - 0.1f) / 0.4f);
            copy.SetVector("_SunLight", new Vector4(Mathf.Lerp(0.85f, 0.55f, evening), Mathf.Lerp(1.2f, 1.45f, evening), Mathf.Lerp(12f, 5f, evening), 0f));
            AssetDatabase.DeleteAsset(CloudsCopy);
            AssetDatabase.CreateAsset(copy, CloudsCopy);
            renderer.sharedMaterial = copy;
        }

        foreach (var r in sky.GetComponentsInChildren<MeshRenderer>())
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        EditorSceneManager.MarkSceneDirty(sky.scene);
        Debug.Log($"[Sky] Небо {skyName} готово. Сохраните сцену (Ctrl+S).");
    }

    // Размер купола в метрах: радиус по горизонтали и высота
    static void FitDome(Transform dome, float radius, float height)
    {
        var mesh = dome.GetComponent<MeshFilter>().sharedMesh;
        Vector3 size = mesh.bounds.size;
        dome.localRotation = Quaternion.identity;
        dome.localScale = new Vector3(2f * radius / size.x, height / size.y, 2f * radius / size.z);
    }

    // Пересобрать текущее небо, например после смены света
    public static void Refresh()
    {
        var old = GameObject.Find(ObjectName);
        var prefab = old != null ? PrefabUtility.GetCorrespondingObjectFromSource(old) : null;
        if (prefab != null) Build(prefab.name);
    }

    static void Remove()
    {
        var old = GameObject.Find(ObjectName);
        if (old != null) Undo.DestroyObjectImmediate(old);
    }
}
#endif
