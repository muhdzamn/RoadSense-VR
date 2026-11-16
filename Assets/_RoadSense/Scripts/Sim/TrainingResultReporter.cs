using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
#if !UNITY_WEBGL
using System.IO;
using System.Net.WebSockets;
using System.Threading;
#else
using System.Runtime.InteropServices;
#endif
using UnityEngine;
using UnityEngine.InputSystem;

namespace RoadSense.Sim
{
    /// <summary>Real values captured at a scenario's terminal completion. Optional values are never fabricated.</summary>
    public sealed class TrainingResultData
    {
        public string submissionId, scenarioName, result;
        public float score, duration, reaction, rulesScore, controlScore, parkingScore, safetyScore;
        public bool hasScore, hasDuration, hasReaction, hasRulesScore, hasControlScore, hasParkingScore, hasSafetyScore;

        public static TrainingResultData Capture(string scenarioName, string passFail, float durationSeconds, float reactionSeconds = -1f, int scoreOverride = -1)
        {
            var data = new TrainingResultData
            {
                submissionId = Guid.NewGuid().ToString("N"),
                scenarioName = scenarioName,
                result = passFail == "PASS" || passFail == "FAIL" ? passFail : null,
                duration = durationSeconds,
                hasDuration = durationSeconds >= 0f && float.IsFinite(durationSeconds),
                reaction = reactionSeconds,
                hasReaction = reactionSeconds > 0f && float.IsFinite(reactionSeconds)
            };
            var scoring = DrivingScore.Instance;
            if (scoring)
            {
                data.hasScore = true; data.score = scoring.Overall;
                data.hasRulesScore = true; data.rulesScore = scoring.rules;
                data.hasControlScore = true; data.controlScore = scoring.control;
                data.hasParkingScore = true; data.parkingScore = scoring.parking;
                data.hasSafetyScore = true; data.safetyScore = scoring.safety;
            }
            // The scenario's own score (the one shown on its result screen) wins over the global DrivingScore.
            if (scoreOverride >= 0) { data.hasScore = true; data.score = scoreOverride; }
            return data;
        }

        public string ToJson()
        {
            var json = new StringBuilder(320);
            json.Append("{\"type\":\"trainingResult\"");
            Add(json, "submissionId", submissionId);
            Add(json, "scenarioName", scenarioName);
            if (!string.IsNullOrEmpty(result)) Add(json, "result", result);
            if (hasScore) Add(json, "score", score);
            if (hasDuration) Add(json, "duration", duration);
            if (hasReaction) Add(json, "reaction", reaction);
            if (hasRulesScore) Add(json, "rulesScore", rulesScore);
            if (hasControlScore) Add(json, "controlScore", controlScore);
            if (hasParkingScore) Add(json, "parkingScore", parkingScore);
            if (hasSafetyScore) Add(json, "safetyScore", safetyScore);
            return json.Append('}').ToString();
        }
        static void Add(StringBuilder json, string name, string value) => json.Append(',').Append(Quote(name)).Append(':').Append(Quote(value ?? ""));
        static void Add(StringBuilder json, string name, float value) => json.Append(',').Append(Quote(name)).Append(':').Append(value.ToString("0.###", CultureInfo.InvariantCulture));
        static string Quote(string value)
        {
            var quoted = new StringBuilder(value.Length + 2).Append('"');
            foreach (char character in value)
            {
                switch (character)
                {
                    case '"': quoted.Append("\\\""); break;
                    case '\\': quoted.Append("\\\\"); break;
                    case '\n': quoted.Append("\\n"); break;
                    case '\r': quoted.Append("\\r"); break;
                    case '\t': quoted.Append("\\t"); break;
                    case '\b': quoted.Append("\\b"); break;
                    case '\f': quoted.Append("\\f"); break;
                    default:
                        if (character < 32) quoted.Append("\\u").Append(((int)character).ToString("x4", CultureInfo.InvariantCulture));
                        else quoted.Append(character);
                        break;
                }
            }
            return quoted.Append('"').ToString();
        }
    }

    /// <summary>Single shared Unity WebSocket client. No Firebase secret or UID is stored in Unity.</summary>
    public sealed class TrainingResultReporter : MonoBehaviour
    {
        public static TrainingResultReporter Instance { get; private set; }
        public string webSocketUrl = "ws://127.0.0.1:8086/ws";
        public string Status { get; private set; } = "Not connected";
        public bool Connected { get; private set; }
        public int ConnectionAttempts { get; private set; }
        public string LastServerMessage { get; private set; } = "";
        public int PendingCount => pending.Count;

        readonly List<TrainingResultData> pending = new List<TrainingResultData>();
        readonly HashSet<string> knownSubmissions = new HashSet<string>();
        readonly Dictionary<string, TaskCompletionSource<bool>> acknowledgements = new Dictionary<string, TaskCompletionSource<bool>>();
#if !UNITY_WEBGL
        ClientWebSocket socket;
        CancellationTokenSource lifetime;
#else
        TaskCompletionSource<bool> webGlAuthentication;
#endif
        bool connecting, flushing, expanded;
        string linkCode = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void CreateSharedReporter() => EnsureInstance();
        public static TrainingResultReporter EnsureInstance()
        {
            if (Instance) return Instance;
            var existing = FindAnyObjectByType<TrainingResultReporter>(FindObjectsInactive.Include);
            if (existing) { Instance = existing; return existing; }
            var go = new GameObject("Training Result Reporter");
            Instance = go.AddComponent<TrainingResultReporter>();
            return Instance;
        }
        void Awake()
        {
            if (Instance && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
#if !UNITY_WEBGL
            lifetime = new CancellationTokenSource();
#endif
        }

#if UNITY_WEBGL && !UNITY_EDITOR
        // NEW: in the browser build, connect to the website login as soon as the game starts.
        async void Start()
        {
            await Connect(webSocketUrl, "browser");
        }
#endif

        public static void ReportCompleted(string scenarioName, string passFail, float durationSeconds, float reactionSeconds = -1f, int scoreOverride = -1)
        {
            EnsureInstance().Report(TrainingResultData.Capture(scenarioName, passFail, durationSeconds, reactionSeconds, scoreOverride));
        }
        public async void Report(TrainingResultData result)
        {
            if (result == null || string.IsNullOrEmpty(result.submissionId) || !knownSubmissions.Add(result.submissionId)) return;
            pending.Add(result);
            Status = Connected ? "Saving result…" : "Result queued — connect with F2";
#if UNITY_WEBGL && !UNITY_EDITOR
            // NEW: if the connection was not ready yet, try again before saving.
            if (!Connected && !connecting) await Connect(webSocketUrl, "browser");
#endif
            await FlushPending();
        }
        public async void ConnectFromUi(string url, string code)
        {
            webSocketUrl = url;
            await Connect(url, code);
        }
        public async Task<bool> Connect(string url, string code)
        {
            if (connecting) return false;
            connecting = true; Connected = false; Status = "Connecting…"; ConnectionAttempts++;
            try
            {
                if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != "ws" && uri.Scheme != "wss"))
                    throw new InvalidOperationException("Use a valid ws:// or wss:// backend address.");
                if (uri.Scheme == "ws" && uri.Host != "127.0.0.1" && uri.Host != "localhost" && uri.Host != "::1")
                    throw new InvalidOperationException("Remote training connections require wss://.");
                if (string.IsNullOrWhiteSpace(code)) throw new InvalidOperationException("Paste the website Unity connection code.");
                await CloseSocket();
                string authentication = JsonUtility.ToJson(new UnityAuthentication { type = "authenticateUnity", linkCode = code.Trim() });
#if UNITY_WEBGL
                webGlAuthentication = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                RoadSenseTrainingConnect(name, uri.AbsoluteUri, authentication);
                var completed = await Task.WhenAny(webGlAuthentication.Task, Task.Delay(15000));
                if (completed != webGlAuthentication.Task || !await webGlAuthentication.Task)
                    throw new TimeoutException("The backend did not authenticate Unity.");
#else
                lifetime?.Cancel(); lifetime = new CancellationTokenSource();
                var candidate = new ClientWebSocket();
                await candidate.ConnectAsync(uri, lifetime.Token);
                socket = candidate;
                await SendText(candidate, authentication, lifetime.Token);
                string response = await ReceiveText(candidate, lifetime.Token);
                LastServerMessage = response;
                var message = JsonUtility.FromJson<ServerMessage>(response);
                if (message == null || message.type != "authenticated") throw new InvalidOperationException(message != null && !string.IsNullOrEmpty(message.message) ? message.message : "Unity authentication failed.");
                _ = ReceiveLoop(candidate, lifetime.Token);
#endif
                Connected = true; Status = "Connected"; linkCode = "";
                await FlushPending();
                return true;
            }
            catch (Exception error)
            {
                Connected = false; Status = "Connection failed: " + Short(error.Message);
                return false;
            }
            finally { connecting = false; }
        }
        async Task FlushPending()
        {
            if (!Connected || flushing) return;
            flushing = true;
            try
            {
                while (Connected && pending.Count > 0)
                {
                    var result = pending[0];
                    var acknowledgement = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                    acknowledgements[result.submissionId] = acknowledgement;
                    Status = "Saving " + result.scenarioName + "…";
                    await SendPayload(result.ToJson());
                    var completed = await Task.WhenAny(acknowledgement.Task, Task.Delay(15000));
                    acknowledgements.Remove(result.submissionId);
                    if (completed != acknowledgement.Task || !await acknowledgement.Task) throw new TimeoutException("The backend did not confirm the result.");
                    pending.RemoveAt(0); Status = "History saved";
                }
            }
            catch (Exception error) { Status = "Save failed — reconnect to retry: " + Short(error.Message); }
            finally { flushing = false; }
        }
        async Task SendPayload(string json)
        {
#if UNITY_WEBGL
            RoadSenseTrainingSend(json);
            await Task.CompletedTask;
#else
            await SendText(socket, json, lifetime.Token);
#endif
        }
#if !UNITY_WEBGL
        async Task ReceiveLoop(ClientWebSocket activeSocket, CancellationToken token)
        {
            try
            {
                while (!token.IsCancellationRequested && activeSocket.State == WebSocketState.Open)
                {
                    var message = JsonUtility.FromJson<ServerMessage>(await ReceiveText(activeSocket, token));
                    if (message == null || string.IsNullOrEmpty(message.submissionId)) continue;
                    if (acknowledgements.TryGetValue(message.submissionId, out var waiter))
                        waiter.TrySetResult(message.type == "trainingResultSaved");
                }
            }
            catch { }
            finally
            {
                if (socket == activeSocket)
                {
                    Connected = false;
                    if (pending.Count > 0) Status = "Disconnected — reconnect to save queued results";
                    foreach (var waiter in acknowledgements.Values) waiter.TrySetResult(false);
                }
            }
        }
        static async Task SendText(ClientWebSocket target, string text, CancellationToken token)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            await target.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, token);
        }
        static async Task<string> ReceiveText(ClientWebSocket target, CancellationToken token)
        {
            var buffer = new byte[8192];
            using (var stream = new MemoryStream())
            {
                WebSocketReceiveResult received;
                do
                {
                    received = await target.ReceiveAsync(new ArraySegment<byte>(buffer), token);
                    if (received.MessageType == WebSocketMessageType.Close) throw new InvalidOperationException("The backend closed the connection.");
                    stream.Write(buffer, 0, received.Count);
                    if (stream.Length > 8192) throw new InvalidOperationException("Backend message was too large.");
                } while (!received.EndOfMessage);
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }
        async Task CloseSocket()
        {
            var old = socket; socket = null; Connected = false;
            if (old == null) return;
            try { if (old.State == WebSocketState.Open) await old.CloseAsync(WebSocketCloseStatus.NormalClosure, "Reconnecting", CancellationToken.None); }
            catch { }
            old.Dispose();
        }
#else
        [DllImport("__Internal")] static extern void RoadSenseTrainingConnect(string gameObject, string url, string authenticationJson);
        [DllImport("__Internal")] static extern void RoadSenseTrainingSend(string json);
        [DllImport("__Internal")] static extern void RoadSenseTrainingClose();
        public void OnWebSocketMessage(string json)
        {
            LastServerMessage = json;
            var message = JsonUtility.FromJson<ServerMessage>(json);
            if (message == null) return;
            if (!Connected && message.type == "authenticated")
            {
                Connected = true; Status = "Connected"; linkCode = "";
                webGlAuthentication?.TrySetResult(true);
                return;
            }
            if (message.type == "error")
            {
                Status = message.message ?? "The backend rejected the request.";
                webGlAuthentication?.TrySetResult(false);
            }
            if (!string.IsNullOrEmpty(message.submissionId) && acknowledgements.TryGetValue(message.submissionId, out var waiter))
                waiter.TrySetResult(message.type == "trainingResultSaved");
        }
        public void OnWebSocketError(string error)
        {
            Status = "Connection failed: " + Short(error);
            webGlAuthentication?.TrySetResult(false);
        }
        public void OnWebSocketClose(string unused)
        {
            Connected = false;
            if (pending.Count > 0) Status = "Disconnected — reconnect to save queued results";
            foreach (var waiter in acknowledgements.Values) waiter.TrySetResult(false);
        }
        Task CloseSocket()
        {
            Connected = false; RoadSenseTrainingClose();
            return Task.CompletedTask;
        }
#endif
        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard[Key.F2].wasPressedThisFrame) expanded = !expanded;
        }
        void OnGUI()
        {
            float width = 390f, height = expanded ? 194f : 48f;
            var area = new Rect(Screen.width - width - 12f, 12f, width, height);
            GUI.Box(area, GUIContent.none);
            GUI.Label(new Rect(area.x + 10f, area.y + 6f, width - 20f, 30f), "Training history [F2]: " + Status);
            if (!expanded) return;
            GUI.Label(new Rect(area.x + 10f, area.y + 45f, 110f, 26f), "Backend");
            webSocketUrl = GUI.TextField(new Rect(area.x + 120f, area.y + 45f, width - 130f, 26f), webSocketUrl);
            GUI.Label(new Rect(area.x + 10f, area.y + 79f, 110f, 26f), "Unity code");
            linkCode = GUI.TextField(new Rect(area.x + 120f, area.y + 79f, width - 130f, 26f), linkCode);
            GUI.enabled = !connecting;
            if (GUI.Button(new Rect(area.x + 10f, area.y + 116f, width - 20f, 30f), "Connect this user")) ConnectFromUi(webSocketUrl, linkCode);
            GUI.enabled = true;
            GUI.Label(new Rect(area.x + 10f, area.y + 151f, width - 20f, 32f), "Create the code on the website Training History panel. No password is used.");
        }
        async void OnDestroy()
        {
            if (Instance == this) Instance = null;
#if !UNITY_WEBGL
            lifetime?.Cancel();
#endif
            await CloseSocket();
        }
        static string Short(string value) => string.IsNullOrEmpty(value) ? "unknown error" : value.Length <= 65 ? value : value.Substring(0, 65);
        [Serializable] sealed class UnityAuthentication { public string type, linkCode; }
        [Serializable] sealed class ServerMessage { public string type, submissionId, historyId, code, message; public bool duplicate; }
    }
}