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
    const string UiDir = "Assets/Environment/UI/";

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
        // Область полёта вместе с островом Олух, выше горы
        freeSo.FindProperty("areaCenter").vector3Value = new Vector3(80f, 0f, 800f);
        freeSo.FindProperty("areaRadius").floatValue = 1350f;
        freeSo.FindProperty("maxHeight").floatValue = 320f;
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

    // Меню: тёмная доска и три светлые таблички с вырезанным текстом. Картинки и шрифт в Assets/Environment/UI
    static GameMenu CreateMenu(Transform seat, Camera cam, VRHeadTracking head)
    {
        var root = new GameObject("Menu", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        Undo.RegisterCreatedObjectUndo(root, "Menu");
        root.transform.SetParent(seat, false);
        var rect = root.GetComponent<RectTransform>();
        rect.sizeDelta = new Vector2(780f, 600f);
        rect.localPosition = new Vector3(0f, -0.05f, 1.5f);
        rect.localRotation = Quaternion.identity;
        rect.localScale = Vector3.one * 0.001f;   // 780 единиц = 0.78 м
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = cam;
        root.GetComponent<CanvasScaler>().dynamicPixelsPerUnit = 2f;   // чётче текст в шлеме

        Picture(root.transform, "Board", "MenuBoard", Vector2.zero, new Vector2(780f, 600f));

        var font = AssetDatabase.LoadAssetAtPath<Font>(UiDir + "Fonts/RussoOne-Regular.ttf");
        var routeButton = Button(root.transform, "RouteButton", "Полёт по маршруту", font, new Vector2(0f, 150f));
        var freeButton = Button(root.transform, "FreeButton", "Свободный полёт", font, new Vector2(0f, 0f));
        var quitButton = Button(root.transform, "QuitButton", "Выход", font, new Vector2(0f, -150f));

        var menu = root.AddComponent<GameMenu>();
        SetRef(menu, "head", head);
        SetRef(menu, "routeButton", routeButton);
        SetRef(menu, "freeButton", freeButton);
        SetRef(menu, "quitButton", quitButton);
        return menu;
    }

    static Collider Button(Transform parent, string name, string text, Font font, Vector2 position)
    {
        var size = new Vector2(620f, 115f);
        var image = Picture(parent, name, "MenuButton", position, size);
        var box = image.gameObject.AddComponent<BoxCollider>();
        box.size = new Vector3(size.x, size.y, 20f);

        var go = new GameObject("Text", typeof(RectTransform), typeof(Text), typeof(Shadow));
        go.transform.SetParent(image.transform, false);
        go.GetComponent<RectTransform>().sizeDelta = size;
        var label = go.GetComponent<Text>();
        label.text = text;
        label.font = font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        label.fontSize = 50;
        label.alignment = TextAnchor.MiddleCenter;
        // Текст как вырезанный в доске: тёмно-коричневые буквы и светлая кромка снизу
        label.color = new Color(0.28f, 0.15f, 0.08f);
        label.raycastTarget = false;
        var shadow = go.GetComponent<Shadow>();
        shadow.effectColor = new Color(1f, 0.92f, 0.78f, 0.45f);
        shadow.effectDistance = new Vector2(0f, -2f);
        return box;
    }

    static Image Picture(Transform parent, string name, string sprite, Vector2 position, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rect = go.GetComponent<RectTransform>();
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        var image = go.GetComponent<Image>();
        image.sprite = LoadSprite(sprite);
        image.preserveAspect = true;
        image.raycastTarget = false;
        return image;
    }

    // Картинку меню импортируем как спрайт с мипмапами: в шлеме издали она не рябит
    static Sprite LoadSprite(string name)
    {
        string path = UiDir + name + ".png";
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
        {
            Debug.LogError($"[Game] Нет картинки {path}");
            return null;
        }
        if (importer.textureType != TextureImporterType.Sprite || !importer.mipmapEnabled)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.mipmapEnabled = true;
            importer.alphaIsTransparency = true;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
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
