using UnityEngine;
using UnityEngine.Splines;

/// <summary>
/// Звук полёта. Сейчас играет только музыка: трек с начала полёта и до своего конца
/// (This Is Berk обрезан до спокойной части и плавно затухает). Эффекты — ветер, море,
/// взмахи, свист у скал — выключены галочкой Play Effects и при необходимости включаются обратно.
/// Вешается на объект Flight.
/// </summary>
public class DragonAudio : MonoBehaviour
{
    [Header("Эффекты (выключены)")]
    [SerializeField] private bool playEffects = false;
    [Header("Звуки")]
    [SerializeField] private AudioClip windLow;
    [SerializeField] private AudioClip windHigh;
    [SerializeField] private AudioClip ocean;
    [SerializeField] private AudioClip[] flaps;
    [SerializeField] private AudioClip rockWhoosh;

    [Header("Музыка (необязательно)")]
    [Tooltip("Любой трек: перетащите сюда или положите файл в Assets/Audio/Music и пересоберите уровень")]
    [SerializeField] private AudioClip music;
    [Range(0f, 1f)] [SerializeField] private float musicVolume = 0.8f;
    [SerializeField] private float musicFadeIn = 0.5f;
    [Tooltip("С какой секунды трека начинать")]
    [SerializeField] private float musicStartTime = 0f;
    [Tooltip("Глушить музыку вместе с концом полёта (иначе играет до конца трека)")]
    [SerializeField] private bool stopMusicWithFlight = false;

    [Header("Громкость")]
    [Range(0f, 1f)] [SerializeField] private float windVolume = 0.8f;
    [Range(0f, 1f)] [SerializeField] private float oceanVolume = 0.6f;
    [Range(0f, 1f)] [SerializeField] private float flapVolume = 0.9f;
    [Range(0f, 1f)] [SerializeField] private float whooshVolume = 0.9f;

    [Header("Связи")]
    [SerializeField] private DragonFlightAnimator dragon;
    [SerializeField] private SplineAnimate splineAnimate;
    [Tooltip("Точки у скал, мимо которых пролетает трасса (заполняет Build Level)")]
    [SerializeField] private Vector3[] rockPassPoints = new Vector3[0];

    private AudioSource _windLow, _windHigh, _ocean, _music, _flap;
    private AudioSource[] _whooshPool;
    private int _whooshNext;
    private bool[] _passed;
    private Vector3 _lastPos;
    private bool _init;
    private float _speed, _slope, _lastFrac, _musicT, _endFade = 1f;
    private int _flapIndex;

    private void Start()
    {
        if (music != null)
        {
            _music = gameObject.AddComponent<AudioSource>();
            _music.clip = music;
            _music.loop = false;
            _music.spatialBlend = 0f;
            _music.volume = 0f;
            _music.time = Mathf.Clamp(musicStartTime, 0f, Mathf.Max(0f, music.length - 1f));
            _music.Play();
        }
        if (splineAnimate != null) splineAnimate.Completed += OnFlightEnd;
        if (!playEffects) return;

        _windLow = Loop(windLow, 0f);
        _windHigh = Loop(windHigh, 0f);
        _ocean = Loop(ocean, 0f);
        _flap = gameObject.AddComponent<AudioSource>();
        _flap.playOnAwake = false;
        _flap.spatialBlend = 0f;

        _whooshPool = new AudioSource[3];
        for (int i = 0; i < _whooshPool.Length; i++)
        {
            // не дочерний к Flight: звук остаётся у скалы, а дракон пролетает мимо
            var go = new GameObject("WhooshSource");
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 1f;              // слышно с той стороны, где скала
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = 15f;
            s.maxDistance = 140f;
            s.dopplerLevel = 0f;
            _whooshPool[i] = s;
        }
        _passed = new bool[rockPassPoints.Length];
    }

    private void OnDestroy()
    {
        if (splineAnimate != null) splineAnimate.Completed -= OnFlightEnd;
    }

    private void OnFlightEnd() => _endFade = 0.999f;   // запускаем плавное затухание

    private AudioSource Loop(AudioClip clip, float vol)
    {
        var s = gameObject.AddComponent<AudioSource>();
        s.clip = clip;
        s.loop = true;
        s.spatialBlend = 0f;
        s.volume = vol;
        s.playOnAwake = false;
        if (clip != null)
        {
            s.time = Random.Range(0f, clip.length * 0.9f);
            s.Play();
        }
        return s;
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        // --- движение ---
        Vector3 pos = transform.position;
        if (!_init) { _lastPos = pos; _init = true; return; }
        Vector3 vel = (pos - _lastPos) / dt;
        _lastPos = pos;
        float speed = vel.magnitude;
        float slope = speed > 0.1f ? Mathf.Asin(Mathf.Clamp(vel.y / speed, -1f, 1f)) * Mathf.Rad2Deg : 0f;
        _speed = Mathf.Lerp(_speed, speed, 1f - Mathf.Exp(-dt * 3f));
        _slope = Mathf.Lerp(_slope, slope, 1f - Mathf.Exp(-dt * 3f));

        // В конце полёта всё плавно затихает
        if (_endFade < 1f) _endFade = Mathf.Max(0f, _endFade - dt / 4f);

        // --- музыка ---
        if (_music != null)
        {
            _musicT += dt;
            float fadeIn = musicFadeIn > 0f ? Mathf.Clamp01(_musicT / musicFadeIn) : 1f;
            _music.volume = musicVolume * fadeIn * (stopMusicWithFlight ? _endFade : 1f);
        }
        if (!playEffects) return;

        // --- ветер: гул от скорости, свист от скорости и пике ---
        float dive = Mathf.Clamp01(-_slope / 35f);
        float sp = Mathf.Clamp01(_speed / 22f);
        _windLow.volume = windVolume * _endFade * Mathf.Lerp(0.2f, 0.75f, sp) * (1f + 0.3f * dive);
        _windLow.pitch = 0.85f + 0.35f * sp + 0.15f * dive;
        _windHigh.volume = windVolume * _endFade * (Mathf.Clamp01((_speed - 6f) / 18f) * 0.45f + dive * 0.55f);
        _windHigh.pitch = 0.9f + 0.25f * sp + 0.3f * dive;

        // --- море: громче у воды ---
        float near = 1f - Mathf.Clamp01((pos.y - 6f) / 140f);
        _ocean.volume = oceanVolume * _endFade * Mathf.Lerp(0.05f, 1f, near * near);

        // --- взмахи: в момент удара крыла вниз ---
        if (dragon != null && flaps != null && flaps.Length > 0)
        {
            var anim = dragon.GetComponent<Animator>();
            if (anim != null && anim.runtimeAnimatorController != null)
            {
                float frac = anim.GetCurrentAnimatorStateInfo(0).normalizedTime % 1f;
                float flapWeight = Mathf.Clamp01(anim.GetFloat("Flight"));
                // в клипе Fly_Flap крыло в верхней точке на 0.25, удар вниз ~0.35
                if (_lastFrac < 0.35f && frac >= 0.35f && flapWeight > 0.25f)
                {
                    _flap.pitch = Random.Range(0.92f, 1.08f);
                    _flap.PlayOneShot(flaps[_flapIndex++ % flaps.Length], flapVolume * flapWeight * _endFade);
                }
                _lastFrac = frac;
            }
        }

        // --- пролёт у скал ---
        if (rockWhoosh != null)
        {
            float lead = Mathf.Max(20f, _speed * 0.75f) + 12f;   // пик «вжуха» совпадает с моментом пролёта
            for (int i = 0; i < rockPassPoints.Length; i++)
            {
                if (_passed[i]) continue;
                if ((rockPassPoints[i] - pos).sqrMagnitude < lead * lead)
                {
                    _passed[i] = true;
                    var s = _whooshPool[_whooshNext++ % _whooshPool.Length];
                    s.transform.position = rockPassPoints[i];
                    s.pitch = Random.Range(0.9f, 1.1f) * (0.9f + 0.3f * Mathf.Clamp01(_speed / 25f));
                    s.PlayOneShot(rockWhoosh, whooshVolume * _endFade);
                }
            }
        }
    }
}
