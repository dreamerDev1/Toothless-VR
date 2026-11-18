#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Подстройка посадки всадника (объект CameraOffset внутри Flight) шагами по 10 см
/// в осях дракона: назад/вперёд вдоль полёта, вверх/вниз. Меню: Tools → Dragon Flight → Seat.
/// Сдвиг сохраняется в сцене (Ctrl+S) и не сбрасывается при Build Level.
/// </summary>
public static class SeatTools
{
    const float Step = 0.1f;

    [MenuItem("Tools/Dragon Flight/Seat/Back 10 cm")] static void Back() => Move(0f, -Step);
    [MenuItem("Tools/Dragon Flight/Seat/Forward 10 cm")] static void Forward() => Move(0f, Step);
    [MenuItem("Tools/Dragon Flight/Seat/Up 10 cm")] static void Up() => Move(Step, 0f);
    [MenuItem("Tools/Dragon Flight/Seat/Down 10 cm")] static void Down() => Move(-Step, 0f);
    [MenuItem("Tools/Dragon Flight/Seat/Back 30 cm + Up 25 cm")] static void BackUp() => Move(0.25f, -0.3f);

    static void Move(float up, float forward)
    {
        var flight = GameObject.Find("Flight");
        if (flight == null) { Debug.LogError("[Seat] Нет объекта Flight"); return; }
        Transform seat = Find(flight.transform, "CameraOffset");
        if (seat == null) { Debug.LogError("[Seat] Нет CameraOffset — запустите Build Level"); return; }

        Undo.RecordObject(seat, "Move seat");
        seat.position += flight.transform.up * up + flight.transform.forward * forward;
        EditorUtility.SetDirty(seat);
        EditorSceneManager.MarkSceneDirty(seat.gameObject.scene);

        var head = flight.transform.InverseTransformPoint(seat.position);
        Debug.Log($"[Seat] Седло сдвинуто. Положение относительно Flight: вперёд {head.z:F2} м, вверх {head.y:F2} м, вбок {head.x:F2} м");
    }

    static Transform Find(Transform t, string name)
    {
        if (t.name == name) return t;
        foreach (Transform c in t)
        {
            var r = Find(c, name);
            if (r != null) return r;
        }
        return null;
    }
}
#endif
