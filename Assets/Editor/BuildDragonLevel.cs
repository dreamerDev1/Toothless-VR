#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Splines;

/// <summary>
/// Собирает уровень полёта: северное побережье со скалами-столбами, морем, соснами,
/// облаками, туманом и закатным небом, плюс трассу полёта для объекта Flight.
/// Меню: Tools → Dragon Flight → Build Level. Повторный запуск пересобирает уровень.
/// </summary>
public static class BuildDragonLevel
{
    const string ModelDir = "Assets/Environment/Models/";
    const string MatDir = "Assets/Environment/Materials/";
    const string RootName = "DragonLevel";
    const float FlightSpeed = 14f;   // м/с, из него считается длительность полёта

    // Трасса (x, y, z): разбег по плато → пикирование в ущелье → над водой →
    // вираж вокруг скал → слалом → подъём между высокими столбами → сквозь облака → закат
    static readonly Vector3[] Path =
    {
        new(0,158,-110), new(0,158,-50), new(0,153,0), new(0,128,55), new(0,85,110),
        new(2,45,170), new(8,18,240), new(40,14,300), new(95,18,330), new(140,24,385),
        new(135,30,460), new(85,38,505), new(25,48,540), new(-35,60,590), new(-70,85,665),
        new(-55,120,740), new(-15,160,800), new(30,195,870), new(75,212,960), new(110,214,1060),
    };

    // Скалы вдоль трассы: (модель, x, z, масштаб). Проверены на зазор с трассой не меньше 20 м.
    static readonly (string model, float x, float z, float scale)[] Rocks =
    {
        ("StartCliff", 0, -170, 1.0f),
        ("SeaStack_A", -42, 135, 1.1f), ("SeaStack_D", 44, 150, 1.0f),   // ущелье на пикировании
        ("SeaStack_B", 90, 268, 0.9f),                                    // первый облёт
        ("SeaStack_C", 165, 330, 1.2f), ("SeaStack_A", 95, 420, 1.3f),   // вираж
        ("SeaStack_D", 40, 470, 1.1f), ("SeaStack_B", -20, 505, 1.0f),   // слалом
        ("SeaStack_C", -10, 640, 1.6f), ("SeaStack_D", -120, 600, 1.4f), // подъём
        ("SeaStack_B", -118, 778, 1.8f), ("SeaStack_A", 40, 760, 1.5f),
    };

    static readonly string[] StackModels = { "SeaStack_A", "SeaStack_B", "SeaStack_C", "SeaStack_D" };

    [MenuItem("Tools/Dragon Flight/Build Level")]
    public static void Build()
    {
        var rng = new System.Random(42);
        var mats = CreateMaterials();

        var old = GameObject.Find(RootName);
        if (old != null) Undo.DestroyObjectImmediate(old);

        var root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Build Dragon Level");
        var rocksRoot = Child(root, "Rocks");
        var treesRoot = Child(root, "Trees");
        var cloudsRoot = Child(root, "Clouds");

        // --- Море ---
        var ocean = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ocean.name = "Ocean";
        ocean.transform.SetParent(root.transform);
        ocean.transform.localScale = new Vector3(500, 1, 500);   // 5 x 5 км
        ocean.transform.position = new Vector3(0, 0, 500);
        ocean.GetComponent<Renderer>().sharedMaterial = mats["Ocean"];

        // --- Трасса ---
        var pathGo = Child(root, "FlightPath");
        var container = pathGo.AddComponent<SplineContainer>();
        var spline = container.Spline;
        spline.Clear();
        foreach (var p in Path) spline.Add(new BezierKnot(new float3(p.x, p.y, p.z)), TangentMode.AutoSmooth);

        var samples = new List<Vector3>();
        for (int i = 0; i <= 300; i++) samples.Add((Vector3)container.EvaluatePosition(i / 300f));

        // --- Скалы вдоль трассы ---
        var placedStacks = new List<GameObject>();
        foreach (var r in Rocks)
        {
            var go = Place(r.model, rocksRoot, new Vector3(r.x, 0, r.z), r.scale, (float)rng.NextDouble() * 360f, mats);
            if (go == null) continue;
            go.AddComponent<MeshCollider>();
            if (r.model != "StartCliff") placedStacks.Add(go);
        }

        // --- Скалы на фоне: далеко от трассы ---
        int placed = 0, attempts = 0;
        while (placed < 45 && attempts++ < 3000)
        {
            var pos = new Vector3(Rand(rng, -700, 700), 0, Rand(rng, -400, 1600));
            float scale = Rand(rng, 0.8f, 2.4f);
            if (MinHorizontalDistance(samples, pos) < 70f + 25f * scale) continue;
            if (Vector2.Distance(new Vector2(pos.x, pos.z), new Vector2(0, -170)) < 220f) continue;
            var go = Place(StackModels[rng.Next(StackModels.Length)], rocksRoot, pos, scale, (float)rng.NextDouble() * 360f, mats);
            if (go == null) continue;
            go.AddComponent<MeshCollider>();
            placedStacks.Add(go);
            placed++;
        }
        Physics.SyncTransforms();

        // --- Сосны на плато (вдоль разбега оставляем коридор) ---
        for (int i = 0; i < 70; i++)
        {
            var p = new Vector3(Rand(rng, -95, 95), 400, -170 + Rand(rng, -95, 95));
            if (Mathf.Abs(p.x) < 18 && p.z > -140) continue;
            if (Physics.Raycast(p, Vector3.down, out var hit, 500f) && hit.point.y > 140f)
                Place("PineTree", treesRoot, hit.point, Rand(rng, 0.8f, 1.6f), (float)rng.NextDouble() * 360f, mats);
        }
        // --- Сосны на макушках скал ---
        foreach (var s in placedStacks)
        {
            if (rng.NextDouble() < 0.4) continue;
            var top = s.transform.position + Vector3.up * 400f;
            for (int k = 0; k < 3; k++)
            {
                var off = new Vector3(Rand(rng, -6, 6), 0, Rand(rng, -6, 6)) * s.transform.localScale.x;
                if (Physics.Raycast(top + off, Vector3.down, out var hit, 600f) && hit.collider.gameObject == s)
                    Place("PineTree", treesRoot, hit.point, Rand(rng, 0.7f, 1.3f) * s.transform.localScale.x, (float)rng.NextDouble() * 360f, mats);
            }
        }

        // --- Валуны у воды ---
        foreach (var s in placedStacks)
            for (int k = 0; k < 3; k++)
            {
                var dir = Quaternion.Euler(0, Rand(rng, 0, 360), 0) * Vector3.forward;
                var pos = s.transform.position + dir * 26f * s.transform.localScale.x;
                if (MinHorizontalDistance(samples, pos) < 25f) continue;
                Place("Boulder", rocksRoot, pos, Rand(rng, 3f, 7f), (float)rng.NextDouble() * 360f, mats);
            }

        // --- Облака: слой, сквозь который дракон пролетает на подъёме, и высокие облака ---
        for (int i = 0; i < 28; i++)
        {
            var pos = new Vector3(Rand(rng, -300, 300), Rand(rng, 140, 185), Rand(rng, 650, 1050));
            if (MinDistance(samples, pos) < 18f) continue;   // не втыкаться облаком прямо в камеру
            PlaceCloud(cloudsRoot, pos, Rand(rng, 1.5f, 3f), rng, mats);
        }
        for (int i = 0; i < 35; i++)
            PlaceCloud(cloudsRoot, new Vector3(Rand(rng, -900, 900), Rand(rng, 270, 340), Rand(rng, -300, 1800)),
                       Rand(rng, 2.5f, 5f), rng, mats);

        SetupAtmosphere(mats);
        SetupFlight(container);
        HideGraybox();

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Selection.activeGameObject = root;
        Debug.Log($"[Dragon Flight] Уровень собран: {placedStacks.Count} скал, длина трассы {container.CalculateLength():F0} м.");
    }

    // ------------------------------------------------------------------

    static void SetupAtmosphere(Dictionary<string, Material> mats)
    {
        RenderSettings.skybox = mats["Sky"];
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = new Color(0.70f, 0.79f, 0.88f);
        RenderSettings.fogDensity = 0.0011f;
        RenderSettings.ambientMode = AmbientMode.Skybox;

        Light sun = null;
        foreach (var l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.type == LightType.Directional) { sun = l; break; }
        if (sun == null)
        {
            sun = new GameObject("Directional Light").AddComponent<Light>();
            sun.type = LightType.Directional;
        }
        Undo.RecordObject(sun.transform, "Sun");
        Undo.RecordObject(sun, "Sun");
        // Низкое закатное солнце впереди по курсу
        sun.transform.rotation = Quaternion.Euler(22f, 200f, 0f);
        sun.color = new Color(1f, 0.86f, 0.70f);
        sun.intensity = 1.4f;
        sun.shadows = LightShadows.Soft;
        RenderSettings.sun = sun;

        foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
        {
            Undo.RecordObject(cam, "Camera far clip");
            cam.farClipPlane = 3000f;
        }
    }

    static void SetupFlight(SplineContainer container)
    {
        var flight = GameObject.Find("Flight");
        if (flight == null)
        {
            Debug.LogWarning("[Dragon Flight] Объект Flight не найден: трасса создана, но дракон к ней не привязан.");
            return;
        }
        var anim = flight.GetComponent<SplineAnimate>();
        if (anim == null) anim = Undo.AddComponent<SplineAnimate>(flight);
        Undo.RecordObject(anim, "Flight path");
        anim.Container = container;
        anim.Duration = Mathf.Clamp(container.CalculateLength() / FlightSpeed, 70f, 130f);
        anim.Alignment = SplineAnimate.AlignmentMode.None;    // поворот делает FaceAlongPath: без кувырков камеры
        if (flight.GetComponent<FaceAlongPath>() == null) Undo.AddComponent<FaceAlongPath>(flight);
        anim.Loop = SplineAnimate.LoopMode.Once;
        anim.Easing = SplineAnimate.EasingMode.EaseInOut;
        anim.StartOffset = 0f;
        anim.PlayOnAwake = true;

        Undo.RecordObject(flight.transform, "Flight start");
        flight.transform.position = Path[0];
        flight.transform.rotation = Quaternion.LookRotation(Path[1] - Path[0], Vector3.up);

        // Камера не должна сидеть на костях: анимация шеи начнёт её трясти.
        // Переносим Rider прямо в Flight, сохраняя место, которое выбрала автор.
        var rider = FindDeep(flight.transform, "Rider");
        if (rider != null && rider.parent != flight.transform)
            Undo.SetTransformParent(rider, flight.transform, "Move Rider to Flight");
        if (rider != null)
        {
            Undo.RecordObject(rider, "Level rider");
            var e = rider.localEulerAngles;
            rider.localRotation = Quaternion.Euler(e.x, e.y, 0f);   // без завала горизонта
        }

        // Камера: переносим в Flight (с сохранением места над шеей) и смотрим строго по курсу.
        // На костях модели её оси повёрнуты, отсюда и были кувырки горизонта.
        var cam = Camera.main != null ? Camera.main : Object.FindFirstObjectByType<Camera>();
        if (cam != null && cam.transform.IsChildOf(flight.transform))
        {
            var ct = cam.transform;
            if (ct.parent != flight.transform && (rider == null || ct.parent != rider))
                Undo.SetTransformParent(ct, flight.transform, "Move camera to Flight");
            Undo.RecordObject(ct, "Level camera");
            ct.rotation = flight.transform.rotation * Quaternion.Euler(6f, 0f, 0f);   // чуть вниз, чтобы видеть шею
        }


    }

    /// <summary>Выключает (не удаляет) грейбокс: кубы, плоскость и старую трассу.</summary>
    static void HideGraybox()
    {
        foreach (var go in EditorSceneManager.GetActiveScene().GetRootGameObjects())
        {
            string n = go.name;
            bool graybox = n.StartsWith("Cube") || n == "Plane" ||
                           (go.GetComponent<SplineContainer>() != null && n != RootName);
            if (graybox && go.activeSelf)
            {
                Undo.RecordObject(go, "Hide graybox");
                go.SetActive(false);
            }
        }
    }

    static void PlaceCloud(GameObject parent, Vector3 pos, float scale, System.Random rng, Dictionary<string, Material> mats)
    {
        var c = Place("Cloud", parent, pos, scale, (float)rng.NextDouble() * 360f, mats);
        if (c == null) return;
        foreach (var r in c.GetComponentsInChildren<Renderer>())
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
    }

    static GameObject Place(string model, GameObject parent, Vector3 pos, float scale, float yaw, Dictionary<string, Material> mats)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelDir + model + ".fbx");
        if (prefab == null)
        {
            Debug.LogError($"[Dragon Flight] Нет модели {ModelDir}{model}.fbx");
            return null;
        }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.transform);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0, yaw, 0);
        go.transform.localScale = Vector3.one * scale;
        go.isStatic = true;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var shared = r.sharedMaterials;
            for (int i = 0; i < shared.Length; i++)
            {
                string n = shared[i] != null ? shared[i].name : "Rock";
                foreach (var key in new[] { "Grass", "Bark", "Pine", "Cloud", "Rock" })
                    if (n.Contains(key)) { shared[i] = mats[key]; break; }
            }
            r.sharedMaterials = shared;
        }
        return go;
    }

    static Dictionary<string, Material> CreateMaterials()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Environment")) AssetDatabase.CreateFolder("Assets", "Environment");
        if (!AssetDatabase.IsValidFolder("Assets/Environment/Materials")) AssetDatabase.CreateFolder("Assets/Environment", "Materials");

        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var d = new Dictionary<string, Material>
        {
            ["Rock"] = LitMat("Env_Rock", lit, new Color(0.33f, 0.34f, 0.37f), 0.15f),
            ["Grass"] = LitMat("Env_Grass", lit, new Color(0.26f, 0.40f, 0.21f), 0.05f),
            ["Bark"] = LitMat("Env_Bark", lit, new Color(0.27f, 0.17f, 0.10f), 0.05f),
            ["Pine"] = LitMat("Env_Pine", lit, new Color(0.11f, 0.26f, 0.15f), 0.05f),
            ["Cloud"] = LitMat("Env_Cloud", lit, new Color(0.97f, 0.96f, 0.95f), 0.0f),
            ["Ocean"] = LitMat("Env_Ocean", lit, new Color(0.05f, 0.24f, 0.38f), 0.9f),
        };
        d["Cloud"].SetColor("_EmissionColor", new Color(0.55f, 0.55f, 0.58f));
        d["Cloud"].EnableKeyword("_EMISSION");

        string skyPath = MatDir + "Env_Sky.mat";
        var sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
        if (sky == null)
        {
            sky = new Material(Shader.Find("Skybox/Procedural"));
            AssetDatabase.CreateAsset(sky, skyPath);
        }
        sky.SetFloat("_SunSize", 0.05f);
        sky.SetFloat("_AtmosphereThickness", 0.85f);
        sky.SetColor("_SkyTint", new Color(0.42f, 0.58f, 0.85f));
        sky.SetColor("_GroundColor", new Color(0.25f, 0.30f, 0.35f));
        sky.SetFloat("_Exposure", 1.0f);
        d["Sky"] = sky;

        AssetDatabase.SaveAssets();
        return d;
    }

    static Material LitMat(string name, Shader shader, Color color, float smoothness)
    {
        string path = MatDir + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(shader);
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(m);
        return m;
    }

    static Transform FindDeep(Transform t, string name)
    {
        if (t.name == name) return t;
        foreach (Transform c in t)
        {
            var r = FindDeep(c, name);
            if (r != null) return r;
        }
        return null;
    }

    static GameObject Child(GameObject parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent.transform);
        return go;
    }

    static float Rand(System.Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);

    static float MinHorizontalDistance(List<Vector3> samples, Vector3 p)
    {
        float best = float.MaxValue;
        foreach (var s in samples)
            best = Mathf.Min(best, Vector2.Distance(new Vector2(s.x, s.z), new Vector2(p.x, p.z)));
        return best;
    }

    static float MinDistance(List<Vector3> samples, Vector3 p)
    {
        float best = float.MaxValue;
        foreach (var s in samples) best = Mathf.Min(best, Vector3.Distance(s, p));
        return best;
    }
}
#endif
