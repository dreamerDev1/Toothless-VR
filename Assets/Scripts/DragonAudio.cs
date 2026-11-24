using UnityEngine;

// Звук полёта: музыка и ветер из пакета Vefects.
// Ветер в два слоя: ровный фон и порывы, которые громче на скорости и в пике.
[RequireComponent(typeof(FlightTracker))]
public class DragonAudio : MonoBehaviour
{
    [Header("Музыка")]
    [SerializeField] private AudioClip music;
    [Range(0f, 1f)] [SerializeField] private float musicVolume = 0.8f;
    [SerializeField] private float musicFadeIn = 0.5f;     // секунды
    [SerializeField] private float musicStartTime = 0f;    // с какой секунды трека начинать

    [Header("Ветер")]
    [SerializeField] private AudioClip windBed;
    [SerializeField] private AudioClip windGusts;
    [Range(0f, 1f)] [SerializeField] private float windBedVolume = 0.15f;
    [Range(0f, 1f)] [SerializeField] private float windGustsVolume = 0.4f;
    [SerializeField] private float speedForFull = 22f;     // м/с
    [SerializeField] private float diveFullAngle = 30f;    // градусы

    private FlightTracker _flight;
    private AudioSource _music, _bed, _gusts;
    private float _playTime;

    private void Start()
    {
        _flight = GetComponent<FlightTracker>();

        if (music != null)
        {
            _music = CreateSource(music, false);
            _music.time = Mathf.Clamp(musicStartTime, 0f, music.length - 1f);
            _music.Play();
        }
        _bed = CreateLoop(windBed);
        _gusts = CreateLoop(windGusts);
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        _playTime += dt;
        float fadeIn = musicFadeIn > 0f ? Mathf.Clamp01(_playTime / musicFadeIn) : 1f;

        if (_music != null)
            _music.volume = musicVolume * fadeIn;

        float speed01 = Mathf.Clamp01(_flight.Speed / speedForFull);
        float dive01 = Mathf.Clamp01(-_flight.Slope / diveFullAngle);
        float k = 1f - Mathf.Exp(-2f * dt);   // плавное изменение громкости

        if (_bed != null)
        {
            float target = windBedVolume * fadeIn * Mathf.Lerp(0.4f, 1f, speed01);
            _bed.volume = Mathf.Lerp(_bed.volume, target, k);
        }
        if (_gusts != null)
        {
            float target = windGustsVolume * fadeIn * Mathf.Clamp01(speed01 * speed01 * 0.6f + dive01 * 0.5f);
            _gusts.volume = Mathf.Lerp(_gusts.volume, target, k);
            _gusts.pitch = 0.9f + 0.15f * speed01 + 0.1f * dive01;
        }
    }

    private AudioSource CreateLoop(AudioClip clip)
    {
        if (clip == null) return null;
        AudioSource source = CreateSource(clip, true);
        source.time = Random.Range(0f, clip.length * 0.9f);   // чтобы петля не начиналась всегда одинаково
        source.Play();
        return source;
    }

    private AudioSource CreateSource(AudioClip clip, bool loop)
    {
        var source = gameObject.AddComponent<AudioSource>();
        source.clip = clip;
        source.loop = loop;
        source.spatialBlend = 0f;
        source.volume = 0f;
        source.playOnAwake = false;
        return source;
    }
}
