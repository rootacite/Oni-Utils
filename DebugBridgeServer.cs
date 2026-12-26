using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;

namespace OniUtils
{
    public sealed class DebugHttpRequest
    {
        public string Method { get; internal set; }
        public string Path { get; internal set; }
        public string RawUrl { get; internal set; }
        public Dictionary<string, string> Query { get; internal set; }
        public Dictionary<string, string> Headers { get; internal set; }
        public byte[] BodyBytes { get; internal set; }
        public string BodyText { get; internal set; }

        public string GetQuery(string key, string fallback = null)
        {
            if (Query != null && key != null && Query.TryGetValue(key, out string val))
            {
                return val;
            }
            return fallback;
        }

        public int GetQueryInt(string key, int fallback, int minValue, int maxValue)
        {
            string raw = GetQuery(key);
            if (string.IsNullOrEmpty(raw))
            {
                return fallback;
            }
            if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
            {
                if (parsed < minValue) return minValue;
                if (parsed > maxValue) return maxValue;
                return parsed;
            }
            return fallback;
        }
    }

    public sealed class DebugHttpResponse
    {
        public int StatusCode { get; set; } = 200;
        public string ContentType { get; set; } = "application/json; charset=utf-8";
        public string BodyText { get; set; } = "";

        private static readonly JsonSerializerSettings JsonSettings = new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            ReferenceLoopHandling = ReferenceLoopHandling.Ignore
        };

        public static DebugHttpResponse Json(object payload, int status = 200)
        {
            string json = JsonConvert.SerializeObject(payload, JsonSettings);
            return new DebugHttpResponse
            {
                StatusCode = status,
                ContentType = "application/json; charset=utf-8",
                BodyText = json
            };
        }

        public static DebugHttpResponse Text(string text, int status = 200)
        {
            return new DebugHttpResponse
            {
                StatusCode = status,
                ContentType = "text/plain; charset=utf-8",
                BodyText = text ?? ""
            };
        }

        public static DebugHttpResponse Error(int status, string message, string detail = null)
        {
            return Json(new
            {
                ok = false,
                error = message ?? "Unknown error",
                detail
            }, status);
        }
    }

    public delegate DebugHttpResponse DebugRouteHandler(DebugHttpRequest request);

    public sealed class DebugRouteInfo
    {
        [JsonProperty("method")]
        public string Method { get; set; }

        [JsonProperty("path")]
        public string Path { get; set; }

        [JsonProperty("owner")]
        public string OwnerModuleId { get; set; }
    }

    public sealed class DebugBridgeLogEntry
    {
        [JsonProperty("seq")]
        public long Seq { get; set; }

        [JsonProperty("utc")]
        public string Utc { get; set; }

        [JsonProperty("level")]
        public string Level { get; set; }

        [JsonProperty("source")]
        public string Source { get; set; }

        [JsonProperty("message")]
        public string Message { get; set; }
    }

    public static class DebugBridgeLogBuffer
    {
        private const int Capacity = 500;
        private static readonly object LockObj = new object();
        private static readonly Queue<DebugBridgeLogEntry> Entries = new Queue<DebugBridgeLogEntry>(Capacity);
        private static long nextSeq = 1;

        public static void Add(string source, string message, string level = "INFO")
        {
            lock (LockObj)
            {
                if (Entries.Count >= Capacity)
                {
                    Entries.Dequeue();
                }
                Entries.Enqueue(new DebugBridgeLogEntry
                {
                    Seq = nextSeq++,
                    Utc = System.DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                    Level = string.IsNullOrEmpty(level) ? "INFO" : level,
                    Source = string.IsNullOrEmpty(source) ? "core" : source,
                    Message = message ?? ""
                });
            }
        }

        public static List<DebugBridgeLogEntry> GetRecent(int limit = 100)
        {
            if (limit < 1) limit = 1;
            if (limit > Capacity) limit = Capacity;

            lock (LockObj)
            {
                DebugBridgeLogEntry[] all = Entries.ToArray();
                int start = Math.Max(0, all.Length - limit);
                List<DebugBridgeLogEntry> result = new List<DebugBridgeLogEntry>(all.Length - start);
                for (int i = start; i < all.Length; i++)
                {
                    result.Add(all[i]);
                }
                return result;
            }
        }
    }

    public static class DebugBridgeProbeTarget
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        public static string GetProbeValue()
        {
            return "base";
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static int ComputeProbeMetric(int x)
        {
            return x * 2;
        }
    }

    public static class DebugBridgeRegistry
    {
        private sealed class RouteRecord
        {
            public string OwnerModuleId;
            public string Method;
            public string Path;
            public DebugRouteHandler Handler;
        }

        private static readonly object LockObj = new object();
        private static readonly Dictionary<string, RouteRecord> Routes =
            new Dictionary<string, RouteRecord>(StringComparer.OrdinalIgnoreCase);

        public static string NormalizePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return "/";
            }

            string trimmed = path.Trim();
            if (!trimmed.StartsWith("/", StringComparison.Ordinal))
            {
                trimmed = "/" + trimmed;
            }

            if (trimmed.Length > 1)
            {
                trimmed = trimmed.TrimEnd('/');
                if (trimmed.Length == 0)
                {
                    trimmed = "/";
                }
            }

            return trimmed;
        }

        private static string MakeKey(string method, string path)
        {
            string m = string.IsNullOrWhiteSpace(method) ? "GET" : method.Trim().ToUpperInvariant();
            string p = NormalizePath(path);
            return m + " " + p;
        }

        public static void RegisterRoute(string ownerModuleId, string method, string path, DebugRouteHandler handler)
        {
            if (handler == null)
            {
                throw new ArgumentNullException(nameof(handler));
            }

            string normMethod = string.IsNullOrWhiteSpace(method) ? "GET" : method.Trim().ToUpperInvariant();
            string normPath = NormalizePath(path);
            string owner = string.IsNullOrWhiteSpace(ownerModuleId) ? "core" : ownerModuleId.Trim();
            string key = normMethod + " " + normPath;

            lock (LockObj)
            {
                Routes[key] = new RouteRecord
                {
                    OwnerModuleId = owner,
                    Method = normMethod,
                    Path = normPath,
                    Handler = handler
                };
            }
        }

        public static int UnregisterModuleRoutes(string ownerModuleId)
        {
            if (string.IsNullOrWhiteSpace(ownerModuleId))
            {
                return 0;
            }

            string owner = ownerModuleId.Trim();
            int removed = 0;

            lock (LockObj)
            {
                List<string> toRemove = null;
                foreach (KeyValuePair<string, RouteRecord> kv in Routes)
                {
                    if (string.Equals(kv.Value.OwnerModuleId, owner, StringComparison.Ordinal))
                    {
                        if (toRemove == null)
                        {
                            toRemove = new List<string>();
                        }
                        toRemove.Add(kv.Key);
                    }
                }

                if (toRemove != null)
                {
                    for (int i = 0; i < toRemove.Count; i++)
                    {
                        if (Routes.Remove(toRemove[i]))
                        {
                            removed++;
                        }
                    }
                }
            }

            return removed;
        }

        public static List<string> ListModuleRoutes(string ownerModuleId)
        {
            List<string> list = new List<string>();
            if (string.IsNullOrWhiteSpace(ownerModuleId))
            {
                return list;
            }

            string owner = ownerModuleId.Trim();
            lock (LockObj)
            {
                foreach (RouteRecord rec in Routes.Values)
                {
                    if (string.Equals(rec.OwnerModuleId, owner, StringComparison.Ordinal))
                    {
                        list.Add(rec.Method + " " + rec.Path);
                    }
                }
            }

            list.Sort(StringComparer.OrdinalIgnoreCase);
            return list;
        }

        public static bool TryResolve(string method, string path, out DebugRouteHandler handler)
        {
            string key = MakeKey(method, path);
            lock (LockObj)
            {
                if (Routes.TryGetValue(key, out RouteRecord rec))
                {
                    handler = rec.Handler;
                    return true;
                }
            }

            handler = null;
            return false;
        }

        public static List<DebugRouteInfo> ListRoutes()
        {
            List<DebugRouteInfo> result = new List<DebugRouteInfo>();
            lock (LockObj)
            {
                foreach (RouteRecord rec in Routes.Values)
                {
                    result.Add(new DebugRouteInfo
                    {
                        Method = rec.Method,
                        Path = rec.Path,
                        OwnerModuleId = rec.OwnerModuleId
                    });
                }
            }

            result.Sort((a, b) =>
            {
                int cmpPath = string.Compare(a.Path, b.Path, StringComparison.OrdinalIgnoreCase);
                if (cmpPath != 0) return cmpPath;
                return string.Compare(a.Method, b.Method, StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }
    }

    internal sealed class PendingDebugRequest
    {
        public DebugHttpRequest Request;
        public DebugHttpResponse Response;
        public readonly ManualResetEventSlim Done = new ManualResetEventSlim(false);
    }

    public sealed class DebugBridgeHost : MonoBehaviour
    {
        private static DebugBridgeHost instance;
        private static readonly ConcurrentQueue<PendingDebugRequest> Queue =
            new ConcurrentQueue<PendingDebugRequest>();

        public static bool HasInstance => instance != null;

        public static DebugBridgeHost EnsureHost()
        {
            if (instance != null)
            {
                return instance;
            }

            try
            {
                GameObject existing = GameObject.Find("OniUtils_DebugBridgeHost");
                if (existing != null)
                {
                    instance = existing.GetComponent<DebugBridgeHost>() ?? existing.AddComponent<DebugBridgeHost>();
                    UnityEngine.Object.DontDestroyOnLoad(existing);
                    return instance;
                }

                GameObject go = new GameObject("OniUtils_DebugBridgeHost");
                UnityEngine.Object.DontDestroyOnLoad(go);
                instance = go.AddComponent<DebugBridgeHost>();
                return instance;
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning($"[Oni-Utils][DebugBridge] Deferred host creation: {ex.Message}");
                return null;
            }
        }

        internal static void Enqueue(PendingDebugRequest pending)
        {
            Queue.Enqueue(pending);
        }

        private void Update()
        {
            int processed = 0;
            while (processed < 32 && Queue.TryDequeue(out PendingDebugRequest pending))
            {
                processed++;
                try
                {
                    pending.Response = DebugBridgeServer.ExecuteOnMainThread(pending.Request);
                }
                catch (Exception ex)
                {
                    pending.Response = DebugHttpResponse.Error(500, "Unhandled exception while executing debug route", ex.ToString());
                }
                finally
                {
                    pending.Done.Set();
                }
            }

            HotPatchManager.DispatchUpdate();
        }

        private void OnApplicationQuit()
        {
            DebugBridgeServer.Stop();
        }

        private void OnDestroy()
        {
            if (instance == this)
            {
                instance = null;
            }
        }
    }

    public sealed class DebugBridgeSimTicker : KMonoBehaviour, ISim200ms, ISim1000ms
    {
        public void Sim200ms(float dt)
        {
            HotPatchManager.DispatchSim200ms(dt);
        }

        public void Sim1000ms(float dt)
        {
            HotPatchManager.DispatchSim1000ms(dt);
        }
    }

    [HarmonyPatch(typeof(SaveGame), "OnPrefabInit")]
    public static class SaveGame_OnPrefabInit_DebugBridgePatch
    {
        public static void Postfix(SaveGame __instance)
        {
            if (__instance != null)
            {
                __instance.gameObject.AddOrGet<DebugBridgeSimTicker>();
            }
        }
    }

    [HarmonyPatch(typeof(MainMenu), "OnSpawn")]
    public static class MainMenu_OnSpawn_DebugBridgePatch
    {
        public static void Postfix()
        {
            DebugBridgeServer.EnsureInitialized();
        }
    }

    public static class DebugBridgeServer
    {
        private const int MaxPortFallbackAttempts = 10;
        private const int MaxHeaderBytes = 64 * 1024;
        private const int MaxBodyBytes = 16 * 1024 * 1024;
        private const int MainThreadTimeoutMs = 8000;
        private const string DiscoveryFileName = "debug_server.json";

        private static readonly object LifecycleLock = new object();
        private static TcpListener listener;
        private static Thread acceptThread;
        private static volatile bool running;
        private static long requestCount;

        public static bool IsRunning => running;
        public static int BoundPort { get; private set; }
        public static System.DateTime StartedAtUtc { get; private set; }
        public static long RequestCount => Interlocked.Read(ref requestCount);

        public static string GetDiscoveryFilePath()
        {
            string dir = ModConfig.GetConfigDirectory();
            return Path.Combine(dir, DiscoveryFileName);
        }

        public static void EnsureInitialized()
        {
            DebugBridgeHost.EnsureHost();
            SyncWithConfig();
        }

        public static void SyncWithConfig()
        {
            if (ModConfig.Current.EnableDebugServer)
            {
                DebugBridgeHost.EnsureHost();
                if (!running)
                {
                    Start();
                }
                else
                {
                    int desiredPort = ModConfig.ClampDebugServerPort(ModConfig.Current.DebugServerPort);
                    if (desiredPort != BoundPort && (BoundPort < desiredPort || BoundPort > desiredPort + MaxPortFallbackAttempts))
                    {
                        Stop();
                        Start();
                    }
                }
            }
            else if (running)
            {
                Stop();
            }
        }

        public static void Start()
        {
            lock (LifecycleLock)
            {
                if (running)
                {
                    return;
                }

                DebugBridgeHost.EnsureHost();
                int basePort = ModConfig.ClampDebugServerPort(ModConfig.Current.DebugServerPort);
                TcpListener created = null;
                int chosenPort = -1;
                Exception lastEx = null;

                for (int offset = 0; offset <= MaxPortFallbackAttempts; offset++)
                {
                    int candidatePort = basePort + offset;
                    if (candidatePort > 65535)
                    {
                        break;
                    }

                    try
                    {
                        TcpListener tcp = new TcpListener(IPAddress.Loopback, candidatePort);
                        tcp.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                        tcp.Start(16);
                        created = tcp;
                        chosenPort = candidatePort;
                        break;
                    }
                    catch (Exception ex)
                    {
                        lastEx = ex;
                    }
                }

                if (created == null)
                {
                    string msg = $"Failed to bind loopback debug server starting at port {basePort}: {lastEx?.Message}";
                    UnityEngine.Debug.LogWarning($"[Oni-Utils][DebugBridge] {msg}");
                    DebugBridgeLogBuffer.Add("server", msg, "ERROR");
                    return;
                }

                listener = created;
                BoundPort = chosenPort;
                StartedAtUtc = System.DateTime.UtcNow;
                running = true;

                acceptThread = new Thread(AcceptLoop)
                {
                    Name = "OniUtils_DebugBridgeAccept",
                    IsBackground = true
                };
                acceptThread.Start();

                WriteDiscoveryFile();

                string okMsg = $"Listening on http://127.0.0.1:{BoundPort}/ (pid={Process.GetCurrentProcess().Id})";
                UnityEngine.Debug.Log($"[Oni-Utils][DebugBridge] {okMsg}");
                DebugBridgeLogBuffer.Add("server", okMsg);
            }
        }

        public static void Stop()
        {
            lock (LifecycleLock)
            {
                if (!running && listener == null)
                {
                    return;
                }

                running = false;
                try
                {
                    listener?.Stop();
                }
                catch
                {
                }
                listener = null;
                acceptThread = null;
                BoundPort = 0;

                DeleteDiscoveryFile();
                UnityEngine.Debug.Log("[Oni-Utils][DebugBridge] Stopped.");
                DebugBridgeLogBuffer.Add("server", "Stopped.");
            }
        }

        private static void WriteDiscoveryFile()
        {
            try
            {
                string path = GetDiscoveryFilePath();
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string json = JsonConvert.SerializeObject(new
                {
                    host = "127.0.0.1",
                    port = BoundPort,
                    pid = Process.GetCurrentProcess().Id,
                    startedAtUtc = StartedAtUtc.ToString("o", CultureInfo.InvariantCulture)
                }, Formatting.Indented);
                File.WriteAllText(path, json, new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                UnityEngine.Debug.LogWarning($"[Oni-Utils][DebugBridge] Failed to write discovery file: {ex.Message}");
            }
        }

        private static void DeleteDiscoveryFile()
        {
            try
            {
                string path = GetDiscoveryFilePath();
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
            }
        }

        private static void AcceptLoop()
        {
            while (running)
            {
                TcpListener active = listener;
                if (active == null)
                {
                    break;
                }

                TcpClient client = null;
                try
                {
                    client = active.AcceptTcpClient();
                }
                catch (SocketException)
                {
                    if (!running) break;
                    continue;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    if (!running) break;
                    DebugBridgeLogBuffer.Add("server", $"Accept error: {ex.Message}", "WARN");
                    continue;
                }

                if (client != null)
                {
                    ThreadPool.QueueUserWorkItem(_ => HandleClient(client));
                }
            }
        }

        private static void HandleClient(TcpClient client)
        {
            using (client)
            {
                try
                {
                    IPEndPoint remote = client.Client.RemoteEndPoint as IPEndPoint;
                    if (remote == null || !IPAddress.IsLoopback(remote.Address))
                    {
                        return;
                    }

                    client.ReceiveTimeout = 5000;
                    client.SendTimeout = 5000;
                    NetworkStream stream = client.GetStream();

                    DebugHttpRequest request = ReadHttpRequest(stream, out string parseError, out int parseStatus);
                    if (request == null)
                    {
                        if (parseStatus > 0)
                        {
                            WriteHttpResponse(stream, DebugHttpResponse.Error(parseStatus, parseError));
                        }
                        return;
                    }

                    Interlocked.Increment(ref requestCount);

                    if (!DebugBridgeHost.HasInstance)
                    {
                        DebugBridgeHost.EnsureHost();
                    }

                    if (!DebugBridgeHost.HasInstance)
                    {
                        WriteHttpResponse(stream, DebugHttpResponse.Error(503, "Unity main-thread host is not ready yet"));
                        return;
                    }

                    PendingDebugRequest pending = new PendingDebugRequest { Request = request };
                    DebugBridgeHost.Enqueue(pending);

                    if (!pending.Done.Wait(MainThreadTimeoutMs))
                    {
                        WriteHttpResponse(stream, DebugHttpResponse.Error(504, "Timed out waiting for Unity main thread"));
                        return;
                    }

                    DebugHttpResponse response = pending.Response ?? DebugHttpResponse.Error(500, "Empty response");
                    WriteHttpResponse(stream, response);
                }
                catch (IOException)
                {
                    // Client disconnected or timed out
                }
                catch (SocketException)
                {
                    // Client closed socket
                }
                catch (Exception ex)
                {
                    DebugBridgeLogBuffer.Add("server", $"Client handling error: {ex.Message}", "WARN");
                }
            }
        }

        internal static DebugHttpResponse ExecuteOnMainThread(DebugHttpRequest request)
        {
            if (request == null)
            {
                return DebugHttpResponse.Error(400, "Invalid request");
            }

            if (string.Equals(request.Method, "OPTIONS", StringComparison.OrdinalIgnoreCase))
            {
                return DebugHttpResponse.Text("", 204);
            }

            if (!DebugBridgeRegistry.TryResolve(request.Method, request.Path, out DebugRouteHandler handler))
            {
                return DebugHttpResponse.Error(404, $"Route not found: {request.Method} {request.Path}");
            }

            return handler(request) ?? DebugHttpResponse.Error(500, "Route handler returned null");
        }

        private static DebugHttpRequest ReadHttpRequest(NetworkStream stream, out string error, out int statusCode)
        {
            error = null;
            statusCode = 0;

            List<byte> buffer = new List<byte>(1024);
            byte[] chunk = new byte[1024];
            int headerEndIndex = -1;

            while (headerEndIndex < 0)
            {
                if (buffer.Count >= MaxHeaderBytes)
                {
                    error = "HTTP headers too large";
                    statusCode = 431;
                    return null;
                }

                int read = stream.Read(chunk, 0, chunk.Length);
                if (read <= 0)
                {
                    return null;
                }

                int prevCount = buffer.Count;
                for (int i = 0; i < read; i++)
                {
                    buffer.Add(chunk[i]);
                }

                int scanStart = Math.Max(0, prevCount - 3);
                for (int i = scanStart; i <= buffer.Count - 4; i++)
                {
                    if (buffer[i] == 13 && buffer[i + 1] == 10 && buffer[i + 2] == 13 && buffer[i + 3] == 10)
                    {
                        headerEndIndex = i + 4;
                        break;
                    }
                }
            }

            byte[] headerBytes = new byte[headerEndIndex];
            buffer.CopyTo(0, headerBytes, 0, headerEndIndex);
            string headerText = Encoding.ASCII.GetString(headerBytes);
            string[] lines = headerText.Split(new[] { "\r\n" }, StringSplitOptions.None);
            if (lines.Length == 0 || string.IsNullOrWhiteSpace(lines[0]))
            {
                error = "Empty request line";
                statusCode = 400;
                return null;
            }

            string[] requestLine = lines[0].Split(' ');
            if (requestLine.Length < 2)
            {
                error = "Malformed HTTP request line";
                statusCode = 400;
                return null;
            }

            string method = requestLine[0].Trim().ToUpperInvariant();
            string rawUrl = requestLine[1].Trim();

            string pathPart = rawUrl;
            Dictionary<string, string> query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int qIdx = rawUrl.IndexOf('?');
            if (qIdx >= 0)
            {
                pathPart = rawUrl.Substring(0, qIdx);
                string queryString = rawUrl.Substring(qIdx + 1);
                ParseQueryString(queryString, query);
            }

            Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrEmpty(line))
                {
                    break;
                }
                int colon = line.IndexOf(':');
                if (colon <= 0)
                {
                    continue;
                }
                string name = line.Substring(0, colon).Trim();
                string value = line.Substring(colon + 1).Trim();
                headers[name] = value;
            }

            int contentLength = 0;
            if (headers.TryGetValue("Content-Length", out string clStr))
            {
                if (!int.TryParse(clStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out contentLength) || contentLength < 0)
                {
                    error = "Invalid Content-Length header";
                    statusCode = 400;
                    return null;
                }
                if (contentLength > MaxBodyBytes)
                {
                    error = $"Request body exceeds limit ({MaxBodyBytes} bytes)";
                    statusCode = 413;
                    return null;
                }
            }

            byte[] bodyBytes = new byte[contentLength];
            int alreadyRead = buffer.Count - headerEndIndex;
            int copied = 0;
            if (alreadyRead > 0)
            {
                copied = Math.Min(alreadyRead, contentLength);
                buffer.CopyTo(headerEndIndex, bodyBytes, 0, copied);
            }

            while (copied < contentLength)
            {
                int read = stream.Read(bodyBytes, copied, contentLength - copied);
                if (read <= 0)
                {
                    error = "Unexpected end of request body";
                    statusCode = 400;
                    return null;
                }
                copied += read;
            }

            return new DebugHttpRequest
            {
                Method = method,
                Path = DebugBridgeRegistry.NormalizePath(Uri.UnescapeDataString(pathPart)),
                RawUrl = rawUrl,
                Query = query,
                Headers = headers,
                BodyBytes = bodyBytes,
                BodyText = contentLength > 0 ? Encoding.UTF8.GetString(bodyBytes) : ""
            };
        }

        private static void ParseQueryString(string queryString, Dictionary<string, string> target)
        {
            if (string.IsNullOrEmpty(queryString))
            {
                return;
            }

            string[] pairs = queryString.Split('&');
            for (int i = 0; i < pairs.Length; i++)
            {
                string pair = pairs[i];
                if (string.IsNullOrEmpty(pair))
                {
                    continue;
                }

                int eq = pair.IndexOf('=');
                if (eq >= 0)
                {
                    string key = Uri.UnescapeDataString(pair.Substring(0, eq).Replace('+', ' '));
                    string val = Uri.UnescapeDataString(pair.Substring(eq + 1).Replace('+', ' '));
                    target[key] = val;
                }
                else
                {
                    string key = Uri.UnescapeDataString(pair.Replace('+', ' '));
                    target[key] = "";
                }
            }
        }

        private static void WriteHttpResponse(NetworkStream stream, DebugHttpResponse response)
        {
            int status = response.StatusCode;
            string reason = GetReasonPhrase(status);
            byte[] bodyBytes = Encoding.UTF8.GetBytes(response.BodyText ?? "");
            string contentType = string.IsNullOrEmpty(response.ContentType) ? "text/plain; charset=utf-8" : response.ContentType;

            StringBuilder sb = new StringBuilder(256);
            sb.Append("HTTP/1.1 ").Append(status).Append(' ').Append(reason).Append("\r\n");
            sb.Append("Content-Type: ").Append(contentType).Append("\r\n");
            sb.Append("Content-Length: ").Append(bodyBytes.Length).Append("\r\n");
            sb.Append("Cache-Control: no-store\r\n");
            sb.Append("Connection: close\r\n\r\n");

            byte[] headerBytes = Encoding.ASCII.GetBytes(sb.ToString());
            stream.Write(headerBytes, 0, headerBytes.Length);
            if (bodyBytes.Length > 0)
            {
                stream.Write(bodyBytes, 0, bodyBytes.Length);
            }
            stream.Flush();
        }

        private static string GetReasonPhrase(int status)
        {
            switch (status)
            {
                case 200: return "OK";
                case 204: return "No Content";
                case 400: return "Bad Request";
                case 404: return "Not Found";
                case 413: return "Payload Too Large";
                case 431: return "Request Header Fields Too Large";
                case 500: return "Internal Server Error";
                case 503: return "Service Unavailable";
                case 504: return "Gateway Timeout";
                default: return "OK";
            }
        }
    }
}
