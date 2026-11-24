#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Tools → Dragon Flight → Seat: двигает седло всадника (CameraOffset) по 10 см в осях дракона.
public static class SeatTools
{
    const float Step = 0.1f;

    [MenuItem("Tools/Dragon Flight/Seat/Back 10 cm")] static void Back() => Move(0f, -Step);
    [MenuItem("Tools/Dragon Flight/Seat/Forward 10 cm")] static void Forward() => Move(0f, Step);
    [MenuItem("Tools/Dragon Flight/Seat/Up 10 cm")] static void Up() => Move(Step, 0f);
    [MenuItem("Tools/Dragon Flight/Seat/Down 10 cm")] static void Down() => Move(-Step, 0f);

    static void Move(float up, float forward)
    {
        var flight = GameObject.Find("Flight");
        Transform seat = flight != null ? TransformUtils.FindDeep(flight.transform, "CameraOffset") : null;
        if (seat == null)
        {
            Debug.LogError("[Seat] Нет Flight/CameraOffset — сначала Build Level");
            return;
        }

        Undo.RecordObject(seat, "Move seat");
        seat.position += flight.transform.up * up + flight.transform.forward * forward;
        EditorSceneManager.MarkSceneDirty(seat.gameObject.scene);

        Vector3 local = flight.transform.InverseTransformPoint(seat.position);
        Debug.Log($"[Seat] Седло относительно Flight: вперёд {local.z:F2} м, вверх {local.y:F2} м");
    }
}
#endif
