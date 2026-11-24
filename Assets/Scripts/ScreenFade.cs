using System.Collections;
using UnityEngine;

// Плавное затемнение: квадрат перед камерой с шейдером Dragon/ScreenFade.
[RequireComponent(typeof(MeshRenderer))]
public class ScreenFade : MonoBehaviour
{
    private static readonly int ColorId = Shader.PropertyToID("_Color");

    private Material _material;
    private float _alpha = 1f;

    private void Awake()
    {
        _material = GetComponent<MeshRenderer>().material;
        SetAlpha(1f);   // игра начинается с чёрного экрана
    }

    public IEnumerator FadeTo(float target, float duration)
    {
        float start = _alpha;
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            SetAlpha(Mathf.Lerp(start, target, t / duration));
            yield return null;
        }
        SetAlpha(target);
    }

    private void SetAlpha(float alpha)
    {
        _alpha = alpha;
        _material.SetColor(ColorId, new Color(0f, 0f, 0f, alpha));
        GetComponent<MeshRenderer>().enabled = alpha > 0.001f;
    }
}
