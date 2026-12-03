using System.Collections;
using UnityEngine;

// Одно огненное кольцо. Пролёт засчитывается, когда дракон пересёк плоскость кольца внутри него.
public class FireRing : MonoBehaviour
{
    [SerializeField] private float radius = 8f;
    [SerializeField] private ParticleSystem flames;
    [SerializeField] private ParticleSystem burst;
    [SerializeField] private Renderer glow;

    public float Radius => radius;
    public bool Free => !gameObject.activeSelf;

    // 1 — пролетел насквозь, -1 — пересёк плоскость мимо кольца, 0 — ещё не долетел
    public int Check(Vector3 from, Vector3 to)
    {
        Vector3 normal = transform.forward;
        float a = Vector3.Dot(from - transform.position, normal);
        float b = Vector3.Dot(to - transform.position, normal);
        if ((a < 0f) == (b < 0f)) return 0;
        Vector3 hit = Vector3.Lerp(from, to, a / (a - b));
        return Vector3.Distance(hit, transform.position) <= radius ? 1 : -1;
    }

    public void Show(Vector3 position, Vector3 forward)
    {
        StopAllCoroutines();
        transform.SetPositionAndRotation(position, Quaternion.LookRotation(forward, Vector3.up));
        gameObject.SetActive(true);
        glow.enabled = true;
        flames.Clear();
        flames.Play();
    }

    // Вспышка искр, кольцо гаснет и через пару секунд освобождается
    public void Pass()
    {
        burst.Emit(250);
        flames.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        glow.enabled = false;
        StartCoroutine(HideLater(2f));
    }

    public void Hide()
    {
        StopAllCoroutines();
        gameObject.SetActive(false);
    }

    private IEnumerator HideLater(float delay)
    {
        yield return new WaitForSeconds(delay);
        gameObject.SetActive(false);
    }
}
