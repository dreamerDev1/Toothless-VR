#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Splines;
using UnityEngine.UI;

// Tools → Dragon Flight → Build Game: руки игрока, меню, затемнение, свободный полёт и объект Game.
// Повторный запуск пересоздаёт всё это. Build Level вызывает этот шаг сам.
public static class BuildGame
{
    const string MatDir = "Assets/Environment/Materials/";
    const string HandsDir = "Assets/Samples/XR Hands/1.10.0/HandVisualizer/Models/";

    [MenuItem("Tools/Dragon Flight/Build Game")]
    public static void Build()
    {
        var flight = GameObject.Find("Flight");
        Transform seat = flight != null ? TransformUtils.FindDeep(flight.transform, "CameraOffset") : null;
        var cam = seat != null ? seat.GetComponentInChildren<Camera>() : null;
        if (cam == null)
        {
            Debug.LogError("[Game] Нет Flight/CameraOffset/Camera — сначала Build Level");
            return;
        }
        var head = cam.GetComponent<VRHeadTracking>();

        // Полёт: маршрут не стартует сам, его запускает GameFlow
        var route = flight.GetComponent<SplineAnimate>();
        Undo.RecordObject(route, "Route");
        route.PlayOnAwake = false;

        var steering = GetOrAdd<SteeringInput>(flight);
        var free = GetOrAdd<FreeFlightController>(flight);
        free.enabled = false;
        SetRef(free, "input", steering);
        var freeSo = new SerializedObject(free);
        freeSo.FindProperty("boostSpeed").floatValue = 40f;
        freeSo.ApplyModifiedPropertiesWithoutUndo();

        // Руки
        foreach (string name in new[] { "LeftHand", "RightHand" })
        {
            Transform old = seat.Find(name);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        }
        var skin = GetMaterial("Hand_Skin", Shader.Find("Universal Render Pipeline/Lit"));
        skin.SetColor("_BaseColor", new Color(0.85f, 0.66f, 0.55f));
        skin.SetFloat("_Smoothness", 0.35f);
        CreateHand(seat, true, head, steering, skin);
        CreateHand(seat, false, head, steering, skin);

        // Затемнение перед глазами
        Transform oldFade = cam.transform.Find("ScreenFade");
        if (oldFade != null) Undo.DestroyObjectImmediate(oldFade.gameObject);
        var fadeGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Undo.RegisterCreatedObjectUndo(fadeGo, "Fade");
        fadeGo.name = "ScreenFade";
        Object.DestroyImmediate(fadeGo.GetComponent<Collider>());
        fadeGo.transform.SetParent(cam.transform, false);
        fadeGo.transform.localPosition = new Vector3(0f, 0f, 0.12f);
        var fadeRenderer = fadeGo.GetComponent<MeshRenderer>();
        fadeRenderer.sharedMaterial = GetMaterial("ScreenFade", Shader.Find("Dragon/ScreenFade"));
        fadeRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        fadeRenderer.receiveShadows = false;
        var fade = fadeGo.AddComponent<ScreenFade>();

        // Меню
        Transform oldMenu = seat.Find("Menu");
        if (oldMenu != null) Undo.DestroyObjectImmediate(oldMenu.gameObject);
        var menu = CreateMenu(seat, cam, head);

        // Ход игры
        var oldGame = GameObject.Find("Game");
        if (oldGame != null) Undo.DestroyObjectImmediate(oldGame);
        var game = new GameObject("Game");
        Undo.RegisterCreatedObjectUndo(game, "Game");
        var flow = game.AddComponent<GameFlow>();
        SetRef(flow, "flight", flight.transform);
        SetRef(flow, "route", route);
        SetRef(flow, "faceAlongPath", flight.GetComponent<FaceAlongPath>());
        SetRef(flow, "freeFlight", free);
        SetRef(flow, "tracker", flight.GetComponent<FlightTracker>());
        SetRef(flow, "dragonAudio", flight.GetComponent<DragonAudio>());
        SetRef(flow, "capsule", Object.FindAnyObjectByType<DragonFlightMotion>());
        SetRef(flow, "head", head);
        SetRef(flow, "steering", steering);
        SetRef(flow, "menu", menu);
        SetRef(flow, "fade", fade);

        EditorSceneManager.MarkSceneDirty(flight.scene);
        Debug.Log("[Game] Руки, меню, затемнение и свободный полёт готовы. Сохраните сцену (Ctrl+S).");
    }

    static void CreateHand(Transform seat, bool left, VRHeadTracking head, SteeringInput steering, Material skin)
    {
        string file = left ? "LeftHand" : "RightHand";
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(HandsDir + file + ".fbx");
        if (model == null)
        {
            Debug.LogError($"[Game] Нет модели {HandsDir}{file}.fbx — импортируйте пример HandVisualizer из XR Hands");
            return;
        }
        var hand = (GameObject)PrefabUtility.InstantiatePrefab(model, seat);
        Undo.RegisterCreatedObjectUndo(hand, "Hand");
        hand.name = file;
        hand.transform.localPosition = Vector3.zero;
        hand.transform.localRotation = Quaternion.identity;
        foreach (var r in hand.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            r.sharedMaterial = skin;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.updateWhenOffscreen = true;
        }
        var script = hand.AddComponent<PlayerHand>();
        var so = new SerializedObject(script);
        so.FindProperty("isLeft").boolValue = left;
        so.FindProperty("head").objectReferenceValue = head;
        so.FindProperty("steering").objectReferenceValue = steering;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static GameMenu CreateMenu(Transform seat, Camera cam, VRHeadTracking head)
    {
        var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        var root = new GameObject("Menu", typeof(RectTransform), typeof(Canvas));
        Undo.RegisterCreatedObjectUndo(root, "Menu");
        root.transform.SetParent(seat, false);
        var rect = root.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(900f, 700f);
        rect.localPosition = new Vector3(0f, -0.05f, 1.5f);
        rect.localRotation = Quaternion.identity;
        rect.localScale = Vector3.one * 0.001f;   // 900 единиц = 0.9 м
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = cam;

        var background = Panel(root.transform, "Background", Vector2.zero, new Vector2(900f, 700f), new Color(0.05f, 0.06f, 0.08f, 0.75f));
        background.raycastTarget = false;
        Label(root.transform, "Title", "Полёт на Беззубике", font, 64, new Vector2(0f, 220f), new Vector2(860f, 120f));

        var routeButton = Button(root.transform, "RouteButton", "Полёт по маршруту", font, new Vector2(0f, 60f));
        var freeButton = Button(root.transform, "FreeButton", "Свободный полёт", font, new Vector2(0f, -80f));
        var quitButton = Button(root.transform, "QuitButton", "Выход", font, new Vector2(0f, -220f));

        var hint = Label(root.transform, "Hint", "Наведи луч и нажми курок", font, 30, new Vector2(0f, -320f), new Vector2(860f, 50f));
        hint.color = new Color(0.8f, 0.85f, 0.9f, 0.8f);

        // Луч из контроллера
        var rayGo = new GameObject("Ray");
        rayGo.transform.SetParent(seat, false);
        var ray = rayGo.AddComponent<LineRenderer>();
        ray.positionCount = 2;
        ray.useWorldSpace = true;
        ray.startWidth = 0.006f;
        ray.endWidth = 0.003f;
        ray.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ray.receiveShadows = false;
        var rayMat = GetMaterial("MenuRay", Shader.Find("Universal Render Pipeline/Unlit"));
        rayMat.SetColor("_BaseColor", new Color(0.6f, 0.85f, 1f));
        ray.sharedMaterial = rayMat;
        ray.enabled = false;
        rayGo.transform.SetParent(root.transform, true);

        var menu = root.AddComponent<GameMenu>();
        SetRef(menu, "head", head);
        SetRef(menu, "routeButton", routeButton);
        SetRef(menu, "freeButton", freeButton);
        SetRef(menu, "quitButton", quitButton);
        SetRef(menu, "ray", ray);
        return menu;
    }

    static Collider Button(Transform parent, string name, string text, Font font, Vector2 position)
    {
        var image = Panel(parent, name, position, new Vector2(620f, 110f), new Color(0.12f, 0.14f, 0.18f, 0.9f));
        var box = image.gameObject.AddComponent<BoxCollider>();
        box.size = new Vector3(620f, 110f, 20f);
        Label(image.transform, "Text", text, font, 48, Vector2.zero, new Vector2(600f, 100f));
        return box;
    }

    static Image Panel(Transform parent, string name, Vector2 position, Vector2 size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rect = go.GetComponent<RectTransform>();
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        var image = go.GetComponent<Image>();
        image.color = color;
        return image;
    }

    static Text Label(Transform parent, string name, string text, Font font, int fontSize, Vector2 position, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var rect = go.GetComponent<RectTransform>();
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        var label = go.GetComponent<Text>();
        label.text = text;
        label.font = font;
        label.fontSize = fontSize;
        label.alignment = TextAnchor.MiddleCenter;
        label.color = Color.white;
        label.raycastTarget = false;
        return label;
    }

    static T GetOrAdd<T>(GameObject go) where T : Component
    {
        var c = go.GetComponent<T>();
        return c != null ? c : Undo.AddComponent<T>(go);
    }

    static void SetRef(Object target, string field, Object value)
    {
        var so = new SerializedObject(target);
        so.FindProperty(field).objectReferenceValue = value;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static Material GetMaterial(string name, Shader shader)
    {
        string path = MatDir + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(shader);
            AssetDatabase.CreateAsset(m, path);
        }
        else if (m.shader != shader) m.shader = shader;
        EditorUtility.SetDirty(m);
        return m;
    }
}
#endif
