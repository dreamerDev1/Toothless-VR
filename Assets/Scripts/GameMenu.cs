using System;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Меню в мире перед игроком. Кнопки выбираются лучом из контроллера и курком,
// без шлема — мышкой или клавишами 1, 2, Esc.
public class GameMenu : MonoBehaviour
{
    [SerializeField] private VRHeadTracking head;
    [SerializeField] private Collider routeButton;
    [SerializeField] private Collider freeButton;
    [SerializeField] private Collider quitButton;
    [SerializeField] private LineRenderer ray;
    [SerializeField] private Color normalColor = new Color(0.12f, 0.14f, 0.18f, 0.9f);
    [SerializeField] private Color hoverColor = new Color(0.25f, 0.45f, 0.65f, 0.95f);

    public event Action RouteChosen;
    public event Action FreeChosen;
    public event Action QuitChosen;

    private bool _triggerWasDown;

    public void Show(bool visible)
    {
        gameObject.SetActive(visible);
        if (ray != null) ray.enabled = false;
    }

    private void Update()
    {
        Collider hovered = null;
        bool click = false;

        if (TryGetControllerRay(out Ray controllerRay, out bool triggerDown))
        {
            hovered = Pick(controllerRay, out Vector3 end);
            ray.enabled = true;
            ray.SetPosition(0, controllerRay.origin);
            ray.SetPosition(1, hovered != null ? end : controllerRay.origin + controllerRay.direction * 3f);
            click = triggerDown && !_triggerWasDown;
            _triggerWasDown = triggerDown;
        }
        else
        {
            ray.enabled = false;
#if ENABLE_INPUT_SYSTEM
            Mouse mouse = Mouse.current;
            Camera cam = Camera.main;
            if (mouse != null && cam != null)
            {
                hovered = Pick(cam.ScreenPointToRay(mouse.position.ReadValue()), out _);
                click = mouse.leftButton.wasPressedThisFrame;
            }
            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.digit1Key.wasPressedThisFrame) { RouteChosen?.Invoke(); return; }
                if (kb.digit2Key.wasPressedThisFrame) { FreeChosen?.Invoke(); return; }
                if (kb.escapeKey.wasPressedThisFrame) { QuitChosen?.Invoke(); return; }
            }
#endif
        }

        Highlight(routeButton, hovered);
        Highlight(freeButton, hovered);
        Highlight(quitButton, hovered);

        if (!click || hovered == null) return;
        if (hovered == routeButton) RouteChosen?.Invoke();
        else if (hovered == freeButton) FreeChosen?.Invoke();
        else if (hovered == quitButton) QuitChosen?.Invoke();
    }

    // Луч из правого контроллера (если его нет — из левого)
    private bool TryGetControllerRay(out Ray result, out bool triggerDown)
    {
        result = default;
        triggerDown = false;
        if (head == null) return false;
        bool left = false;
        if (!ControllerInput.TryGetPose(false, out Vector3 p, out Quaternion r))
        {
            left = true;
            if (!ControllerInput.TryGetPose(true, out p, out r)) return false;
        }
        Transform seat = head.transform.parent;
        Vector3 origin = seat.TransformPoint(head.TrackingToSeat(p));
        Vector3 direction = seat.rotation * head.TrackingToSeat(r) * Quaternion.Euler(30f, 0f, 0f) * Vector3.forward;
        result = new Ray(origin, direction);
        triggerDown = ControllerInput.TriggerPressed(left);
        return true;
    }

    private Collider Pick(Ray r, out Vector3 point)
    {
        point = Vector3.zero;
        foreach (var c in new[] { routeButton, freeButton, quitButton })
        {
            if (c != null && c.Raycast(r, out RaycastHit hit, 10f))
            {
                point = hit.point;
                return c;
            }
        }
        return null;
    }

    private void Highlight(Collider button, Collider hovered)
    {
        if (button == null) return;
        var image = button.GetComponent<Image>();
        if (image != null) image.color = button == hovered ? hoverColor : normalColor;
    }
}
