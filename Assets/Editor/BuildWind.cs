#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools → Dragon Flight → Build Wind: создаёт струи ветра (WindStreaks) у всадника.
/// Если в проекте есть пакет Vefects Wind VFX — берёт его струи с хвостами (VFX_Wind_Flows_Trails_02_Fast),
/// иначе делает свои полоски. Частицы рождает DragonWind: на кольце вокруг головы, мимо лица.
/// Повторный запуск пересоздаёт объект. Build Level их не трогает (CameraOffset не пересоздаётся).
/// </summary>
public static class BuildWind
{
    const string MatPath = "Assets/Environment/Materials/WindStreak.mat";
    const string MeshPath = "Assets/Environment/Materials/WindStreak_Mesh.asset";
    const string VefectsPrefab = "Assets/Vefects/Wind VFX URP/VFX/Particles/VFX_Wind_Flows_Trails_02_Fast.prefab";

    [MenuItem("Tools/Dragon Flight/Build Wind")]
    public static void Build()
    {
        var flight = GameObject.Find("Flight");
        if (flight == null) { Debug.LogError("[Wind] Нет объекта Flight"); return; }
        Transform seat = Find(flight.transform, "CameraOffset");
        if (seat == null) { Debug.LogError("[Wind] Нет CameraOffset — запустите Build Level"); return; }

        var old = Find(seat, "WindStreaks");
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

        var vef = AssetDatabase.LoadAssetAtPath<GameObject>(VefectsPrefab);
        if (vef != null) { BuildVefects(vef, flight, seat); return; }

        var go = new GameObject("WindStreaks");
        Undo.RegisterCreatedObjectUndo(go, "Build Wind");
        go.transform.SetParent(seat, false);
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;

        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.duration = 5f;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.startSpeed = 0f;
        main.startLifetime = 1f;
        main.startSize3D = true;
        main.maxParticles = 150;
        main.gravityModifier = 0f;
        main.scalingMode = ParticleSystemScalingMode.Local;

        var em = ps.emission; em.enabled = false;
        var shape = ps.shape; shape.enabled = false;

        // плавно появляется и гаснет, чтобы не было резких вспышек
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f),
                          new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Mesh;
        r.mesh = GetMesh();
        r.alignment = ParticleSystemRenderSpace.Local;
        r.sharedMaterial = GetMaterial();
        r.enableGPUInstancing = false;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sortingFudge = 0f;

        var wind = go.AddComponent<DragonWind>();
        var so = new SerializedObject(wind);
        so.FindProperty("flight").objectReferenceValue = flight.transform;
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(go);
        EditorSceneManager.MarkSceneDirty(go.scene);
        Debug.Log("[Wind] Струи ветра созданы: Flight/…/CameraOffset/WindStreaks. Сохраните сцену (Ctrl+S).");
    }

    static void BuildVefects(GameObject prefab, GameObject flight, Transform seat)
    {
        var root = (GameObject)PrefabUtility.InstantiatePrefab(prefab, seat);
        PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        Undo.RegisterCreatedObjectUndo(root, "Build Wind");
        root.name = "WindStreaks";
        root.transform.localPosition = Vector3.zero;
        root.transform.localRotation = Quaternion.identity;
        root.transform.localScale = Vector3.one;

        ParticleSystem trails = null;
        foreach (var p in root.GetComponentsInChildren<ParticleSystem>(true))
        {
            if (p.trails.enabled && trails == null) { trails = p; continue; }
            // пустой родитель-обёртка: ничего не рисует и не рождает
            var e = p.emission; e.enabled = false;
        }
        if (trails == null) { Debug.LogError("[Wind] В префабе Vefects нет системы с хвостами"); return; }

        trails.transform.localPosition = Vector3.zero;
        trails.transform.localRotation = Quaternion.identity;

        var main = trails.main;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;  // струи летят вместе со всадником
        main.startSize3D = false;
        main.maxParticles = 120;
        main.playOnAwake = true;
        var em = trails.emission; em.enabled = false;   // рождает DragonWind
        var shape = trails.shape; shape.enabled = false;
        // лёгкое колыхание струй, но не настолько, чтобы залетали в лицо
        var noise = trails.noise;
        if (noise.enabled) { noise.strengthMultiplier = 1.2f; }
        var tr = trails.trails;
        tr.minVertexDistance = 0.3f;   // меньше вершин в хвостах — дешевле для VR

        var r = trails.GetComponent<ParticleSystemRenderer>();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;

        var wind = trails.gameObject.AddComponent<DragonWind>();
        var so = new SerializedObject(wind);
        so.FindProperty("flight").objectReferenceValue = flight.transform;
        so.FindProperty("width").floatValue = 0.12f;
        so.FindProperty("brightness").floatValue = 0.8f;
        so.FindProperty("ringInner").floatValue = 3f;
        so.FindProperty("rateAtFull").floatValue = 13f;   // ровный полёт: реже (было 22)
        so.FindProperty("rateAtSlow").floatValue = 3f;
        so.FindProperty("diveBoost").floatValue = 2.8f;   // в пике примерно как раньше
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorUtility.SetDirty(root);
        EditorSceneManager.MarkSceneDirty(root.scene);
        Debug.Log("[Wind] Струи Vefects подключены: Flight/…/CameraOffset/WindStreaks. Сохраните сцену (Ctrl+S).");
    }

    // Две пересекающиеся полоски вдоль Z: видно под любым углом, без поворота частиц
    static Mesh GetMesh()
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(MeshPath);
        if (mesh != null) return mesh;
        mesh = new Mesh { name = "WindStreak_Mesh" };
        mesh.vertices = new[]
        {
            new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(-0.5f, 0, 0.5f),
            new Vector3(0, -0.5f, -0.5f), new Vector3(0, 0.5f, -0.5f), new Vector3(0, 0.5f, 0.5f), new Vector3(0, -0.5f, 0.5f),
        };
        mesh.uv = new[]
        {
            new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1),
            new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1),
        };
        mesh.triangles = new[] { 0, 2, 1, 0, 3, 2, 4, 6, 5, 4, 7, 6 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh, MeshPath);
        return mesh;
    }

    static Material GetMaterial()
    {
        var mat = AssetDatabase.LoadAssetAtPath<Material>(MatPath);
        if (mat != null) return mat;
        var sh = Shader.Find("Dragon/WindStreak");
        if (sh == null) { Debug.LogError("[Wind] Нет шейдера Dragon/WindStreak"); sh = Shader.Find("Universal Render Pipeline/Particles/Unlit"); }
        mat = new Material(sh) { name = "WindStreak" };
        AssetDatabase.CreateAsset(mat, MatPath);
        return mat;
    }

    static Transform Find(Transform t, string name)
    {
        if (t.name == name) return t;
        foreach (Transform c in t)
        {
            var res = Find(c, name);
            if (res != null) return res;
        }
        return null;
    }
}
#endif
