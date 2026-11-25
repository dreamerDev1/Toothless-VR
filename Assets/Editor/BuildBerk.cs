#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Splines;

// Остров Олух в конце трассы: скалистый остров с обрывами, гора, деревня из домиков,
// арена у обрыва, лес и морские столбы вокруг. Build Level вызывает этот шаг сам,
// Tools → Dragon Flight → Build Berk пересобирает только остров.
public static class BuildBerk
{
    const string Dir = "Assets/Environment/Berk/";
    const string RootName = "Berk";

    // Где всё стоит (мировые координаты X, Z)
    public static readonly Vector2 Center = new(200f, 1550f);
    public const float Radius = 420f;                       // с береговыми скалами
    static readonly Vector2 ArenaPos = new(300f, 1290f);
    static readonly Vector2 VillagePos = new(110f, 1400f);
    static readonly Vector2 MountainPos = new(330f, 1730f);
    const float HarborAngle = -135f;                        // бухта на юго-западе, градусы

    const float TerrainSize = 1100f;
    const float TerrainHeight = 320f;
    const float SeaBed = -20f;
    const float ArenaScale = 2.4f;
    const float RouteClearance = 35f;                       // м от трассы до земли и скал

    static float _arenaGround;

    [MenuItem("Tools/Dragon Flight/Build Berk")]
    static void BuildMenu()
    {
        var level = GameObject.Find("DragonLevel");
        var path = level != null ? level.transform.Find("FlightPath") : null;
        var container = path != null ? path.GetComponent<SplineContainer>() : null;
        if (container == null)
        {
            Debug.LogError("[Berk] Нет DragonLevel/FlightPath — сначала Build Level");
            return;
        }
        var samples = new List<Vector3>();
        for (int i = 0; i <= 400; i++) samples.Add((Vector3)container.EvaluatePosition(i / 400f));
        Build(level, samples, BuildDragonLevel.CreateMaterials());
        EditorSceneManager.MarkSceneDirty(level.scene);
    }

    public static void Build(GameObject level, List<Vector3> route, Dictionary<string, Material> mats)
    {
        var old = level.transform.Find(RootName);
        if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        var root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Berk");
        root.transform.SetParent(level.transform, false);

        if (!AssetDatabase.IsValidFolder(Dir + "Materials")) AssetDatabase.CreateFolder(Dir.TrimEnd('/'), "Materials");
        var rng = new System.Random(21);
        var terrain = CreateTerrain(root, route);
        var arena = PlaceArena(root, terrain);
        var houses = PlaceVillage(root, terrain, rng);
        Paint(terrain, houses);
        PlaceShoreRocks(root, route, mats, rng);
        PlaceForest(root, terrain, route, houses, mats, rng);

        Debug.Log($"[Berk] Остров готов: {houses.Count} домов, арена {(arena != null ? "есть" : "нет")}.");
    }

    // ---------- Рельеф ----------

    static float Fbm(float x, float z, float freq, int octaves, float seed)
    {
        float sum = 0f, amp = 1f, norm = 0f;
        for (int i = 0; i < octaves; i++)
        {
            sum += amp * (Mathf.PerlinNoise(x * freq + seed, z * freq + seed * 1.7f) * 2f - 1f);
            norm += amp;
            amp *= 0.5f;
            freq *= 2f;
        }
        return sum / norm;
    }

    static float Smooth(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    static float Gauss(Vector2 p, Vector2 c, float sigma) => Mathf.Exp(-(p - c).sqrMagnitude / (2f * sigma * sigma));

    // Расстояние от центра до берега в данном направлении
    static float ShoreRadius(float angleDeg)
    {
        float a = angleDeg * Mathf.Deg2Rad;
        float r = 355f + 30f * Mathf.Sin(a * 3f + 1.3f) + 18f * Mathf.Sin(a * 7f + 0.4f) + 10f * Mathf.Sin(a * 13f + 2.1f);
        r -= 120f * Mathf.Exp(-Mathf.Pow(Mathf.DeltaAngle(angleDeg, HarborAngle) / 22f, 2f));

        // Арене нужен запас суши до обрыва
        Vector2 toArena = ArenaPos - Center;
        float arenaAngle = Mathf.Atan2(toArena.y, toArena.x) * Mathf.Rad2Deg;
        float need = toArena.magnitude + 85f;
        float k = Mathf.Exp(-Mathf.Pow(Mathf.DeltaAngle(angleDeg, arenaAngle) / 30f, 2f));
        return Mathf.Max(r, Mathf.Lerp(r, need, k));
    }

    // Высота суши без арены и трассы
    static float LandHeight(Vector2 p)
    {
        Vector2 d = p - Center;
        float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
        float shore = ShoreRadius(angle);
        float r = d.magnitude;
        float inland = Smooth(1f - r / shore);

        float plateau = 55f + 35f * inland + 14f * Fbm(p.x, p.y, 0.006f, 4, 11f);
        // Деревня на пологом склоне к гавани
        float village = Gauss(p, VillagePos, 95f);
        plateau = Mathf.Lerp(plateau, 52f + 30f * inland, village * 0.7f);
        // Гора с неровным гребнем
        float mountain = Gauss(p, MountainPos, 130f) * (165f + 40f * Fbm(p.x, p.y, 0.012f, 3, 23f));

        // Обрыв: от морского дна до верха на полосе около 40 м
        float land = Smooth((shore + 8f - r) / 43f);
        return Mathf.Lerp(SeaBed, plateau + mountain, land);
    }

    static float Height(Vector2 p, List<Vector3> route)
    {
        float y = LandHeight(p);

        // Площадка под арену и яма внутри неё
        float a = Vector2.Distance(p, ArenaPos);
        y = Mathf.Lerp(y, _arenaGround, Smooth((75f - a) / 25f));
        float pitFloor = _arenaGround - (1.3f + 1.6f) * ArenaScale;
        y = Mathf.Lerp(y, pitFloor, Smooth((10f * ArenaScale - a) / (2f * ArenaScale)));

        // Трасса всегда выше земли
        foreach (var s in route)
        {
            float h = Vector2.Distance(p, new Vector2(s.x, s.z));
            if (h < 50f) y = Mathf.Min(y, s.y - RouteClearance - h * 0.3f);
        }
        return y;
    }

    static Terrain CreateTerrain(GameObject root, List<Vector3> route)
    {
        _arenaGround = LandHeight(ArenaPos);

        // Только точки трассы над островом, чтобы не перебирать все
        var near = new List<Vector3>();
        foreach (var s in route)
            if (Vector2.Distance(new Vector2(s.x, s.z), Center) < TerrainSize * 0.75f) near.Add(s);

        // Сначала сохраняем ассет: карты раскраски станут его частью
        AssetDatabase.DeleteAsset(Dir + "BerkTerrain.asset");
        var data = new TerrainData { heightmapResolution = 513 };
        AssetDatabase.CreateAsset(data, Dir + "BerkTerrain.asset");
        data.size = new Vector3(TerrainSize, TerrainHeight, TerrainSize);
        data.alphamapResolution = 512;
        data.baseMapResolution = 512;

        Vector3 origin = new(Center.x - TerrainSize * 0.5f, SeaBed, Center.y - TerrainSize * 0.5f);
        int n = data.heightmapResolution;
        var heights = new float[n, n];
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                var p = new Vector2(origin.x + x / (n - 1f) * TerrainSize, origin.z + z / (n - 1f) * TerrainSize);
                heights[z, x] = Mathf.Clamp01((Height(p, near) - SeaBed) / TerrainHeight);
            }
        data.SetHeights(0, 0, heights);

        data.terrainLayers = new[]
        {
            Layer("Grass", 14f),
            Layer("Rock", 28f),
            Layer("Dirt", 10f),
        };

        var go = Terrain.CreateTerrainGameObject(data);
        Undo.RegisterCreatedObjectUndo(go, "Berk terrain");
        go.name = "Island";
        go.transform.SetParent(root.transform, false);
        go.transform.position = origin;
        go.isStatic = true;
        var terrain = go.GetComponent<Terrain>();
        terrain.materialTemplate = TerrainMaterial();
        terrain.heightmapPixelError = 6f;
        terrain.basemapDistance = 400f;
        terrain.drawInstanced = true;
        terrain.drawTreesAndFoliage = false;
        return terrain;
    }

    // Трава на ровном, камень на крутом и у воды, утоптанная земля у домов и вокруг арены
    static void Paint(Terrain terrain, List<Vector3> houses)
    {
        var data = terrain.terrainData;
        Vector3 origin = terrain.transform.position;
        int n = data.alphamapResolution;
        var maps = new float[n, n, 3];
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
            {
                float u = x / (n - 1f), v = z / (n - 1f);
                var p = new Vector2(origin.x + u * TerrainSize, origin.z + v * TerrainSize);
                float y = origin.y + data.GetInterpolatedHeight(u, v);
                float steep = data.GetSteepness(u, v);

                float rock = Smooth((steep - 30f) / 12f);
                rock = Mathf.Max(rock, Smooth((6f - y) / 6f));
                rock = Mathf.Max(rock, Smooth((y - 200f) / 30f) * 0.8f);
                float yard = 0f;
                foreach (var h in houses) yard = Mathf.Max(yard, Gauss(p, new Vector2(h.x, h.z), 13f));
                yard *= 0.7f + 0.6f * Mathf.PerlinNoise(p.x * 0.08f, p.y * 0.08f);
                float dirt = Smooth((yard - 0.35f) / 0.25f) + Smooth((60f - Vector2.Distance(p, ArenaPos)) / 15f);
                dirt = Mathf.Clamp01(dirt) * (1f - rock);
                float grass = Mathf.Max(0f, 1f - rock - dirt);

                maps[z, x, 0] = grass;
                maps[z, x, 1] = rock;
                maps[z, x, 2] = dirt;
            }
        data.SetAlphamaps(0, 0, maps);
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
    }

    static TerrainLayer Layer(string name, float tile)
    {
        string path = Dir + "Terrain/" + name + "Layer.terrainlayer";
        var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
        if (layer == null)
        {
            layer = new TerrainLayer();
            AssetDatabase.CreateAsset(layer, path);
        }
        layer.diffuseTexture = LoadTexture(Dir + "Terrain/" + name + "_Albedo.png", false);
        layer.normalMapTexture = LoadTexture(Dir + "Terrain/" + name + "_Normal.png", true);
        layer.tileSize = new Vector2(tile, tile);
        layer.normalScale = 0.8f;
        layer.smoothness = 0.05f;
        EditorUtility.SetDirty(layer);
        return layer;
    }

    static Material TerrainMaterial()
    {
        string path = Dir + "Terrain/BerkTerrain.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Terrain/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        return m;
    }

    static float GroundY(Terrain terrain, Vector2 p) =>
        terrain.SampleHeight(new Vector3(p.x, 0f, p.y)) + terrain.transform.position.y;

    static Vector3 GroundNormal(Terrain terrain, Vector2 p)
    {
        Vector3 local = new Vector3(p.x, 0f, p.y) - terrain.transform.position;
        return terrain.terrainData.GetInterpolatedNormal(local.x / TerrainSize, local.z / TerrainSize);
    }

    // ---------- Арена ----------

    static GameObject PlaceArena(GameObject root, Terrain terrain)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Dir + "Arena/Arena.fbx");
        if (model == null)
        {
            Debug.LogError($"[Berk] Нет модели {Dir}Arena/Arena.fbx");
            return null;
        }
        var arena = (GameObject)PrefabUtility.InstantiatePrefab(model, root.transform);
        arena.name = "Arena";
        arena.transform.localScale = model.transform.localScale * ArenaScale;
        arena.transform.position = new Vector3(ArenaPos.x, _arenaGround - 1.3f * ArenaScale, ArenaPos.y);

        // Ворота смотрят на деревню
        var gate = TransformUtils.FindDeep(arena.transform, "frontGare");
        if (gate != null)
        {
            Vector3 toGate = gate.position - arena.transform.position;
            Vector3 toVillage = new Vector3(VillagePos.x - ArenaPos.x, 0f, VillagePos.y - ArenaPos.y);
            float yaw = Vector3.SignedAngle(new Vector3(toGate.x, 0f, toGate.z), toVillage, Vector3.up);
            arena.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * arena.transform.rotation;
        }

        // Логотип и большая плоская площадка из исходной сцены автора не нужны: землю даёт остров
        foreach (string hidden in new[] { "logo", "arena main.001" })
        {
            var t = TransformUtils.FindDeep(arena.transform, hidden);
            if (t != null) t.gameObject.SetActive(false);
        }

        var materials = new Dictionary<string, Material>
        {
            ["slupki"] = PbrMaterial("ArenaPosts"),
            ["brama"] = PbrMaterial("ArenaGate"),
            ["arena001"] = PbrMaterial("Arena001"),
            ["arena002"] = PbrMaterial("Arena002"),
        };
        foreach (var r in arena.GetComponentsInChildren<Renderer>(true))
        {
            ReplaceMaterials(r, materials);
            // Цепи купола очень детальные: тени от них дорогие и почти не видны
            if (r.name.StartsWith("chain")) r.shadowCastingMode = ShadowCastingMode.Off;
        }
        foreach (var t in arena.GetComponentsInChildren<Transform>(true)) t.gameObject.isStatic = true;

        // Невидимая коробка, чтобы свободный полёт облетал арену
        var bounds = Bounds(arena);
        var blocker = new GameObject("ArenaCollider");
        blocker.transform.SetParent(arena.transform.parent, false);
        blocker.transform.position = bounds.center;
        blocker.AddComponent<BoxCollider>().size = bounds.size;
        return arena;
    }

    // URP Lit с картами цвета, нормалей и металличности (гладкость в альфе)
    static Material PbrMaterial(string name)
    {
        string path = Dir + "Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetTexture("_BaseMap", LoadTexture(Dir + "Arena/" + name + "_Albedo.jpg", false));
        m.SetTexture("_BumpMap", LoadTexture(Dir + "Arena/" + name + "_Normal.png", true));
        m.EnableKeyword("_NORMALMAP");
        m.SetTexture("_MetallicGlossMap", LoadTexture(Dir + "Arena/" + name + "_MetallicSmoothness.png", false, true));
        m.EnableKeyword("_METALLICSPECGLOSSMAP");
        m.SetFloat("_Smoothness", 1f);
        EditorUtility.SetDirty(m);
        return m;
    }

    // ---------- Деревня ----------

    static List<Vector3> PlaceVillage(GameObject root, Terrain terrain, System.Random rng)
    {
        var houses = new List<Vector3>();
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Dir + "House/VikingHouse.fbx");
        if (model == null)
        {
            Debug.LogError($"[Berk] Нет модели {Dir}House/VikingHouse.fbx");
            return houses;
        }
        var parent = new GameObject("Village");
        parent.transform.SetParent(root.transform, false);

        var materials = new Dictionary<string, Material>
        {
            ["Mat_LogDecor"] = TexMaterial("House_LogDecor", "House_LogDecor.jpg"),
            ["Mat_Logs"] = TexMaterial("House_Logs", "House_Logs.jpg"),
            ["Mat_FrontSteps"] = TexMaterial("House_FrontSteps", "House_FrontSteps.jpg"),
            ["Mat_GroundMoss"] = TexMaterial("House_GroundMoss", "House_GroundMoss.png"),
            ["Mat_House"] = TexMaterial("House_Walls", "House_House.jpg"),
            ["Mat_RoofDecors"] = TexMaterial("House_Walls", "House_House.jpg"),
        };
        var house = CombineHouse(model, materials, out Vector3 front);

        // Большой дом вождя выше по склону, остальные вокруг
        Vector2 hallPos = VillagePos + (MountainPos - VillagePos).normalized * 70f;
        TryPlaceHouse(house, front, parent, terrain, hallPos, 1.3f, houses, true);
        for (int i = 0; i < 600 && houses.Count < 26; i++)
        {
            float angle = Rand(rng, 0f, Mathf.PI * 2f);
            float dist = Mathf.Sqrt((float)rng.NextDouble()) * 150f;
            Vector2 p = VillagePos + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * dist;
            TryPlaceHouse(house, front, parent, terrain, p, Rand(rng, 0.75f, 0.95f), houses, false);
        }
        return houses;
    }

    // В модели дома около 60 отдельных частей. Склеиваем их в один меш (по куску на материал),
    // чтобы каждый дом был одним объектом: так гораздо меньше работы процессору
    static (Mesh mesh, Material[] materials) CombineHouse(GameObject model, Dictionary<string, Material> byName, out Vector3 front)
    {
        // Модель в начале координат: её мировые координаты и есть координаты склеенного меша
        var temp = (GameObject)Object.Instantiate(model);
        temp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        var steps = TransformUtils.FindDeep(temp.transform, "Steps_Sides");
        front = steps != null ? steps.GetComponent<Renderer>().bounds.center : Vector3.forward;

        var parts = new Dictionary<Material, List<CombineInstance>>();
        foreach (var r in temp.GetComponentsInChildren<MeshRenderer>())
        {
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            var mats = r.sharedMaterials;
            for (int i = 0; i < mf.sharedMesh.subMeshCount; i++)
            {
                var m = Pick(mats[Mathf.Min(i, mats.Length - 1)], byName);
                if (!parts.TryGetValue(m, out var list)) parts[m] = list = new List<CombineInstance>();
                list.Add(new CombineInstance { mesh = mf.sharedMesh, subMeshIndex = i, transform = r.transform.localToWorldMatrix });
            }
        }
        Object.DestroyImmediate(temp);

        var perMaterial = new List<CombineInstance>();
        var materials = new List<Material>();
        foreach (var pair in parts)
        {
            var part = new Mesh { indexFormat = IndexFormat.UInt32 };
            part.CombineMeshes(pair.Value.ToArray(), true, true);
            perMaterial.Add(new CombineInstance { mesh = part, transform = Matrix4x4.identity });
            materials.Add(pair.Key);
        }
        var mesh = new Mesh { name = "VikingHouse_Combined", indexFormat = IndexFormat.UInt32 };
        mesh.CombineMeshes(perMaterial.ToArray(), false, false);
        foreach (var c in perMaterial) Object.DestroyImmediate(c.mesh);

        string path = Dir + "House/VikingHouse_Combined.asset";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(mesh, path);
        return (mesh, materials.ToArray());
    }

    static void TryPlaceHouse((Mesh mesh, Material[] materials) model, Vector3 front, GameObject parent, Terrain terrain,
                              Vector2 p, float scale, List<Vector3> houses, bool force)
    {
        if (!force)
        {
            if (Vector2.Distance(p, ArenaPos) < 95f) return;
            foreach (var h in houses)
                if (Vector2.Distance(p, new Vector2(h.x, h.z)) < 29f) return;
        }
        Vector3 normal = GroundNormal(terrain, p);
        float y = GroundY(terrain, p);
        if (!force && (Vector3.Angle(normal, Vector3.up) > 17f || y < 12f)) return;

        var house = new GameObject("House", typeof(MeshFilter), typeof(MeshRenderer));
        house.transform.SetParent(parent.transform, false);
        house.GetComponent<MeshFilter>().sharedMesh = model.mesh;
        var renderer = house.GetComponent<MeshRenderer>();
        renderer.sharedMaterials = model.materials;
        house.transform.localScale = Vector3.one * scale;
        house.transform.position = new Vector3(p.x, y + 0.3f * scale, p.y);

        // Крыльцом вниз по склону (на ровном — к гавани)
        Vector3 downhill = new Vector3(normal.x, 0f, normal.z);
        if (downhill.sqrMagnitude < 0.0004f)
            downhill = new Vector3(Mathf.Cos(HarborAngle * Mathf.Deg2Rad), 0f, Mathf.Sin(HarborAngle * Mathf.Deg2Rad));
        float yaw = Vector3.SignedAngle(new Vector3(front.x, 0f, front.z), downhill, Vector3.up);
        house.transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        house.isStatic = true;
        var lod = house.AddComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(0.006f, new Renderer[] { renderer }) });
        lod.RecalculateBounds();
        houses.Add(house.transform.position);
    }

    static Material TexMaterial(string name, string texture)
    {
        string path = Dir + "Materials/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetTexture("_BaseMap", LoadTexture(Dir + "House/" + texture, false));
        m.SetFloat("_Smoothness", 0.15f);
        EditorUtility.SetDirty(m);
        return m;
    }

    // ---------- Скалы у берега и в море ----------

    static void PlaceShoreRocks(GameObject root, List<Vector3> route, Dictionary<string, Material> mats, System.Random rng)
    {
        var parent = new GameObject("ShoreRocks");
        parent.transform.SetParent(root.transform, false);

        // Обломки вдоль обрыва прячут вытянутую текстуру склона и делают берег скалистым
        for (float angle = -180f; angle < 180f; angle += Rand(rng, 6f, 9f))
        {
            if (Mathf.Abs(Mathf.DeltaAngle(angle, HarborAngle)) < 14f) continue;   // вход в гавань свободен
            float shore = ShoreRadius(angle);
            float a = angle * Mathf.Deg2Rad;
            Vector2 p = Center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (shore - Rand(rng, 4f, 16f));
            float top = LandHeight(Center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (shore - 50f));

            double pick = rng.NextDouble();
            string model = pick < 0.45 ? "CliffB" : pick < 0.75 ? "BigRock" : "CliffA";
            float height = model == "CliffA" ? Rand(rng, 30f, 50f) : Mathf.Max(40f, top + Rand(rng, -5f, 20f));
            PlaceRock(parent, model, new Vector3(p.x, Rand(rng, -10f, -4f), p.y), height, route, mats, rng);
        }

        // Морские столбы вокруг острова
        int placed = 0;
        for (int i = 0; i < 200 && placed < 16; i++)
        {
            float angle = Rand(rng, -180f, 180f);
            float a = angle * Mathf.Deg2Rad;
            float dist = ShoreRadius(angle) + Rand(rng, 45f, 220f);
            Vector2 p = Center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * dist;
            if (PlaceRock(parent, "SeaStack", new Vector3(p.x, -2f, p.y), Rand(rng, 70f, 170f), route, mats, rng) != null)
                placed++;
        }
    }

    static GameObject PlaceRock(GameObject parent, string model, Vector3 pos, float height, List<Vector3> route,
                                Dictionary<string, Material> mats, System.Random rng)
    {
        float scale = height / BuildDragonLevel.ModelHeight[model];
        float radius = BuildDragonLevel.ModelRadius[model] * scale;
        foreach (var s in route)
        {
            float h = Vector2.Distance(new Vector2(s.x, s.z), new Vector2(pos.x, pos.z));
            if (h < radius + 30f && s.y < pos.y + height + RouteClearance) return null;
        }
        var go = BuildDragonLevel.Place(model, parent, pos, scale, Rand(rng, 0f, 360f), mats);
        if (go == null) return null;
        BuildDragonLevel.AddCollider(go);
        foreach (var r in go.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = ShadowCastingMode.Off;
        return go;
    }

    // ---------- Лес ----------

    static void PlaceForest(GameObject root, Terrain terrain, List<Vector3> route, List<Vector3> houses,
                            Dictionary<string, Material> mats, System.Random rng)
    {
        var parent = new GameObject("Forest");
        parent.transform.SetParent(root.transform, false);
        int trees = 0;
        for (int i = 0; i < 6000 && trees < 280; i++)
        {
            float angle = Rand(rng, 0f, Mathf.PI * 2f);
            Vector2 p = Center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Mathf.Sqrt((float)rng.NextDouble()) * 380f;
            // Лес пятнами, а не ровным слоем
            if (Mathf.PerlinNoise(p.x * 0.012f + 3f, p.y * 0.012f + 7f) < 0.47f) continue;
            if (Vector2.Distance(p, ArenaPos) < 80f) continue;

            float y = GroundY(terrain, p);
            if (y < 15f || y > 215f) continue;
            if (Vector3.Angle(GroundNormal(terrain, p), Vector3.up) > 26f) continue;
            bool nearHouse = false;
            foreach (var h in houses)
                if (Vector2.Distance(p, new Vector2(h.x, h.z)) < 22f) { nearHouse = true; break; }
            if (nearHouse) continue;
            var pos = new Vector3(p.x, y - 0.4f, p.y);
            if (BuildDragonLevel.MinDistance(route, pos) < 25f) continue;

            string tree = rng.NextDouble() < 0.7 ? (rng.NextDouble() < 0.5 ? "LowPolyTreeA" : "LowPolyTreeB") : "LeafyTree";
            float s = tree == "LeafyTree" ? Rand(rng, 2.2f, 3.2f) : Rand(rng, 1.7f, 2.7f);
            var t = BuildDragonLevel.Place(tree, parent, pos, s, Rand(rng, 0f, 360f), mats);
            if (t == null) continue;
            bool nearRoute = BuildDragonLevel.MinHorizontalDistance(route, pos) < 120f;
            foreach (var r in t.GetComponentsInChildren<Renderer>())
                r.shadowCastingMode = nearRoute ? ShadowCastingMode.On : ShadowCastingMode.Off;
            trees++;
        }
    }

    // ---------- Общее ----------

    static Material Pick(Material original, Dictionary<string, Material> byName)
    {
        if (original != null)
            foreach (var pair in byName)
                if (original.name.Contains(pair.Key)) return pair.Value;
        return original;
    }

    static void ReplaceMaterials(Renderer r, Dictionary<string, Material> byName)
    {
        var shared = r.sharedMaterials;
        for (int i = 0; i < shared.Length; i++)
        {
            if (shared[i] == null) continue;
            foreach (var pair in byName)
                if (shared[i].name.Contains(pair.Key)) { shared[i] = pair.Value; break; }
        }
        r.sharedMaterials = shared;
    }

    static Texture2D LoadTexture(string path, bool normal, bool linear = false)
    {
        var importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
        {
            Debug.LogError($"[Berk] Нет текстуры {path}");
            return null;
        }
        var type = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        bool srgb = !normal && !linear;
        if (importer.textureType != type || importer.sRGBTexture != srgb || importer.maxTextureSize != 2048)
        {
            importer.textureType = type;
            importer.sRGBTexture = srgb;
            importer.maxTextureSize = 2048;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Bounds Bounds(GameObject go)
    {
        var rs = go.GetComponentsInChildren<Renderer>();
        var b = rs[0].bounds;
        foreach (var r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    static float Rand(System.Random rng, float a, float b) => a + (float)rng.NextDouble() * (b - a);
}
#endif
