#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Splines;

/// <summary>
/// Собирает уровень полёта: северное побережье со слоистыми скалами, стилизованным морем,
/// пеной, каменной аркой, маяком, обломками корабля, соснами, облаками, чайками,
/// туманом, закатным небом и постобработкой, плюс трассу полёта для объекта Flight.
/// Меню: Tools → Dragon Flight → Build Level. Повторный запуск пересобирает уровень.
/// </summary>
public static class BuildDragonLevel
{
    const string ModelDir = "Assets/Environment/Models/";
    const string MatDir = "Assets/Environment/Materials/";
    const string RootName = "DragonLevel";
    const float FlightSpeed = 14f;   // м/с, из него считается длительность полёта
    const float ShadowNearPath = 220f;   // тени только у объектов рядом с трассой (оптимизация)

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
    static readonly string[] MatKeys = { "RockDark", "RockLight", "Wet", "Grass", "Bark", "Pine", "Cloud", "White", "Red", "Lamp", "Wood", "Foam" };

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
        var propsRoot = Child(root, "Props");
        var foamRoot = Child(root, "Foam");
        var lifeRoot = Child(root, "Birds");

        // --- Море ---
        var ocean = GameObject.CreatePrimitive(PrimitiveType.Plane);
        ocean.name = "Ocean";
        ocean.transform.SetParent(root.transform);
        ocean.transform.localScale = new Vector3(500, 1, 500);   // 5 x 5 км
        ocean.transform.position = new Vector3(0, 0, 500);
        Object.DestroyImmediate(ocean.GetComponent<Collider>());
        var oceanR = ocean.GetComponent<MeshRenderer>();
        oceanR.sharedMaterial = mats["Ocean"];
        oceanR.shadowCastingMode = ShadowCastingMode.Off;
        ocean.isStatic = true;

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
        GameObject cliff = null, lighthouseRock = null, wreckRock = null;
        foreach (var r in Rocks)
        {
            var go = Place(r.model, rocksRoot, new Vector3(r.x, 0, r.z), r.scale, (float)rng.NextDouble() * 360f, mats);
            if (go == null) continue;
            go.AddComponent<MeshCollider>();
            if (r.model == "StartCliff") cliff = go; else placedStacks.Add(go);
            if (r.model == "SeaStack_C" && r.x == 165) lighthouseRock = go;
            if (r.model == "SeaStack_B" && r.x == -20) wreckRock = go;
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

        // --- Каменная арка: дракон пролетает под ней над водой ---
        int archIdx = NearestSampleToZ(samples, 255f);
        Vector3 archAt = samples[archIdx];
        Vector3 tangent = samples[Mathf.Min(archIdx + 1, samples.Count - 1)] - samples[Mathf.Max(archIdx - 1, 0)];
        tangent.y = 0f;
        var arch = Place("StoneArch", propsRoot, new Vector3(archAt.x, 0, archAt.z), 1f, 0f, mats);
        if (arch != null)
        {
            var archPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(ModelDir + "StoneArch.fbx");
            arch.transform.rotation = Quaternion.LookRotation(tangent.normalized, Vector3.up) * archPrefab.transform.rotation;
        }

        // --- Маяк на вершине скалы у виража, вокруг него чайки ---
        if (lighthouseRock != null && TopOf(lighthouseRock, out var lhTop))
        {
            Place("Lighthouse", propsRoot, lhTop + Vector3.down, 1.6f, (float)rng.NextDouble() * 360f, mats);
            AddFlock(lifeRoot, lhTop + Vector3.up * 30f, 9, 40f, mats);
        }

        // --- Обломки корабля у подножия скалы, в стороне от трассы ---
        if (wreckRock != null)
        {
            var c = wreckRock.transform.position;
            Vector3 away = c - samples[NearestSample(samples, c)];
            away.y = 0f;
            var wreck = Place("Shipwreck", propsRoot, c + away.normalized * 34f + Vector3.up * 0.3f, 1.4f, (float)rng.NextDouble() * 360f, mats);
            if (wreck != null) wreck.transform.rotation = Quaternion.Euler(8f, 0f, 14f) * wreck.transform.rotation;   // завален на бок
        }

        // --- Чайки у края плато ---
        AddFlock(lifeRoot, new Vector3(-30, 170, -20), 7, 30f, mats);

        // --- Сосны на плато (вдоль разбега оставляем коридор) ---
        for (int i = 0; i < 70; i++)
        {
            var p = new Vector3(Rand(rng, -95, 95), 400, -170 + Rand(rng, -95, 95));
            if (Mathf.Abs(p.x) < 18 && p.z > -140) continue;
            if (Physics.Raycast(p, Vector3.down, out var hit, 500f) && hit.point.y > 140f)
                Tree(treesRoot, hit.point, Rand(rng, 0.8f, 1.6f), rng, mats);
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
                    Tree(treesRoot, hit.point, Rand(rng, 0.7f, 1.3f) * s.transform.localScale.x, rng, mats);
            }
        }

        // --- Пена у подножий ---
        foreach (var s in placedStacks) FoamAround(foamRoot, s, mats);
        if (cliff != null) FoamAround(foamRoot, cliff, mats);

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

        // --- Оптимизация: тени только у объектов рядом с трассой ---
        foreach (var r in rocksRoot.GetComponentsInChildren<MeshRenderer>())
            if (MinHorizontalDistance(samples, r.transform.position) > ShadowNearPath)
                r.shadowCastingMode = ShadowCastingMode.Off;

        SetupAtmosphere(mats);
        SetupPost(root);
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
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.62f, 0.70f, 0.85f);
        RenderSettings.ambientEquatorColor = new Color(0.62f, 0.58f, 0.55f);
        RenderSettings.ambientGroundColor = new Color(0.20f, 0.24f, 0.28f);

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
        sun.color = new Color(1f, 0.84f, 0.66f);
        sun.intensity = 1.25f;
        sun.shadows = LightShadows.Soft;
        RenderSettings.sun = sun;

        // Тени не дальше 250 м: заметно легче для VR
        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
        {
            Undo.RecordObject(urp, "Shadow distance");
            urp.shadowDistance = 250f;
            EditorUtility.SetDirty(urp);
        }

        foreach (var cam in Object.FindObjectsByType<Camera>(FindObjectsSortMode.None))
        {
            Undo.RecordObject(cam, "Camera far clip");
            cam.farClipPlane = 2500f;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data != null)
            {
                Undo.RecordObject(data, "Camera post");
                data.renderPostProcessing = true;
                data.antialiasing = AntialiasingMode.FastApproximateAntialiasing;
            }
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

    static void SetupPost(GameObject root)
    {
        string path = MatDir + "DragonPost.asset";
        AssetDatabase.DeleteAsset(path);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, path);

        var bloom = profile.Add<Bloom>(true);
        bloom.threshold.Override(1.4f);
        bloom.intensity.Override(0.2f);
        bloom.scatter.Override(0.6f);
        var tone = profile.Add<Tonemapping>(true);
        tone.mode.Override(TonemappingMode.ACES);
        var color = profile.Add<ColorAdjustments>(true);
        color.postExposure.Override(-0.15f);
        color.contrast.Override(10f);
        color.saturation.Override(12f);
        var wb = profile.Add<WhiteBalance>(true);
        wb.temperature.Override(10f);
        var vig = profile.Add<Vignette>(true);
        vig.intensity.Override(0.12f);
        vig.smoothness.Override(0.5f);

        foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();

        var go = Child(root, "PostProcessing");
        var vol = go.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.priority = 10f;
        vol.sharedProfile = profile;
    }

    static void Tree(GameObject parent, Vector3 pos, float scale, System.Random rng, Dictionary<string, Material> mats)
    {
        var t = Place(rng.NextDouble() < 0.5 ? "PineTree" : "PineTree_B", parent, pos, scale, (float)rng.NextDouble() * 360f, mats);
        if (t == null) return;
        foreach (var r in t.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
    }

    static void FoamAround(GameObject parent, GameObject rock, Dictionary<string, Material> mats)
    {
        var b = rock.GetComponentInChildren<Renderer>().bounds;
        float radius = Mathf.Max(b.extents.x, b.extents.z) * 0.85f;
        var p = rock.transform.position;
        var f = Place("FoamRing", parent, new Vector3(p.x, 0.15f, p.z), radius, UnityEngine.Random.Range(0f, 360f), mats);
        if (f == null) return;
        foreach (var r in f.GetComponentsInChildren<Renderer>())
        {
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
    }

    static void AddFlock(GameObject parent, Vector3 centre, int count, float radius, Dictionary<string, Material> mats)
    {
        var go = new GameObject("SeagullFlock");
        go.transform.SetParent(parent.transform);
        go.transform.position = centre;
        var flock = go.AddComponent<SeagullFlock>();
        var so = new SerializedObject(flock);
        so.FindProperty("count").intValue = count;
        so.FindProperty("radius").floatValue = radius;
        so.FindProperty("material").objectReferenceValue = mats["Gull"];
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static bool TopOf(GameObject rock, out Vector3 top)
    {
        var p = rock.transform.position;
        if (Physics.Raycast(p + Vector3.up * 600f, Vector3.down, out var hit, 800f) && hit.collider.gameObject == rock)
        {
            top = hit.point;
            return true;
        }
        top = p;
        return false;
    }

    static int NearestSampleToZ(List<Vector3> samples, float z)
    {
        int best = 0;
        for (int i = 1; i < samples.Count; i++)
            if (Mathf.Abs(samples[i].z - z) < Mathf.Abs(samples[best].z - z)) best = i;
        return best;
    }

    static int NearestSample(List<Vector3> samples, Vector3 p)
    {
        int best = 0; float bd = float.MaxValue;
        for (int i = 0; i < samples.Count; i++)
        {
            float d = Vector2.Distance(new Vector2(samples[i].x, samples[i].z), new Vector2(p.x, p.z));
            if (d < bd) { bd = d; best = i; }
        }
        return best;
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
        // Сохраняем поворот, который Unity добавляет при импорте из Blender (оси Z-вверх → Y-вверх),
        // иначе модели ложатся на бок
        go.transform.rotation = Quaternion.Euler(0, yaw, 0) * prefab.transform.rotation;
        go.transform.localScale = prefab.transform.localScale * scale;
        foreach (var t in go.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var shared = r.sharedMaterials;
            for (int i = 0; i < shared.Length; i++)
                shared[i] = MatFor(shared[i] != null ? shared[i].name : "RockDark", mats);
            r.sharedMaterials = shared;
        }
        return go;
    }

    static Material MatFor(string imported, Dictionary<string, Material> mats)
    {
        string key = imported.Split('.')[0].Replace("(Instance)", "").Trim();
        if (key != "Ocean" && key != "Sky" && mats.TryGetValue(key, out var m)) return m;
        foreach (var k in MatKeys)
            if (imported.Contains(k)) return mats[k];
        return mats["RockDark"];
    }

    static Dictionary<string, Material> CreateMaterials()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Environment")) AssetDatabase.CreateFolder("Assets", "Environment");
        if (!AssetDatabase.IsValidFolder("Assets/Environment/Materials")) AssetDatabase.CreateFolder("Assets/Environment", "Materials");

        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var d = new Dictionary<string, Material>
        {
            ["Wet"] = LitMat("Env_Wet", lit, new Color(0.15f, 0.16f, 0.18f), 0.55f),
            ["RockDark"] = LitMat("Env_RockDark", lit, new Color(0.30f, 0.31f, 0.34f), 0.12f),
            ["RockLight"] = LitMat("Env_RockLight", lit, new Color(0.47f, 0.45f, 0.43f), 0.10f),
            ["Grass"] = LitMat("Env_Grass", lit, new Color(0.33f, 0.50f, 0.24f), 0.05f),
            ["Bark"] = LitMat("Env_Bark", lit, new Color(0.30f, 0.19f, 0.11f), 0.05f),
            ["Pine"] = LitMat("Env_Pine", lit, new Color(0.12f, 0.30f, 0.17f), 0.05f),
            ["Cloud"] = LitMat("Env_Cloud", lit, new Color(0.98f, 0.97f, 0.96f), 0.0f),
            ["White"] = LitMat("Env_White", lit, new Color(0.92f, 0.91f, 0.88f), 0.2f),
            ["Red"] = LitMat("Env_Red", lit, new Color(0.62f, 0.13f, 0.10f), 0.2f),
            ["Lamp"] = LitMat("Env_Lamp", lit, new Color(1f, 0.85f, 0.5f), 0.6f),
            ["Wood"] = LitMat("Env_Wood", lit, new Color(0.32f, 0.22f, 0.13f), 0.1f),
            ["Gull"] = LitMat("Env_Gull", lit, new Color(0.93f, 0.93f, 0.92f), 0.1f),
        };
        d["Cloud"].EnableKeyword("_EMISSION");
        d["Cloud"].SetColor("_EmissionColor", new Color(0.3f, 0.3f, 0.33f));
        d["Lamp"].EnableKeyword("_EMISSION");
        d["Lamp"].SetColor("_EmissionColor", new Color(1f, 0.8f, 0.45f) * 1.6f);

        // Пена: полупрозрачный unlit
        var foam = LitMat("Env_Foam", Shader.Find("Universal Render Pipeline/Unlit"), new Color(1f, 1f, 1f, 0.55f), 0f);
        foam.SetFloat("_Surface", 1f);
        foam.SetFloat("_Blend", 0f);
        foam.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        foam.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        foam.SetFloat("_ZWrite", 0f);
        foam.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        foam.SetOverrideTag("RenderType", "Transparent");
        foam.renderQueue = (int)RenderQueue.Transparent;
        d["Foam"] = foam;

        // Вода: свой лёгкий шейдер (если вдруг не скомпилировался, обычный Lit)
        var waterShader = Shader.Find("Dragon/StylizedWater");
        d["Ocean"] = waterShader != null
            ? LitMat("Env_Ocean", waterShader, Color.white, 0f, false)
            : LitMat("Env_Ocean", lit, new Color(0.05f, 0.24f, 0.38f), 0.9f);
        if (d["Ocean"].HasProperty("_GlintStrength")) d["Ocean"].SetFloat("_GlintStrength", 1.2f);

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

    static Material LitMat(string name, Shader shader, Color color, float smoothness, bool setColor = true)
    {
        string path = MatDir + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null || m.shader != shader)
        {
            if (m != null) AssetDatabase.DeleteAsset(path);
            m = new Material(shader);
            AssetDatabase.CreateAsset(m, path);
        }
        if (setColor && m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        m.enableInstancing = true;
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
