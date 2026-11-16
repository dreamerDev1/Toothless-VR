using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Сетка океана для шейдера Dragon/GerstnerWater. Вершины густые у камеры и редеют к горизонту
/// (волнам нужна плотная сетка, но только вблизи), а сама сетка едет за камерой шагами snap,
/// поэтому вода есть везде, куда долетит дракон. Волны считаются в мировых координатах и от
/// движения сетки не «плывут». Сетка создаётся в памяти и в сцену не сохраняется.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public class GerstnerOcean : MonoBehaviour
{
    [SerializeField] private int segments = 250;          // 251 x 251 вершин, ~125 тыс. треугольников
    [SerializeField] private float halfSize = 2600f;      // до горизонта (дальность камеры 2500 м)
    [SerializeField] private float density = 4f;          // >1: вершины сгущаются к центру
    [SerializeField] private float linearPart = 0.07f;    // равномерная доля: шаг у камеры ~1.5 м
    [SerializeField] private float snap = 4f;             // шаг, которым сетка догоняет камеру, м
    [SerializeField] private Transform follow;            // пусто — берётся главная камера

    private Mesh _mesh;

    private void OnEnable()
    {
        if (_mesh == null) _mesh = BuildMesh();
        GetComponent<MeshFilter>().sharedMesh = _mesh;
    }

    private void OnDisable()
    {
        if (_mesh == null) return;
        if (Application.isPlaying) Destroy(_mesh); else DestroyImmediate(_mesh);
        _mesh = null;
    }

    private void OnValidate()
    {
        segments = Mathf.Clamp(segments, 8, 254);
        if (!isActiveAndEnabled) return;
        if (_mesh != null) { if (Application.isPlaying) Destroy(_mesh); else DestroyImmediate(_mesh); }
        _mesh = BuildMesh();
        GetComponent<MeshFilter>().sharedMesh = _mesh;
    }

    private void LateUpdate()
    {
        var target = follow;
        if (target == null && Camera.main != null) target = Camera.main.transform;
        if (target == null) return;
        var p = target.position;
        transform.SetPositionAndRotation(
            new Vector3(Mathf.Round(p.x / snap) * snap, transform.position.y, Mathf.Round(p.z / snap) * snap),
            Quaternion.identity);
    }

    private Mesh BuildMesh()
    {
        int n = segments + 1;
        var verts = new Vector3[n * n];
        for (int z = 0; z < n; z++)
            for (int x = 0; x < n; x++)
                verts[z * n + x] = new Vector3(Warp(x), 0f, Warp(z));

        var tris = new int[segments * segments * 6];
        int t = 0;
        for (int z = 0; z < segments; z++)
            for (int x = 0; x < segments; x++)
            {
                int i = z * n + x;
                tris[t++] = i; tris[t++] = i + n; tris[t++] = i + 1;
                tris[t++] = i + 1; tris[t++] = i + n; tris[t++] = i + n + 1;
            }

        var mesh = new Mesh { name = "GerstnerOceanGrid", hideFlags = HideFlags.DontSave };
        mesh.indexFormat = n * n > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
        mesh.vertices = verts;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        // Волны поднимают и сдвигают вершины: границы с запасом, чтобы сетку не отсекало
        mesh.bounds = new Bounds(Vector3.zero, new Vector3(halfSize * 2f, 40f, halfSize * 2f));
        return mesh;
    }

    // -1..1 → координата, сжатая к центру: у камеры шаг ~1 м, у горизонта десятки метров
    private float Warp(int i)
    {
        float u = i / (float)segments * 2f - 1f;
        float a = Mathf.Abs(u);
        return Mathf.Sign(u) * (linearPart * a + (1f - linearPart) * Mathf.Pow(a, density)) * halfSize;
    }
}
