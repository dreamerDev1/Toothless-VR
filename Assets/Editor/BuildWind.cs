#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools → Dragon Flight → Build Wind: ставит струи ветра из пакета Vefects Wind VFX к всаднику
// (в CameraOffset). Частицы рождает скрипт DragonWind. Повторный запуск пересоздаёт объект.
public static class BuildWind
{
    const string PrefabPath = "Assets/Vefects/Wind VFX URP/VFX/Particles/VFX_Wind_Flows_Trails_02_Fast.prefab";

    [MenuItem("Tools/Dragon Flight/Build Wind")]
    public static void Build()
    {
        var flight = GameObject.Find("Flight");
        Transform seat = flight != null ? TransformUtils.FindDeep(flight.transform, "CameraOffset") : null;
        if (seat == null)
        {
            Debug.LogError("[Wind] Нет Flight/CameraOffset — сначала Build Level");
            return;
        }
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
        if (prefab == null)
        {
            Debug.LogError($"[Wind] Нет префаба {PrefabPath} — импортируйте пакет Wind VFX - URP");
            return;
        }

        Transform old = TransformUtils.FindDeep(seat, "WindStreaks");
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);

        var root = (GameObject)PrefabUtility.InstantiatePrefab(prefab, seat);
        PrefabUtility.UnpackPrefabInstance(root, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        Undo.RegisterCreatedObjectUndo(root, "Build Wind");
        root.name = "WindStreaks";
        root.transform.localPosition = Vector3.zero;
        root.transform.localRotation = Quaternion.identity;
        root.transform.localScale = Vector3.one;

        // В префабе пустой родитель и дочерняя система с хвостами (trails): нужна только она
        ParticleSystem trails = null;
        foreach (var ps in root.GetComponentsInChildren<ParticleSystem>(true))
        {
            if (trails == null && ps.trails.enabled)
            {
                trails = ps;
                continue;
            }
            var emission = ps.emission;
            emission.enabled = false;
        }
        if (trails == null)
        {
            Debug.LogError("[Wind] В префабе нет системы частиц с хвостами");
            return;
        }

        trails.transform.localPosition = Vector3.zero;
        trails.transform.localRotation = Quaternion.identity;

        var main = trails.main;
        main.maxParticles = 120;
        var noise = trails.noise;
        noise.strengthMultiplier = 1.2f;      // слабее колыхание, чтобы струи не залетали в лицо
        var trail = trails.trails;
        trail.minVertexDistance = 0.3f;       // меньше вершин в хвостах — легче для VR

        var renderer = trails.GetComponent<ParticleSystemRenderer>();
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        var wind = trails.gameObject.AddComponent<DragonWind>();
        var so = new SerializedObject(wind);
        so.FindProperty("flight").objectReferenceValue = flight.GetComponent<FlightTracker>();
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(root.scene);
        Debug.Log("[Wind] Струи ветра готовы: Flight/…/CameraOffset/WindStreaks");
    }
}
#endif
