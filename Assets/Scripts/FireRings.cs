using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Огненные кольца в свободном полёте. Впереди всегда горят два кольца:
// пролетел одно — счёт растёт, звенит звук, а дальше загорается новое.
// Кольца ставятся друг за другом с небольшим поворотом, не в скалах и не в земле.
public class FireRings : MonoBehaviour
{
    [SerializeField] private FireRing[] pool;
    [SerializeField] private Transform dragon;
    [SerializeField] private FreeFlightController freeFlight;
    [SerializeField] private Text scoreText;

    [Header("Расстановка")]
    [SerializeField] private int ahead = 2;
    [SerializeField] private float minSpacing = 140f;
    [SerializeField] private float maxSpacing = 200f;
    [SerializeField] private float maxTurn = 35f;          // градусы влево-вправо от прошлого кольца
    [SerializeField] private float heightChange = 30f;     // м вверх-вниз от прошлого кольца
    [SerializeField] private float groundClearance = 35f;
    [SerializeField] private float lostDistance = 500f;    // улетел так далеко — кольцо переносим

    private readonly List<FireRing> _active = new List<FireRing>();
    private Vector3 _tailPosition;
    private Vector3 _tailDirection;
    private Vector3 _lastDragon;
    private int _score;
    private bool _running;
    private AudioSource _audio;

    // Пролёт через кольцо — для тактильной отдачи (DragonHaptics)
    public event System.Action RingPassed;

    private void Awake()
    {
        _audio = gameObject.AddComponent<AudioSource>();
        _audio.playOnAwake = false;
        _audio.spatialBlend = 0f;
        _audio.volume = 0.3f;
        _audio.clip = MakeChime();
        foreach (var ring in pool) ring.Hide();
        ScoreVisible(false);
    }

    public void Begin()
    {
        End();
        _running = true;
        _score = 0;
        ShowScore();
        _lastDragon = dragon.position;
        _tailPosition = dragon.position;
        _tailDirection = Flat(dragon.forward);
        for (int i = 0; i < ahead; i++) Spawn();
    }

    public void End()
    {
        _running = false;
        _active.Clear();
        foreach (var ring in pool) ring.Hide();
        ScoreVisible(false);
    }

    private void Update()
    {
        if (!_running) return;
        Vector3 now = dragon.position;
        for (int i = _active.Count - 1; i >= 0; i--)
        {
            var ring = _active[i];
            int result = ring.Check(_lastDragon, now);
            if (result == 1)
            {
                _score++;
                ShowScore();
                _audio.pitch = Random.Range(0.97f, 1.03f);
                _audio.Play();
                ring.Pass();
                RingPassed?.Invoke();
                _active.RemoveAt(i);
                Spawn();
            }
            else if (result == -1 || Vector3.Distance(now, ring.transform.position) > lostDistance)
            {
                ring.Hide();
                _active.RemoveAt(i);
                if (_active.Count == 0)
                {
                    // Все кольца позади — новые начинаем перед драконом
                    _tailPosition = now;
                    _tailDirection = Flat(dragon.forward);
                }
                Spawn();
            }
        }
        _lastDragon = now;
    }

    private void Spawn()
    {
        FireRing ring = null;
        foreach (var r in pool)
            if (r.Free) { ring = r; break; }
        if (ring == null) return;

        Vector3 position = _tailPosition + _tailDirection * minSpacing;
        for (int attempt = 0; attempt < 15; attempt++)
        {
            Vector3 direction = Quaternion.Euler(0f, Random.Range(-maxTurn, maxTurn), 0f) * _tailDirection;
            // У края области полёта разворачиваем цепочку обратно к центру
            Vector3 toCenter = Flat(freeFlight.AreaCenter - _tailPosition);
            float fromCenter = Vector3.Distance(Flat2(freeFlight.AreaCenter), Flat2(_tailPosition));
            if (fromCenter > freeFlight.AreaRadius * 0.7f)
                direction = Vector3.Slerp(direction, toCenter, 0.6f).normalized;

            Vector3 candidate = _tailPosition + direction * Random.Range(minSpacing, maxSpacing);
            float floor = GroundHeight(candidate) + groundClearance;
            candidate.y = Mathf.Clamp(_tailPosition.y + Random.Range(-heightChange, heightChange),
                                      floor, freeFlight.MaxHeight - 40f);
            if (candidate.y < floor) continue;                                   // слишком высокая гора
            if (Physics.CheckSphere(candidate, ring.Radius + 6f)) continue;      // внутри скалы
            if (Physics.Linecast(_tailPosition, candidate)) continue;            // скала на пути
            position = candidate;
            break;
        }

        Vector3 forward = (position - _tailPosition).normalized;
        if (forward.sqrMagnitude < 0.01f) forward = _tailDirection;
        ring.Show(position, forward);
        _active.Add(ring);
        _tailDirection = Flat(forward);
        _tailPosition = position;
    }

    private void ShowScore()
    {
        if (scoreText == null) return;
        ScoreVisible(true);
        scoreText.text = $"Кольца: {_score}";
    }

    // Надпись лежит на своём холсте: включаем и выключаем холст вместе с текстом
    private void ScoreVisible(bool visible)
    {
        if (scoreText == null) return;
        scoreText.gameObject.SetActive(visible);
        if (scoreText.transform.parent != null && scoreText.transform.parent.GetComponent<Canvas>() != null)
            scoreText.transform.parent.gameObject.SetActive(visible);
    }

    private static float GroundHeight(Vector3 p)
    {
        return Physics.Raycast(new Vector3(p.x, 1000f, p.z), Vector3.down, out RaycastHit hit, 2000f) ? hit.point.y : 0f;
    }

    private static Vector3 Flat(Vector3 v)
    {
        v.y = 0f;
        return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward;
    }

    private static Vector2 Flat2(Vector3 v) => new Vector2(v.x, v.z);

    // Звук пролёта: мягкий низкий перезвон из двух нот и едва слышный выдох пламени
    private static AudioClip MakeChime()
    {
        const int rate = 44100;
        int length = (int)(rate * 1.4f);
        var data = new float[length];
        var random = new System.Random(5);
        float[] notes = { 523.25f, 783.99f };   // до и соль второй октавы — чистая квинта
        float[] starts = { 0f, 0.13f };
        float noise = 0f;
        for (int i = 0; i < length; i++)
        {
            float t = i / (float)rate;
            float sample = 0f;
            for (int n = 0; n < notes.Length; n++)
            {
                float local = t - starts[n];
                if (local < 0f) continue;
                float attack = Mathf.Clamp01(local / 0.03f);             // плавное начало, без удара
                float body = Mathf.Exp(-local * 2.6f);
                float shine = Mathf.Exp(-local * 14f);                     // призвук быстро гаснет
                sample += attack * (body * Mathf.Sin(2f * Mathf.PI * notes[n] * local)
                                  + 0.07f * shine * Mathf.Sin(2f * Mathf.PI * notes[n] * 2f * local));
            }
            // Сглаженный шум — мягкое «фух» огня вместо шипения
            noise += 0.04f * ((float)(random.NextDouble() * 2.0 - 1.0) - noise);
            float puff = Mathf.Clamp01(t / 0.06f) * Mathf.Exp(-t * 6f);
            sample += 1.2f * noise * puff;
            data[i] = 0.22f * sample;
        }
        var clip = AudioClip.Create("RingChime", length, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
