using UnityEngine;
using UnityEngine.Rendering;

// Сетка моря для шейдера Dragon/GerstnerWater. Вершины густые у камеры и редкие к горизонту,
// сетка едет за камерой, поэтому вода есть везде. Волны считает шейдер в мировых координатах.
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class GerstnerOcean : MonoBehaviour
{
    [SerializeField] private int segments = 250;
    [SerializeField] private float halfSize = 2600f;     // м, до горизонта
    [SerializeField] private float density = 4f;         // больше = сильнее сгущение к центру
    [SerializeField] private float linearPart = 0.07f;   // доля равномерного шага у камеры
    [SerializeField] private float snap = 4f;            // м, шаг, которым сетка догоняет камеру
    [SerializeField] private Transform follow;           // пусто = главная камера

    private Mesh _mesh;

    private void OnEnable()
    {
        RebuildMesh();
    }

    private void OnDisable()
    {
        DestroyMesh();
    }

    private void OnValidate()
    {
        segments = Mathf.Clamp(segments, 8, 254);
        if (isActiveAndEnabled) RebuildMesh();
    }

    private void LateUpdate()
    {
        Transform target = follow;
        if (target == null && Camera.main != null) target = Camera.main.transform;
        if (target == null) return;

        // Шаг сдвига кратен шагу сетки у центра: вершины рядом с камерой встают
        // ровно на место соседних, и волны вблизи не вздрагивают при сдвиге
        float cell = 2f * halfSize * linearPart / segments;
        float step = cell * Mathf.Max(1f, Mathf.Round(snap / cell));
        Vector3 p = target.position;
        float x = Mathf.Round(p.x / step) * step;
        float z = Mathf.Round(p.z / step) * step;
        transform.SetPositionAndRotation(new Vector3(x, transform.position.y, z), Quaternion.identity);
    }

    private void RebuildMesh()
    {
        DestroyMesh();
        _mesh = BuildMesh();
        GetComponent<MeshFilter>().sharedMesh = _mesh;
    }

    private void DestroyMesh()
    {
        if (_mesh == null) return;
        if (Application.isPlaying) Destroy(_mesh);
        else DestroyImmediate(_mesh);
        _mesh = null;
    }

    private Mesh BuildMesh()
    {
        int n = segments + 1;
        var vertices = new Vector3[n * n];
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
                vertices[z * n + x] = new Vector3(Warp(x), 0f, Warp(z));

        var triangles = new int[segments * segments * 6];
        int t = 0;
        for (int z = 0; z < segments; z++)
        {
            for (int x = 0; x < segments; x++)
            {
                int i = z * n + x;
                triangles[t++] = i;     triangles[t++] = i + n; triangles[t++] = i + 1;
                triangles[t++] = i + 1; triangles[t++] = i + n; triangles[t++] = i + n + 1;
            }
        }

        var mesh = new Mesh { name = "GerstnerOceanGrid", hideFlags = HideFlags.DontSave };
        mesh.indexFormat = n * n > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        // Волны поднимают вершины, поэтому границы с запасом по высоте
        mesh.bounds = new Bounds(Vector3.zero, new Vector3(halfSize * 2f, 40f, halfSize * 2f));
        return mesh;
    }

    // Номер вершины -> координата: шаг маленький у центра и растёт к краю
    private float Warp(int i)
    {
        float u = i / (float)segments * 2f - 1f;
        float a = Mathf.Abs(u);
        return Mathf.Sign(u) * (linearPart * a + (1f - linearPart) * Mathf.Pow(a, density)) * halfSize;
    }
}
