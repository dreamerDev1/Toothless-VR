using System.Collections;
using UnityEngine;
using UnityEngine.Splines;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif


public class GameFlow : MonoBehaviour
{
    [Header("Дракон")]
    [SerializeField] private Transform flight;
    [SerializeField] private SplineAnimate route;
    [SerializeField] private FaceAlongPath faceAlongPath;
    [SerializeField] private FreeFlightController freeFlight;
    [SerializeField] private FlightTracker tracker;
    [SerializeField] private DragonAudio dragonAudio;
    [SerializeField] private DragonFlightMotion capsule;
    [SerializeField] private FireRings rings;

    [Header("Игрок")]
    [SerializeField] private VRHeadTracking head;
    [SerializeField] private SteeringInput steering;
    [SerializeField] private GameMenu menu;
    [SerializeField] private ScreenFade fade;

    [Header("Время")]
    [SerializeField] private float fadeTime = 0.8f;
    [SerializeField] private float freeFlightLength = 137f;   
    [SerializeField] private float routeRampTime = 3f;     

    private Vector3 _startPosition;
    private Quaternion _startRotation;
    private bool _busy;
    private bool _inFlight;
    private float _freeFlightEnd;
    private bool _routeRunning;
    private float _routeClock;     // сколько секунд идёт полёт по маршруту
    private float _routeTime;      // где дракон на маршруте 

    private void Awake()
    {
        _startPosition = flight.position;
        _startRotation = flight.rotation;
        menu.RouteChosen += () => StartCoroutine(StartFlight(false));
        menu.FreeChosen += () => StartCoroutine(StartFlight(true));
        menu.QuitChosen += Quit;
        
        route.Easing = SplineAnimate.EasingMode.None;
        route.Completed += () => StartCoroutine(EndRoute());
    }

    private IEnumerator Start()
    {
        ResetDragon();
        menu.Show(true);
        yield return fade.FadeTo(0f, fadeTime);
    }

    private void Update()
    {
        if (_routeRunning) DriveRoute();
        if (!_inFlight || _busy) return;

        bool exit = ControllerInput.SecondaryPressed(true) || ControllerInput.SecondaryPressed(false);
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) exit = true;
#endif
        if (freeFlight.enabled && Time.time > _freeFlightEnd) exit = true;
       
        if (_routeRunning && route.Duration - _routeTime <= fadeTime + 0.3f) exit = true;
        if (exit) StartCoroutine(BackToMenu());
    }

    private IEnumerator StartFlight(bool free)
    {
        if (_busy) yield break;
        _busy = true;
        yield return fade.FadeTo(1f, fadeTime);

        menu.Show(false);
        ResetDragon();
        head.Recenter();
        steering.CaptureNeutral();
        capsule.FollowFlight();
        dragonAudio.PlayMusic();

        if (free)
        {
            freeFlight.enabled = true;
            _freeFlightEnd = Time.time + freeFlightLength;
            if (rings != null) rings.Begin();
        }
        else
        {
            route.enabled = true;
            faceAlongPath.enabled = true;
            route.Restart(false);
            _routeClock = 0f;
            _routeTime = 0f;
            _routeRunning = true;
        }

        _inFlight = true;
        yield return fade.FadeTo(0f, fadeTime);
        _busy = false;
    }

    private void DriveRoute()
    {
        _routeClock += Time.deltaTime;
        float ramp = Mathf.SmoothStep(0f, 1f, _routeClock / routeRampTime);
        _routeTime = Mathf.Min(_routeTime + Time.deltaTime * ramp, route.Duration);
        route.ElapsedTime = _routeTime;
    }

    // Запасной выход
    private IEnumerator EndRoute()
    {
        if (_inFlight) yield return BackToMenu();
    }

    private IEnumerator BackToMenu()
    {
        if (_busy) yield break;
        _busy = true;
        _inFlight = false;
        capsule.ReturnToNeutral();
        dragonAudio.StopMusic(fadeTime);
        yield return fade.FadeTo(1f, fadeTime);

        ResetDragon();
        head.Recenter();
        menu.Show(true);
        yield return fade.FadeTo(0f, fadeTime);
        _busy = false;
    }

    // Дракон снова стоит на стартовой скале
    private void ResetDragon()
    {
        freeFlight.enabled = false;
        _routeRunning = false;
        if (rings != null) rings.End();
        route.Pause();
        route.enabled = false;
        faceAlongPath.enabled = false;
        flight.SetPositionAndRotation(_startPosition, _startRotation);
        tracker.ResetTracking();
    }

    private void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
