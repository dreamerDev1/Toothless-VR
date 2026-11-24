using UnityEngine;

// Музыка полёта: трек начинается вместе с полётом и плавно набирает громкость.
public class DragonAudio : MonoBehaviour
{
    [SerializeField] private AudioClip music;
    [Range(0f, 1f)] [SerializeField] private float musicVolume = 0.8f;
    [SerializeField] private float musicFadeIn = 0.5f;     // секунды
    [SerializeField] private float musicStartTime = 0f;    // с какой секунды трека начинать

    private AudioSource _source;
    private float _playTime;

    private void Start()
    {
        if (music == null) return;

        _source = gameObject.AddComponent<AudioSource>();
        _source.clip = music;
        _source.loop = false;
        _source.spatialBlend = 0f;
        _source.volume = 0f;
        _source.time = Mathf.Clamp(musicStartTime, 0f, music.length - 1f);
        _source.Play();
    }

    private void Update()
    {
        if (_source == null) return;

        _playTime += Time.deltaTime;
        float fade = musicFadeIn > 0f ? Mathf.Clamp01(_playTime / musicFadeIn) : 1f;
        _source.volume = musicVolume * fade;
    }
}
