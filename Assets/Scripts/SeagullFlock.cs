using UnityEngine;

/// <summary>
/// Стайка чаек, кружащая вокруг точки. Птицы строятся из пары треугольников прямо в коде,
/// без моделей и аниматоров, так что на производительность почти не влияют.
/// </summary>
public class SeagullFlock : MonoBehaviour
{
    [SerializeField] private int count = 8;
    [SerializeField] private float radius = 35f;
    [SerializeField] private float heightSpread = 10f;
    [SerializeField] private float speed = 9f;          // м/с
    [SerializeField] private float birdSize = 1.6f;     // размах крыльев, м
    [SerializeField] private float flapSpeed = 3.5f;    // взмахов в секунду
    [SerializeField] private Material material;

    private Transform[] _birds;
    private Transform[] _wingsL, _wingsR;
    private float[] _phase, _radius, _height;

    private void Start()
    {
        var wing = BuildWingMesh();
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", new Color(0.92f, 0.92f, 0.92f));
        }
        _birds = new Transform[count];
        _wingsL = new Transform[count];
        _wingsR = new Transform[count];
        _phase = new float[count];
        _radius = new float[count];
        _height = new float[count];

        for (int i = 0; i < count; i++)
        {
            var bird = new GameObject("Seagull").transform;
            bird.SetParent(transform, false);
            _wingsL[i] = MakeWing(bird, wing, 1f);
            _wingsR[i] = MakeWing(bird, wing, -1f);
            bird.localScale = Vector3.one * birdSize * Random.Range(0.85f, 1.15f);
            _birds[i] = bird;
            _phase[i] = Random.value * Mathf.PI * 2f;
            _radius[i] = radius * Random.Range(0.7f, 1.2f);
            _height[i] = Random.Range(-heightSpread, heightSpread);
        }
    }

    private Transform MakeWing(Transform bird, Mesh mesh, float side)
    {
        var go = new GameObject(side > 0 ? "WingL" : "WingR");
        go.transform.SetParent(bird, false);
        go.transform.localScale = new Vector3(side, 1f, 1f);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    private static Mesh BuildWingMesh()
    {
        // Крыло: треугольник от тела наружу, двусторонний
        var m = new Mesh { name = "GullWing" };
        m.vertices = new[] { new Vector3(0, 0, 0.25f), new Vector3(0, 0, -0.2f), new Vector3(0.5f, 0, -0.05f) };
        m.triangles = new[] { 0, 2, 1, 0, 1, 2 };
        m.RecalculateNormals();
        return m;
    }

    private void Update()
    {
        if (_birds == null) return;
        float t = Time.time;
        for (int i = 0; i < _birds.Length; i++)
        {
            float w = speed / _radius[i];
            float a = _phase[i] + t * w;
            var pos = new Vector3(Mathf.Cos(a) * _radius[i], _height[i] + Mathf.Sin(t * 0.7f + i) * 2f, Mathf.Sin(a) * _radius[i]);
            var fwd = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a));
            _birds[i].localPosition = pos;
            _birds[i].localRotation = Quaternion.LookRotation(fwd, Vector3.up) * Quaternion.Euler(0, 0, 15f);

            float flap = Mathf.Sin(t * flapSpeed * Mathf.PI * 2f + i) * 35f;
            _wingsL[i].localRotation = Quaternion.Euler(0, 0, flap);
            _wingsR[i].localRotation = Quaternion.Euler(0, 0, -flap);
        }
    }
}
