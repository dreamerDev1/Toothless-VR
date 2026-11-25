using System;
using UnityEngine;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Меню в мире перед игроком. Кнопка, на которую направлен контроллер, подсвечивается
// и чуть увеличивается, курок её нажимает. Без шлема — мышка или клавиши 1, 2, Esc.
public class GameMenu : MonoBehaviour
{
    [SerializeField] private VRHeadTracking head;
    [SerializeField] private Collider routeButton;
    [SerializeField] private Collider freeButton;
    [SerializeField] private Collider quitButton;
    [SerializeField] private Color normalColor = new Color(0.82f, 0.82f, 0.82f, 1f);
    [SerializeField] private Color hoverColor = Color.white;
    [SerializeField] private float hoverScale = 1.06f;

    public event Action RouteChosen;
    public event Action FreeChosen;
    public event Action QuitChosen;

    private bool _triggerWasDown;

    public void Show(bool visible)
    {
        gameObject.SetActive(visible);
    }

    private void Update()
    {
        Collider hovered = null;
        bool click = false;

        if (TryGetControllerRay(out Ray controllerRay, out bool triggerDown))
        {
            hovered = Pick(controllerRay);
            click = triggerDown && !_triggerWasDown;
            _triggerWasDown = triggerDown;
        }
        else
        {
#if ENABLE_INPUT_SYSTEM
            Mouse mouse = Mouse.current;
            Camera cam = Camera.main;
            if (mouse != null && cam != null)
            {
                hovered = Pick(cam.ScreenPointToRay(mouse.position.ReadValue()));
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

    // Направление правого контроллера (если его нет — левого)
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

    private Collider Pick(Ray r)
    {
        foreach (var c in new[] { routeButton, freeButton, quitButton })
            if (c != null && c.Raycast(r, out _, 10f))
                return c;
        return null;
    }

    private void Highlight(Collider button, Collider hovered)
    {
        if (button == null) return;
        bool on = button == hovered;
        var image = button.GetComponent<Image>();
        if (image != null) image.color = on ? hoverColor : normalColor;
        float scale = Mathf.MoveTowards(button.transform.localScale.x, on ? hoverScale : 1f, Time.unscaledDeltaTime * 0.6f);
        button.transform.localScale = Vector3.one * scale;
    }
}
