#if UNITY_EDITOR
using System.Collections.Generic;
using Unity.Mathematics;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Splines;

// Tools → Dragon Flight → Build Level: собирает уровень из скал и деревьев (Assets/Environment/Imported),
// трассу полёта, море, свет и настраивает дракона. Повторный запуск пересобирает уровень.
public static class BuildDragonLevel
{
    const string Imp = "Assets/Environment/Imported/";
    const string MatDir = "Assets/Environment/Materials/";
    const string WaterTexDir = "Assets/Environment/Textures/";
    const string RootName = "DragonLevel";
    public const float FlightSpeed = 17f; // м/с
    const float Clearance = 24f;          // м, минимум от трассы до скал
    const float ShadowNearPath = 250f;    // м, дальше от трассы тени выключены

    // Размеры моделей при масштабе 1, м
    internal static readonly Dictionary<string, float> ModelHeight = new()
    {
        ["SeaStack"] = 42.31f, ["BigRock"] = 33.24f, ["CliffA"] = 11.39f, ["CliffB"] = 15.64f,
    };
    internal static readonly Dictionary<string, float> ModelRadius = new()
    {
        ["SeaStack"] = 11.5f, ["BigRock"] = 20f, ["CliffA"] = 12f, ["CliffB"] = 7.1f,
    };

    // Трасса: старт на столбе → пике в ущелье → над водой → вираж → слалом → подъём →
    // остров Олух: над ареной, над деревней, в конце зависаем перед горой
    static readonly Vector3[] Path =
    {
        new(0,158,-110), new(0,158,-50), new(0,153,0), new(0,128,55), new(0,85,110),
        new(2,45,170), new(8,18,240), new(40,14,300), new(95,18,330), new(140,24,385),
        new(135,30,460), new(85,38,505), new(25,48,540), new(-35,60,590), new(-70,85,665),
        new(-55,120,740), new(-15,160,800), new(30,195,870), new(75,212,960), new(110,214,1060),
        new(150,185,1150), new(270,150,1240), new(300,140,1300), new(250,145,1400), new(150,140,1460),
        new(60,150,1500), new(20,175,1600), new(70,195,1680), new(150,215,1700),
    };

    // (модель, x, z, высота, поворот); при сборке скала отодвигается от трассы на Clearance
    static readonly (string model, float x, float z, float height, float yaw)[] Course =
    {
        ("SeaStack", -55, 135, 130, 20), ("SeaStack", 55, 150, 115, 140),
        ("BigRock", -60, 240, 55, 120), ("BigRock", 95, 268, 70, 60),
        ("CliffA", -70, 320, 60, 15),
        ("SeaStack", 170, 335, 165, 200), ("BigRock", 100, 425, 80, 10),
        ("SeaStack", 45, 470, 125, 90), ("CliffB", -25, 505, 105, 30),
        ("CliffB", -80, 450, 95, 0), ("CliffA", 150, 520, 55, 80),
        ("SeaStack", -10, 645, 205, 300), ("SeaStack", -125, 600, 175, 45),
        ("SeaStack", -120, 780, 235, 160), ("SeaStack", 45, 765, 215, 250),
        ("CliffB", 110, 880, 150, 120), ("SeaStack", 0, 950, 190, 70),
    };

    static readonly (string model, float x, float z, float height, float yaw)[] StartGroup =
    {
        ("CliffB", -60, -150, 125, 10), ("CliffB", 65, -165, 115, 70), ("SeaStack", 15, -215, 140, 0),
        ("SeaStack", -45, -245, 120, 200), ("CliffA", 70, -240, 70, 40), ("CliffA", -85, -60, 55, 100),
        ("BigRock", 70, -80, 60, 250), ("SeaStack", -110, -190, 100, 300), ("CliffB", 120, -110, 90, 160),
    };

    static readonly string[] BackgroundModels = { "SeaStack", "SeaStack", "SeaStack", "CliffB", "CliffB", "CliffA", "BigRock" };

    [MenuItem("Tools/Dragon Flight/Build Level")]
    public static void Build()
    {
        var rng = new System.Random(7);

        var old = GameObject.Find(RootName);
        if (old != null) Undo.DestroyObjectImmediate(old);
        ConfigureImports();
        var mats = CreateMaterials();

        var root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Build Dragon Level");
        var rocksRoot = Child(root, "Rocks");
        var boulderRoot = Child(root, "Boulders");
        var treesRoot = Child(root, "Trees");

        // Море
        var ocean = new GameObject("Ocean", typeof(MeshFilter), typeof(MeshRenderer), typeof(GerstnerOcean));
        ocean.transform.SetParent(root.transform);
        ocean.transform.position = Vector3.zero;
        var oceanR = ocean.GetComponent<MeshRenderer>();
        oceanR.sharedMaterial = mats["Ocean"];
        oceanR.shadowCastingMode = ShadowCastingMode.Off;
        oceanR.receiveShadows = false;

        // Трасса
        var pathGo = Child(root, "FlightPath");
        var container = pathGo.AddComponent<SplineContainer>();
        var spline = container.Spline;
        spline.Clear();
        foreach (var p in Path) spline.Add(new BezierKnot(new float3(p.x, p.y, p.z)), TangentMode.AutoSmooth);
        var samples = new List<Vector3>();
        for (int i = 0; i <= 400; i++) samples.Add((Vector3)container.EvaluatePosition(i / 400f));

        var flight = SetupFlight(container);
        float footY = FootY(flight, Path[0].y - 2f);

        var rocks = new List<(GameObject go, string model)>();
        var occupied = new List<(Vector2 c, float r)>();

        // Стартовый столб: вершина ровно под лапами Беззубика
        float spireH = Mathf.Max(60f, footY + 2f);
        var spire = Place("SeaStack", rocksRoot, new Vector3(Path[0].x, 0, Path[0].z), spireH / ModelHeight["SeaStack"], 35f, mats);
        AddCollider(spire);
        Physics.SyncTransforms();
        var peak = TopPoint(spire);
        spire.transform.position += new Vector3(Path[0].x - peak.x, footY - peak.y, Path[0].z - peak.z);
        Physics.SyncTransforms();
        rocks.Add((spire, "SeaStack"));
        occupied.Add((XZ(spire.transform.position), ModelRadius["SeaStack"] * spire.transform.localScale.x));

        // Скалы у старта и вдоль трассы
        foreach (var r in StartGroup) rocks.Add((PlaceCourse(r, rocksRoot, samples, occupied, mats, 20f), r.model));
        foreach (var r in Course) rocks.Add((PlaceCourse(r, rocksRoot, samples, occupied, mats, Clearance), r.model));

        // Скалы на фоне (место острова Олух занято)
        occupied.Add((BuildBerk.Center, BuildBerk.Radius + 40f));
        int placed = 0, attempts = 0;
        while (placed < 60 && attempts++ < 4000)
        {
            string model = BackgroundModels[rng.Next(BackgroundModels.Length)];
            float h = model switch { "CliffA" => Rand(rng, 35, 80), "BigRock" => Rand(rng, 40, 90), _ => Rand(rng, 70, 230) };
            float scale = h / ModelHeight[model];
            float radius = ModelRadius[model] * scale;
            var pos = new Vector3(Rand(rng, -900, 900), 0, Rand(rng, -500, 1800));
            if (MinHorizontalDistance(samples, pos) < 80f + radius) continue;
            if (Overlaps(occupied, XZ(pos), radius)) continue;
            var go = Place(model, rocksRoot, pos, scale, Rand(rng, 0, 360), mats);
            if (go == null) continue;
            AddCollider(go);
            occupied.Add((XZ(pos), radius));
            rocks.Add((go, model));
            placed++;
        }
        Physics.SyncTransforms();

        // Валуны у подножий
        foreach (var (go, model) in rocks)
        {
            if (go == null) continue;
            float baseR = ModelRadius[model] * go.transform.localScale.x;
            int n = rng.Next(2, 5);
            for (int k = 0; k < n; k++)
            {
                var dir = Quaternion.Euler(0, Rand(rng, 0, 360), 0) * Vector3.forward;
                var pos = go.transform.position + dir * baseR * Rand(rng, 0.9f, 1.25f);
                pos.y = Rand(rng, -4f, -1f);
                if (MinDistance(samples, pos) < 30f) continue;
                var b = Place("BigRock", boulderRoot, pos, Rand(rng, 0.18f, 0.5f), Rand(rng, 0, 360), mats);
                if (b != null) b.transform.rotation = Quaternion.Euler(Rand(rng, -15, 15), 0, Rand(rng, -15, 15)) * b.transform.rotation;
            }
        }

        // Деревья на ровных вершинах
        int trees = 0;
        foreach (var (go, model) in rocks)
        {
            if (go == null) continue;
            var b = WorldBounds(go);
            int want = model == "SeaStack" ? 3 : 10;
            int got = 0;
            for (int k = 0; k < 40 && got < want; k++)
            {
                var from = new Vector3(Rand(rng, b.min.x, b.max.x), b.max.y + 5f, Rand(rng, b.min.z, b.max.z));
                if (!Physics.Raycast(from, Vector3.down, out var hit, b.size.y + 10f)) continue;
                if (!hit.collider.transform.IsChildOf(go.transform)) continue;
                if (hit.normal.y < 0.82f || hit.point.y < b.min.y + b.size.y * 0.55f) continue;
                if (MinDistance(samples, hit.point) < 16f) continue;
                if (go == spire && Vector3.Distance(hit.point, Path[0]) < 12f) continue;
                string tree = rng.NextDouble() < 0.6 ? (rng.NextDouble() < 0.5 ? "LowPolyTreeA" : "LowPolyTreeB") : "LeafyTree";
                float s = tree == "LeafyTree" ? Rand(rng, 1.4f, 2.4f) : Rand(rng, 0.9f, 1.6f);
                var t = Place(tree, treesRoot, hit.point + Vector3.down * 0.4f, s, Rand(rng, 0, 360), mats);
                if (t == null) continue;
                bool near = MinHorizontalDistance(samples, hit.point) < 120f;
                foreach (var r in t.GetComponentsInChildren<Renderer>())
                    r.shadowCastingMode = near ? ShadowCastingMode.On : ShadowCastingMode.Off;
                got++; trees++;
            }
        }

        BuildBerk.Build(root, samples, mats);
        SetupAudio(flight);

        // Тени только рядом с трассой. Коллайдеры скал остаются: по ним свободный полёт облетает скалы
        foreach (var r in rocksRoot.GetComponentsInChildren<MeshRenderer>())
            if (MinHorizontalDistance(samples, r.bounds.center) - r.bounds.extents.magnitude * 0.5f > ShadowNearPath)
                r.shadowCastingMode = ShadowCastingMode.Off;
        foreach (var r in boulderRoot.GetComponentsInChildren<MeshRenderer>())
            if (MinHorizontalDistance(samples, r.bounds.center) > 150f)
                r.shadowCastingMode = ShadowCastingMode.Off;

        SetupAtmosphere(mats);
        BuildSky.Refresh();
        SetupPost(root);
        SetupCapsule(root, flight);
        HideGraybox();
        if (flight != null)
        {
            BuildWind.Build();
            BuildGame.Build();
        }

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Selection.activeGameObject = root;
        Debug.Log($"[Dragon Flight] Уровень собран: {rocks.Count} скал, {trees} деревьев, трасса {container.CalculateLength():F0} м.");
    }

    static GameObject PlaceCourse((string model, float x, float z, float height, float yaw) r, GameObject parent,
                                  List<Vector3> samples, List<(Vector2 c, float r)> occupied,
                                  Dictionary<string, Material> mats, float clearance)
    {
        float scale = r.height / ModelHeight[r.model];
        var go = Place(r.model, parent, new Vector3(r.x, 0, r.z), scale, r.yaw, mats);
        if (go == null) return null;
        AddCollider(go);
        PushAway(go, samples, clearance);
        occupied.Add((XZ(go.transform.position), ModelRadius[r.model] * scale));
        return go;
    }

    // Двигает скалу от трассы шагами по 5 м, пока она не перестанет задевать трассу
    static void PushAway(GameObject go, List<Vector3> samples, float clearance)
    {
        for (int it = 0; it < 80; it++)
        {
            Physics.SyncTransforms();
            var b = WorldBounds(go);
            int hitIdx = -1;
            for (int i = 0; i < samples.Count && hitIdx < 0; i++)
            {
                if (b.SqrDistance(samples[i]) > clearance * clearance) continue;
                foreach (var c in Physics.OverlapSphere(samples[i], clearance))
                    if (c.transform.IsChildOf(go.transform)) { hitIdx = i; break; }
            }
            if (hitIdx < 0) return;
            Vector3 away = go.transform.position - samples[hitIdx];
            away.y = 0f;
            if (away.sqrMagnitude < 0.01f) away = Vector3.right;
            go.transform.position += away.normalized * 5f;
        }
        Debug.LogWarning($"[Dragon Flight] {go.name}: не удалось полностью отодвинуть от трассы");
    }

    static Vector3 TopPoint(GameObject go)
    {
        var b = WorldBounds(go);
        Vector3 best = b.center;
        float by = float.MinValue;
        const int N = 40;
        for (int i = 0; i < N; i++)
            for (int j = 0; j < N; j++)
            {
                var from = new Vector3(Mathf.Lerp(b.min.x, b.max.x, (i + 0.5f) / N), b.max.y + 10f,
                                       Mathf.Lerp(b.min.z, b.max.z, (j + 0.5f) / N));
                if (Physics.Raycast(from, Vector3.down, out var hit, b.size.y + 20f) &&
                    hit.collider.transform.IsChildOf(go.transform) && hit.point.y > by)
                {
                    by = hit.point.y;
                    best = hit.point;
                }
            }
        return best;
    }

    static float FootY(GameObject flight, float fallback)
    {
        if (flight == null) return fallback;
        float min = float.MaxValue;
        foreach (var r in flight.GetComponentsInChildren<Renderer>())
        {
            if (r.GetComponentInParent<Camera>() != null) continue;
            min = Mathf.Min(min, r.bounds.min.y);
        }
        return min == float.MaxValue ? fallback : min;
    }

    internal static void AddCollider(GameObject go)
    {
        if (go == null) return;
        MeshFilter pick = null;
        foreach (var f in go.GetComponentsInChildren<MeshFilter>())
            if (f.name.EndsWith("_LOD1")) pick = f;
        if (pick != null) { pick.gameObject.AddComponent<MeshCollider>(); return; }
        foreach (var f in go.GetComponentsInChildren<MeshFilter>())
            if (!f.name.Contains("_LOD")) f.gameObject.AddComponent<MeshCollider>();
    }

    static readonly Color FogColor = new Color(0.93f, 0.74f, 0.60f);

    [MenuItem("Tools/Dragon Flight/Apply Lighting")]
    static void ApplyLighting()
    {
        SetupAtmosphere(CreateMaterials());
        BuildSky.Refresh();
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Debug.Log("[Dragon Flight] Свет и туман обновлены. Сохраните сцену (Ctrl+S).");
    }

    static void SetupAtmosphere(Dictionary<string, Material> mats)
    {
        // Вечер: низкое тёплое солнце впереди справа по трассе, туман в цвет неба у горизонта
        RenderSettings.skybox = mats["Sky"];
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = FogColor;
        RenderSettings.fogDensity = 0.0007f;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.45f, 0.46f, 0.60f);
        RenderSettings.ambientEquatorColor = new Color(0.62f, 0.50f, 0.46f);
        RenderSettings.ambientGroundColor = new Color(0.20f, 0.17f, 0.18f);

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
        sun.transform.rotation = Quaternion.Euler(9f, 200f, 0f);
        sun.color = new Color(1f, 0.66f, 0.42f);
        sun.intensity = 1.25f;
        sun.shadows = LightShadows.Soft;
        RenderSettings.sun = sun;

        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
        {
            Undo.RecordObject(urp, "Shadow distance");
            urp.shadowDistance = 250f;
            // Воде нужны текстуры глубины и непрозрачной сцены
            urp.supportsCameraDepthTexture = true;
            urp.supportsCameraOpaqueTexture = true;
            var so = new SerializedObject(urp);
            var down = so.FindProperty("m_OpaqueDownsampling");
            if (down != null) down.intValue = 1;   // половинное разрешение
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(urp);

            // Без отдельного прохода глубины, иначе URP рисует скалы дважды
            var list = so.FindProperty("m_RendererDataList");
            for (int i = 0; list != null && i < list.arraySize; i++)
            {
                var rd = list.GetArrayElementAtIndex(i).objectReferenceValue;
                if (rd == null) continue;
                var rso = new SerializedObject(rd);
                var priming = rso.FindProperty("m_DepthPrimingMode");
                if (priming != null) priming.intValue = 0;    // Disabled
                var copy = rso.FindProperty("m_CopyDepthMode");
                if (copy != null) copy.intValue = 0;          // After Opaques
                rso.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(rd);
            }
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

    static float FlightDuration(SplineContainer container) =>
        Mathf.Clamp(container.CalculateLength() / FlightSpeed, 60f, 170f);

    // Меняет только скорость полёта, без пересборки уровня
    [MenuItem("Tools/Dragon Flight/Apply Flight Speed")]
    static void ApplyFlightSpeed()
    {
        var flight = GameObject.Find("Flight");
        var anim = flight != null ? flight.GetComponent<SplineAnimate>() : null;
        if (anim == null || anim.Container == null) { Debug.LogError("[Dragon Flight] Нет Flight с SplineAnimate — запустите Build Level"); return; }
        Undo.RecordObject(anim, "Flight speed");
        anim.Duration = FlightDuration(anim.Container);
        EditorUtility.SetDirty(anim);
        EditorSceneManager.MarkSceneDirty(flight.scene);
        Debug.Log($"[Dragon Flight] Скорость {FlightSpeed} м/с, полёт {anim.Duration:F0} с");
    }

    static GameObject SetupFlight(SplineContainer container)
    {
        var flight = GameObject.Find("Flight");
        if (flight == null)
        {
            Debug.LogWarning("[Dragon Flight] Объект Flight не найден: трасса создана, но дракон к ней не привязан.");
            return null;
        }
        var anim = flight.GetComponent<SplineAnimate>();
        if (anim == null) anim = Undo.AddComponent<SplineAnimate>(flight);
        Undo.RecordObject(anim, "Flight path");
        anim.Container = container;
        anim.Duration = FlightDuration(container);
        anim.Alignment = SplineAnimate.AlignmentMode.None;    // поворачивает FaceAlongPath
        if (flight.GetComponent<FaceAlongPath>() == null) Undo.AddComponent<FaceAlongPath>(flight);
        var tracker = flight.GetComponent<FlightTracker>();
        if (tracker == null) tracker = Undo.AddComponent<FlightTracker>(flight);
        anim.Loop = SplineAnimate.LoopMode.Once;
        anim.Easing = SplineAnimate.EasingMode.EaseInOut;
        anim.StartOffset = 0f;
        anim.PlayOnAwake = true;

        Undo.RecordObject(flight.transform, "Flight start");
        flight.transform.position = Path[0];
        flight.transform.rotation = Quaternion.LookRotation(Path[1] - Path[0], Vector3.up);

        var rider = TransformUtils.FindDeep(flight.transform, "Rider");
        if (rider != null && rider.parent != flight.transform)
            Undo.SetTransformParent(rider, flight.transform, "Move Rider to Flight");
        if (rider != null)
        {
            Undo.RecordObject(rider, "Level rider");
            var e = rider.localEulerAngles;
            rider.localRotation = Quaternion.Euler(e.x, e.y, 0f);
        }

        var cam = Camera.main != null ? Camera.main : Object.FindFirstObjectByType<Camera>();
        if (cam != null && cam.transform.IsChildOf(flight.transform))
        {
            var ct = cam.transform;
            // Седло CameraOffset создаётся один раз, потом не трогаем, чтобы не сбить посадку
            var seat = TransformUtils.FindDeep(flight.transform, "CameraOffset");
            if (seat == null)
            {
                var seatGo = new GameObject("CameraOffset");
                Undo.RegisterCreatedObjectUndo(seatGo, "Create seat");
                seat = seatGo.transform;
                seat.SetParent(ct.parent != null && ct.IsChildOf(flight.transform) ? ct.parent : flight.transform, false);
                seat.position = ct.position;
                seat.rotation = flight.transform.rotation;
            }
            if (ct.parent != seat) Undo.SetTransformParent(ct, seat, "Camera into seat");
            Undo.RecordObject(ct, "Camera pose");
            ct.localPosition = Vector3.zero;
            ct.localRotation = Quaternion.identity;
            Undo.RecordObject(cam, "Camera near clip");
            cam.nearClipPlane = 0.05f;
            if (cam.GetComponent<VRHeadTracking>() == null) Undo.AddComponent<VRHeadTracking>(cam.gameObject);
        }

        var animator = flight.GetComponentInChildren<Animator>();
        if (animator != null)
        {
            var ctrl = BuildDragonAnimations.Build();
            if (ctrl != null)
            {
                Undo.RecordObject(animator, "Dragon animator");
                animator.runtimeAnimatorController = ctrl;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var driver = animator.GetComponent<DragonFlightAnimator>();
                if (driver == null) driver = Undo.AddComponent<DragonFlightAnimator>(animator.gameObject);
                var dso = new SerializedObject(driver);
                dso.FindProperty("flight").objectReferenceValue = tracker;
                dso.ApplyModifiedPropertiesWithoutUndo();
            }
        }
        return flight;
    }

    const string MusicDir = "Assets/Audio/Music";
    const string WindSfxDir = "Assets/Vefects/Wind VFX URP/SFX/";

    // Музыка (первый трек из Assets/Audio/Music) и ветер из пакета Vefects
    [MenuItem("Tools/Dragon Flight/Setup Audio")]
    static void SetupAudioMenu()
    {
        SetupAudio(GameObject.Find("Flight"));
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
    }

    static void SetupAudio(GameObject flight)
    {
        if (flight == null) return;
        if (flight.GetComponent<FlightTracker>() == null) Undo.AddComponent<FlightTracker>(flight);
        var audio = flight.GetComponent<DragonAudio>();
        if (audio == null) audio = Undo.AddComponent<DragonAudio>(flight);

        var so = new SerializedObject(audio);
        if (AssetDatabase.IsValidFolder(MusicDir))
        {
            // Первый трек по алфавиту, играет с начала
            var paths = new List<string>();
            foreach (string guid in AssetDatabase.FindAssets("t:AudioClip", new[] { MusicDir }))
                paths.Add(AssetDatabase.GUIDToAssetPath(guid));
            paths.Sort(System.StringComparer.Ordinal);
            if (paths.Count > 0)
            {
                so.FindProperty("music").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>(paths[0]);
                so.FindProperty("musicStartTime").floatValue = 0f;
            }
        }
        so.FindProperty("windBed").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<AudioClip>(WindSfxDir + "SFX_Vefects_Wind_VFX_Wind_Environmental_Loop_01.wav");
        so.FindProperty("windGusts").objectReferenceValue =
            AssetDatabase.LoadAssetAtPath<AudioClip>(WindSfxDir + "SFX_Vefects_Wind_VFX_Wind_Loop_01.wav");
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(audio);
    }

    static void SetupCapsule(GameObject root, GameObject flight)
    {
        if (flight == null) return;
        var go = Child(root, "CapsuleMotion");
        var motion = go.AddComponent<DragonFlightMotion>();
        var so = new SerializedObject(motion);
        so.FindProperty("flight").objectReferenceValue = flight.GetComponent<FlightTracker>();
        so.FindProperty("splineAnimate").objectReferenceValue = flight.GetComponent<SplineAnimate>();
        so.ApplyModifiedPropertiesWithoutUndo();

        // SimpleController из плагина заменён скриптом DragonFlightMotion
        foreach (var sc in Object.FindObjectsByType<Futurift.SimpleController>(FindObjectsSortMode.None))
            sc.enabled = false;
    }

    // Выключает (не удаляет) грейбокс: кубы, плоскость и старую трассу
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

    // Постобработка: тонмаппинг, немного контраста и виньетка
    static void SetupPost(GameObject root)
    {
        string path = MatDir + "DragonPost.asset";
        AssetDatabase.DeleteAsset(path);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, path);

        var tone = profile.Add<Tonemapping>(true);
        tone.mode.Override(TonemappingMode.Neutral);
        var color = profile.Add<ColorAdjustments>(true);
        color.postExposure.Override(0.1f);
        color.contrast.Override(8f);
        color.saturation.Override(6f);
        var wb = profile.Add<WhiteBalance>(true);
        wb.temperature.Override(5f);
        var vig = profile.Add<Vignette>(true);
        vig.intensity.Override(0.15f);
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

    internal static GameObject Place(string model, GameObject parent, Vector3 pos, float scale, float yaw, Dictionary<string, Material> mats)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Imp + "Models/" + model + ".fbx");
        if (prefab == null)
        {
            Debug.LogError($"[Dragon Flight] Нет модели {Imp}Models/{model}.fbx");
            return null;
        }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent.transform);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.Euler(0, yaw, 0) * prefab.transform.rotation;
        go.transform.localScale = prefab.transform.localScale * scale;
        foreach (var t in go.GetComponentsInChildren<Transform>()) t.gameObject.isStatic = true;
        foreach (var r in go.GetComponentsInChildren<Renderer>())
        {
            var m = MatFor(r.name, mats);
            var shared = r.sharedMaterials;
            for (int i = 0; i < shared.Length; i++) shared[i] = m;
            r.sharedMaterials = shared;
        }
        var lg = go.GetComponent<LODGroup>();
        if (lg != null)
        {
            var lods = lg.GetLODs();
            float[] h = { 0.50f, 0.15f, 0.004f };
            for (int i = 0; i < lods.Length; i++) lods[i].screenRelativeTransitionHeight = h[Mathf.Min(i, 2)];
            lg.SetLODs(lods);
        }
        else
        {
            // Без готовых LOD: просто не рисуем совсем маленький на экране объект
            lg = go.AddComponent<LODGroup>();
            float cull = model.Contains("Tree") ? 0.025f : 0.003f;
            lg.SetLODs(new[] { new LOD(cull, go.GetComponentsInChildren<Renderer>()) });
            lg.RecalculateBounds();
        }
        return go;
    }

    static Material MatFor(string rendererName, Dictionary<string, Material> mats)
    {
        foreach (var key in new[] { "SeaStack", "BigRock", "CliffA", "CliffB", "LowPolyTree" })
            if (rendererName.StartsWith(key)) return mats[key];
        if (rendererName.StartsWith("Trunk")) return mats["Bark"];
        if (rendererName.StartsWith("Leaves")) return mats["Leaves"];
        return mats["SeaStack"];
    }

    // ---------- Импорт и материалы ----------

    static void ConfigureImports()
    {
        AssetDatabase.Refresh();
        foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Imp + "Textures" }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            if (AssetImporter.GetAtPath(p) is not TextureImporter ti) continue;
            bool normal = p.Contains("_Normal"), ao = p.Contains("_AO");
            bool cutout = p.Contains("Leaves_Albedo") || p.Contains("LowPolyTree");
            var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            bool srgb = !(normal || ao);
            if (ti.textureType == type && ti.sRGBTexture == srgb && ti.alphaIsTransparency == cutout &&
                ti.anisoLevel == 4 && ti.maxTextureSize == 2048) continue;
            ti.textureType = type;
            ti.sRGBTexture = srgb;
            ti.alphaIsTransparency = cutout;
            ti.mipmapEnabled = true;
            ti.anisoLevel = 4;
            ti.maxTextureSize = 2048;
            ti.textureCompression = TextureImporterCompression.Compressed;
            ti.SaveAndReimport();
        }
        if (AssetImporter.GetAtPath(WaterTexDir + "Water_Normal.png") is TextureImporter wn &&
            wn.textureType != TextureImporterType.NormalMap)
        {
            wn.textureType = TextureImporterType.NormalMap;
            wn.anisoLevel = 8;
            wn.SaveAndReimport();
        }
        if (AssetImporter.GetAtPath(WaterTexDir + "Water_Foam.png") is TextureImporter wf && wf.sRGBTexture)
        {
            wf.sRGBTexture = false;
            wf.SaveAndReimport();
        }
        foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { Imp + "Models" }))
        {
            string p = AssetDatabase.GUIDToAssetPath(guid);
            if (AssetImporter.GetAtPath(p) is not ModelImporter mi) continue;
            if (mi.materialImportMode == ModelImporterMaterialImportMode.None && !mi.importAnimation) continue;
            mi.materialImportMode = ModelImporterMaterialImportMode.None;
            mi.importCameras = false;
            mi.importLights = false;
            mi.importAnimation = false;
            mi.animationType = ModelImporterAnimationType.None;
            mi.SaveAndReimport();
        }
    }

    internal static Dictionary<string, Material> CreateMaterials()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Environment/Materials")) AssetDatabase.CreateFolder("Assets/Environment", "Materials");
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        var d = new Dictionary<string, Material>
        {
            ["SeaStack"] = RockMat("Rock_SeaStack", lit, "SeaStack", true, new Color(1f, 0.98f, 0.95f)),
            ["BigRock"] = RockMat("Rock_BigRock", lit, "BigRock", true, Color.white),
            ["CliffA"] = RockMat("Rock_CliffA", lit, "CliffA", false, Color.white),
            ["CliffB"] = RockMat("Rock_CliffB", lit, "CliffB", false, Color.white),
            ["Bark"] = TexMat("Tree_Bark", lit, "Bark_Albedo", "Bark_Normal", false),
            ["Leaves"] = TexMat("Tree_Leaves", lit, "Leaves_Albedo", "Leaves_Normal", true),
            ["LowPolyTree"] = TexMat("Tree_LowPoly", lit, "LowPolyTree", null, true),
        };

        var waterShader = Shader.Find("Dragon/GerstnerWater");
        if (waterShader == null) Debug.LogError("[Dragon Flight] Шейдер Dragon/GerstnerWater не найден или не скомпилировался");
        d["Ocean"] = LoadOrCreate("Env_Ocean", waterShader != null ? waterShader : lit);
        var waterNormal = AssetDatabase.LoadAssetAtPath<Texture2D>(WaterTexDir + "Water_Normal.png");
        var waterFoam = AssetDatabase.LoadAssetAtPath<Texture2D>(WaterTexDir + "Water_Foam.png");
        if (d["Ocean"].HasProperty("_NormalMap")) d["Ocean"].SetTexture("_NormalMap", waterNormal);
        if (d["Ocean"].HasProperty("_FoamTex")) d["Ocean"].SetTexture("_FoamTex", waterFoam);
        // Мягче рябь и блик: в шлеме мелкие искры мерцают
        if (d["Ocean"].HasProperty("_NormalScale")) d["Ocean"].SetFloat("_NormalScale", 0.35f);
        if (d["Ocean"].HasProperty("_NormalTiling")) d["Ocean"].SetFloat("_NormalTiling", 22f);
        if (d["Ocean"].HasProperty("_SpecularStrength")) d["Ocean"].SetFloat("_SpecularStrength", 0.8f);
        if (d["Ocean"].HasProperty("_Smoothness")) d["Ocean"].SetFloat("_Smoothness", 0.86f);
        EditorUtility.SetDirty(d["Ocean"]);

        string skyPath = MatDir + "Env_Sky.mat";
        var sky = AssetDatabase.LoadAssetAtPath<Material>(skyPath);
        if (sky == null)
        {
            sky = new Material(Shader.Find("Skybox/Procedural"));
            AssetDatabase.CreateAsset(sky, skyPath);
        }
        // Закатное небо, низ в цвет тумана, чтобы у горизонта не было полосы
        sky.SetFloat("_SunSize", 0.05f);
        sky.SetFloat("_SunSizeConvergence", 5f);
        sky.SetFloat("_AtmosphereThickness", 1.5f);
        sky.SetColor("_SkyTint", new Color(0.45f, 0.45f, 0.60f));
        sky.SetColor("_GroundColor", FogColor);
        sky.SetFloat("_Exposure", 1.2f);
        d["Sky"] = sky;

        AssetDatabase.SaveAssets();
        return d;
    }

    static Texture2D Tex(string name) =>
        name == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(Imp + "Textures/" + name + ".png");

    static Material RockMat(string name, Shader lit, string prefix, bool hasAO, Color tint)
    {
        var m = TexMat(name, lit, prefix + "_Albedo", prefix + "_Normal", false);
        m.SetColor("_BaseColor", tint);
        m.SetFloat("_Smoothness", 0.12f);
        if (hasAO && Tex(prefix + "_AO") is { } ao)
        {
            m.SetTexture("_OcclusionMap", ao);
            m.SetFloat("_OcclusionStrength", 1f);
            m.EnableKeyword("_OCCLUSIONMAP");
        }
        // Детальная нормаль: та же карта, повторённая 6 раз, чтобы вблизи скалы не были мыльными
        if (Tex(prefix + "_Normal") is { } n)
        {
            m.SetTexture("_DetailNormalMap", n);
            m.SetFloat("_DetailNormalMapScale", 0.6f);
            m.SetTextureScale("_DetailAlbedoMap", new Vector2(6f, 6f));
            m.SetTextureScale("_DetailNormalMap", new Vector2(6f, 6f));
            m.EnableKeyword("_DETAIL_MULX2");
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material TexMat(string name, Shader lit, string albedo, string normal, bool cutout)
    {
        var m = LoadOrCreate(name, lit);
        m.SetColor("_BaseColor", Color.white);
        m.SetTexture("_BaseMap", Tex(albedo));
        m.SetFloat("_Smoothness", 0.08f);
        m.SetFloat("_Metallic", 0f);
        if (Tex(normal) is { } n)
        {
            m.SetTexture("_BumpMap", n);
            m.SetFloat("_BumpScale", 1f);
            m.EnableKeyword("_NORMALMAP");
        }
        if (cutout)
        {
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.45f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_Cull", 0f);   // листья видны с обеих сторон
            m.SetOverrideTag("RenderType", "TransparentCutout");
            m.renderQueue = (int)RenderQueue.AlphaTest;
        }
        m.enableInstancing = true;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material LoadOrCreate(string name, Shader shader)
    {
        string path = MatDir + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null || m.shader != shader)
        {
            if (m != null) AssetDatabase.DeleteAsset(path);
            m = new Material(shader);
            AssetDatabase.CreateAsset(m, path);
        }
        m.enableInstancing = true;
        return m;
    }

    // ---------- Утилиты ----------

    static Bounds WorldBounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static Vector2 XZ(Vector3 p) => new(p.x, p.z);

    static bool Overlaps(List<(Vector2 c, float r)> occupied, Vector2 c, float r)
    {
        foreach (var o in occupied)
            if (Vector2.Distance(o.c, c) < (o.r + r) * 0.85f) return true;
        return false;
    }

    static GameObject Child(GameObject parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent.transform);
        return go;
    }

    static float Rand(System.Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);

    internal static float MinHorizontalDistance(List<Vector3> samples, Vector3 p)
    {
        float best = float.MaxValue;
        foreach (var s in samples)
            best = Mathf.Min(best, Vector2.Distance(new Vector2(s.x, s.z), new Vector2(p.x, p.z)));
        return best;
    }

    internal static float MinDistance(List<Vector3> samples, Vector3 p)
    {
        float best = float.MaxValue;
        foreach (var s in samples) best = Mathf.Min(best, Vector3.Distance(s, p));
        return best;
    }
}
#endif
