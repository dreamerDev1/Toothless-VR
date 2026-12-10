using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace TactSuitIntegration
{
    // Точка вибрации: x, y от 0 до 1 по поверхности устройства, сила 0..100.
    // На жилете спереди x = 0 — левый бок игрока, x = 1 — правый; y = 0 — верх.
    public struct TactPoint
    {
        public float x, y;
        public int intensity;
        public TactPoint(float x, float y, int intensity) { this.x = x; this.y = y; this.intensity = intensity; }
    }

    // Добавьте этот компонент на один активный объект первой сцены.
    [DisallowMultipleComponent]
    public sealed class TactSuitHaptics : MonoBehaviour
    {
        public enum Side { Both, Front, Back, Left, Right }

        public static TactSuitHaptics Instance { get; private set; }
        [SerializeField, Range(0f, 1f)] float strength = 1f;
        BhapticsVest m_Vest;

        public bool IsVestConnected => m_Vest?.Connected == true;
        public string Status => m_Vest?.Status ?? "Подключение TactSuit доступно в Windows.";

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(this);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);
        }

        void OnEnable()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            if (Instance == this)
                m_Vest = new BhapticsVest(Application.identifier, Application.productName);
#endif
        }

        void Update() => m_Vest?.Tick(Time.realtimeSinceStartup);

        void OnDisable()
        {
            m_Vest?.Dispose();
            m_Vest = null;
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public bool PlayPulse(float intensity, float seconds, Side side = Side.Both)
            => m_Vest?.Play(Mathf.Clamp01(intensity) * strength, seconds, side) == true;

        public bool PlayImpact(Vector3 localImpact, float intensity)
        {
            Side side = Side.Both;
            if (localImpact.sqrMagnitude > 0.0001f)
            {
                side = Mathf.Abs(localImpact.x) > Mathf.Abs(localImpact.z)
                    ? (localImpact.x < 0f ? Side.Left : Side.Right)
                    : (localImpact.z < 0f ? Side.Back : Side.Front);
            }
            return PlayPulse(intensity, 0.28f, side);
        }

        public void StopGameplay() => m_Vest?.StopGameplay();

        // Произвольный рисунок вибрации. position: VestFront, VestBack, Head, ForearmL, ForearmR, HandL, HandR.
        // Кадр с тем же key заменяет предыдущий — так можно слать вибрацию непрерывно.
        public bool PlayPoints(string key, string position, IList<TactPoint> points, int durationMillis)
            => m_Vest?.PlayPoints(key, position, points, strength, durationMillis) == true;

        // Подходит для UI Button.onClick и для проверки в инспекторе в Play Mode.
        [ContextMenu("Проверить жилет")]
        public void TestVest()
        {
            if (!Application.isPlaying)
                return;
            bool queued = m_Vest?.Play(strength * 0.7f, 0.35f, Side.Both, true) == true;
            Debug.Log(queued ? "[TactSuit] Пробный импульс поставлен в очередь." :
                strength <= 0f ? "[TactSuit] Увеличьте Strength." : "[TactSuit] " + Status);
        }
    }

    // Локальный интерфейс bHaptics Player. Формат кадров опубликован в C# примере bHaptics:
    // https://github.com/bhaptics/haptic-library/tree/master/samples/csharp/src/Bhaptics.Tact
    internal sealed class BhapticsVest : IDisposable
    {
        readonly Uri m_PlayerUri;
        const string Front = "VestFront", Back = "VestBack", GameplayPrefix = "Unity.Game.";
        const int MaxQueued = 24;
        readonly List<Command> m_Pending = new List<Command>();
        readonly HashSet<string> m_GameplayKeys = new HashSet<string>();
        ClientWebSocket m_Socket;
        CancellationTokenSource m_Connection;
        Task m_Connect, m_Send;
        Task<string> m_Receive;
        float m_RetryAt;
        bool m_VestPresent;

        public bool Connected => m_Socket?.State == WebSocketState.Open && m_VestPresent;
        public string Status => Connected ? "Жилет подключён к игре." :
            m_Socket?.State == WebSocketState.Open ? "Player отвечает. Подключите жилет в разделе Device." :
            "Нет связи с bHaptics Player. Откройте Player на этом ПК.";

        public void Tick(float now)
        {
            if (m_Socket == null)
            {
                if (now < m_RetryAt)
                    return;
                m_RetryAt = now + 2f;
                m_Socket = new ClientWebSocket();
                m_Connection = new CancellationTokenSource(1500);
                m_Connect = m_Socket.ConnectAsync(m_PlayerUri, m_Connection.Token);
                return;
            }

            if (m_Connect != null)
            {
                if (!m_Connect.IsCompleted)
                    return;
                if (Failed(m_Connect))
                {
                    Dispose();
                    return;
                }
                m_Connect = null;
                m_Connection.Dispose();
                m_Connection = new CancellationTokenSource();
            }

            if (m_Socket.State != WebSocketState.Open || Failed(m_Send) || Failed(m_Receive))
            {
                Dispose();
                return;
            }

            if (m_Receive?.IsCompleted == true)
            {
                string message = m_Receive.Result;
                if (message == null)
                {
                    Dispose();
                    return;
                }
                var status = JsonUtility.FromJson<PlayerStatus>(message);
                if (status?.ConnectedPositions != null)
                {
                    bool present = Array.Exists(status.ConnectedPositions,
                        value => value == "Vest" || value == Front || value == Back);
                    if (present != m_VestPresent)
                        Debug.Log(present ? "[TactSuit] жилет подключён" : "[TactSuit] жилет отключён");
                    m_VestPresent = present;
                }
                m_Receive = null;
            }
            m_Receive ??= ReceiveStatus(m_Socket, m_Connection.Token);

            if (m_Pending.Count == 0 || m_Send?.IsCompleted == false)
                return;
            if (Connected)
            {
                string json = BuildRequest();
                m_Send = m_Socket.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(json)),
                    WebSocketMessageType.Text, true, m_Connection.Token);
            }
            m_Pending.Clear();
        }

        string BuildRequest()
        {
            var json = new StringBuilder("{\"Register\":[],\"Submit\":[");
            for (int i = 0; i < m_Pending.Count; i++)
            {
                if (i > 0) json.Append(',');
                var command = m_Pending[i];
                json.Append(command.Frame == null
                    ? JsonUtility.ToJson(new StopCommand { type = command.type, key = command.key })
                    : JsonUtility.ToJson(command));
            }
            return json.Append("]}").ToString();
        }

        public BhapticsVest(string appId, string appName)
        {
            m_PlayerUri = new Uri("ws://127.0.0.1:15881/v2/feedbacks?app_id=" +
                Uri.EscapeDataString(appId) + "&app_name=" + Uri.EscapeDataString(appName));
        }

        public bool Play(float strength, float seconds, TactSuitHaptics.Side side, bool test = false)
        {
            int intensity = Mathf.RoundToInt(55f * strength);
            if (!Connected || intensity < 1 || seconds <= 0f || m_Pending.Count > MaxQueued - 2)
                return false;

            int duration = Mathf.Clamp(Mathf.RoundToInt(seconds * 1000f), 100, 450);
            string key = test ? "Unity.Test." : GameplayPrefix;
            float x = side == TactSuitHaptics.Side.Left ? 0.18f : side == TactSuitHaptics.Side.Right ? 0.82f : 0.5f;
            if (side != TactSuitHaptics.Side.Back)
                AddFrame(key, Front, x, intensity, duration, !test);
            if (side != TactSuitHaptics.Side.Front)
                AddFrame(key, Back, 1f - x, intensity, duration, !test);
            return true;
        }

        public bool PlayPoints(string key, string position, IList<TactPoint> points, float strength, int durationMillis)
        {
            if (!Connected || points == null || points.Count == 0)
                return false;
            m_Pending.RemoveAll(c => c.key == key);           // в очереди только свежий кадр для этого ключа
            if (m_Pending.Count >= MaxQueued)
                return false;
            var path = new PathPoint[points.Count];
            for (int i = 0; i < path.Length; i++)
                path[i] = new PathPoint
                {
                    x = Mathf.Clamp01(points[i].x), y = Mathf.Clamp01(points[i].y),
                    intensity = Mathf.Clamp(Mathf.RoundToInt(points[i].intensity * strength), 0, 100),
                    motorCount = 3
                };
            m_Pending.Add(new Command
            {
                type = "frame", key = key,
                Frame = new Frame { position = position, durationMillis = Mathf.Max(100, durationMillis), pathPoints = path }
            });
            return true;
        }

        void AddFrame(string key, string position, float x, int intensity, int duration, bool gameplay)
        {
            key += position;
            m_Pending.Add(new Command
            {
                type = "frame", key = key,
                Frame = new Frame
                {
                    position = position, durationMillis = duration,
                    pathPoints = new[] { new PathPoint { x = x, y = 0.5f, intensity = intensity, motorCount = 3 } }
                }
            });
            if (gameplay)
                m_GameplayKeys.Add(key);
        }

        public void StopGameplay()
        {
            m_Pending.RemoveAll(c => c.key.StartsWith(GameplayPrefix, StringComparison.Ordinal));
            if (Connected)
                foreach (string key in m_GameplayKeys)
                    m_Pending.Add(new Command { type = "turnOff", key = key });
            m_GameplayKeys.Clear();
        }

        public void Dispose()
        {
            m_Connection?.Cancel();
            m_Socket?.Dispose();
            m_Connection?.Dispose();
            m_Connection = null;
            m_Socket = null;
            m_Connect = null;
            m_Send = null;
            m_Receive = null;
            m_VestPresent = false;
            m_Pending.Clear();
            m_GameplayKeys.Clear();
        }

        static bool Failed(Task task)
        {
            if (task?.IsFaulted == true)
            {
                _ = task.Exception;
                return true;
            }
            return task?.IsCanceled == true;
        }

        static async Task<string> ReceiveStatus(ClientWebSocket socket, CancellationToken token)
        {
            var chunk = new byte[2048];
            using var message = new MemoryStream();
            WebSocketReceiveResult result;
            do
            {
                result = await socket.ReceiveAsync(new ArraySegment<byte>(chunk), token).ConfigureAwait(false);
                if (result.MessageType != WebSocketMessageType.Text || message.Length + result.Count > 65536)
                    return null;
                message.Write(chunk, 0, result.Count);
            } while (!result.EndOfMessage);
            return Encoding.UTF8.GetString(message.GetBuffer(), 0, (int)message.Length);
        }

        [Serializable] sealed class PlayerStatus { public string[] ConnectedPositions = null; }
        [Serializable] struct StopCommand { public string type, key; }
        [Serializable] sealed class Command { public string type, key; public Frame Frame; }
        [Serializable] sealed class Frame
        {
            public string position;
            public int durationMillis;
            public PathPoint[] pathPoints;
            public int[] dotPoints = Array.Empty<int>();
        }
        [Serializable] struct PathPoint { public float x, y; public int intensity, motorCount; }
    }
}

