using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using HarmonyLib;
using Newtonsoft.Json;
using UnityEngine;

namespace OniUtils
{
    public interface IOniUtilsHotPatch
    {
        string ModuleId { get; }
        string Version { get; }
        string Description { get; }
        void Apply(HotPatchContext context);
        void Dispose(HotPatchContext context);
    }

    public sealed class HotPatchContext
    {
        public string ModuleId { get; }
        public Harmony Harmony { get; }

        private static readonly object SharedLock = new object();
        private static readonly Dictionary<string, object> SharedValues =
            new Dictionary<string, object>(StringComparer.Ordinal);

        internal HotPatchContext(string moduleId, Harmony harmony)
        {
            ModuleId = moduleId;
            Harmony = harmony;
        }

        public void RegisterRoute(string method, string path, DebugRouteHandler handler)
        {
            DebugBridgeRegistry.RegisterRoute(ModuleId, method, path, handler);
        }

        public void RegisterUpdateCallback(System.Action callback)
        {
            HotPatchManager.RegisterUpdateCallback(ModuleId, callback);
        }

        public void RegisterSim200msCallback(System.Action<float> callback)
        {
            HotPatchManager.RegisterSim200msCallback(ModuleId, callback);
        }

        public void RegisterSim1000msCallback(System.Action<float> callback)
        {
            HotPatchManager.RegisterSim1000msCallback(ModuleId, callback);
        }

        public void SetSharedValue(string key, object value)
        {
            if (string.IsNullOrEmpty(key)) return;
            lock (SharedLock)
            {
                SharedValues[key] = value;
            }
        }

        public bool TryGetSharedValue<T>(string key, out T value)
        {
            if (!string.IsNullOrEmpty(key))
            {
                lock (SharedLock)
                {
                    if (SharedValues.TryGetValue(key, out object raw) && raw is T typed)
                    {
                        value = typed;
                        return true;
                    }
                }
            }

            value = default;
            return false;
        }

        public void RemoveSharedValue(string key)
        {
            if (string.IsNullOrEmpty(key)) return;
            lock (SharedLock)
            {
                SharedValues.Remove(key);
            }
        }

        public void Log(string message)
        {
            string formatted = $"[Oni-Utils][HotPatch:{ModuleId}] {message}";
            Debug.Log(formatted);
            DebugBridgeLogBuffer.Add($"hotpatch:{ModuleId}", message);
        }
    }

    public sealed class HotPatchOperationResult
    {
        [JsonProperty("ok")]
        public bool Ok { get; set; }

        [JsonProperty("statusCode")]
        public int StatusCode { get; set; } = 200;

        [JsonProperty("moduleId")]
        public string ModuleId { get; set; }

        [JsonProperty("version")]
        public string Version { get; set; }

        [JsonProperty("description")]
        public string Description { get; set; }

        [JsonProperty("generation")]
        public int Generation { get; set; }

        [JsonProperty("sha256")]
        public string Sha256 { get; set; }

        [JsonProperty("source")]
        public string Source { get; set; }

        [JsonProperty("patchedMethods")]
        public List<string> PatchedMethods { get; set; } = new List<string>();

        [JsonProperty("routes")]
        public List<string> Routes { get; set; } = new List<string>();

        [JsonProperty("error")]
        public string Error { get; set; }

        [JsonProperty("stackTrace")]
        public string StackTrace { get; set; }
    }

    public sealed class HotPatchModuleSummary
    {
        [JsonProperty("moduleId")]
        public string ModuleId { get; set; }

        [JsonProperty("version")]
        public string Version { get; set; }

        [JsonProperty("description")]
        public string Description { get; set; }

        [JsonProperty("generation")]
        public int Generation { get; set; }

        [JsonProperty("sha256")]
        public string Sha256 { get; set; }

        [JsonProperty("source")]
        public string Source { get; set; }

        [JsonProperty("loadedAtUtc")]
        public string LoadedAtUtc { get; set; }

        [JsonProperty("patchedMethods")]
        public List<string> PatchedMethods { get; set; }

        [JsonProperty("routes")]
        public List<string> Routes { get; set; }
    }

    public sealed class HotPatchHistoryEntry
    {
        [JsonProperty("utc")]
        public string Utc { get; set; }

        [JsonProperty("action")]
        public string Action { get; set; }

        [JsonProperty("moduleId")]
        public string ModuleId { get; set; }

        [JsonProperty("version")]
        public string Version { get; set; }

        [JsonProperty("generation")]
        public int Generation { get; set; }

        [JsonProperty("ok")]
        public bool Ok { get; set; }

        [JsonProperty("detail")]
        public string Detail { get; set; }
    }

    public static class HotPatchManager
    {
        private const int MaxHistory = 50;

        private sealed class CallbackEntry<T>
        {
            public string ModuleId;
            public T Callback;
            public float LastErrorLogRealtime;
        }

        private sealed class LoadedHotPatchRecord
        {
            public string ModuleId;
            public string Version;
            public string Description;
            public int Generation;
            public string Sha256;
            public string SourcePath;
            public System.DateTime LoadedAtUtc;
            public IOniUtilsHotPatch Instance;
            public HotPatchContext Context;
        }

        private static readonly object StateLock = new object();
        private static readonly Dictionary<string, LoadedHotPatchRecord> ActiveModules =
            new Dictionary<string, LoadedHotPatchRecord>(StringComparer.Ordinal);
        private static readonly Dictionary<string, int> Generations =
            new Dictionary<string, int>(StringComparer.Ordinal);
        private static readonly Queue<HotPatchHistoryEntry> History = new Queue<HotPatchHistoryEntry>(MaxHistory);

        private static readonly List<CallbackEntry<System.Action>> UpdateCallbacks =
            new List<CallbackEntry<System.Action>>();
        private static readonly List<CallbackEntry<System.Action<float>>> Sim200msCallbacks =
            new List<CallbackEntry<System.Action<float>>>();
        private static readonly List<CallbackEntry<System.Action<float>>> Sim1000msCallbacks =
            new List<CallbackEntry<System.Action<float>>>();

        public static int ActiveCount
        {
            get
            {
                lock (StateLock)
                {
                    return ActiveModules.Count;
                }
            }
        }

        internal static void RegisterUpdateCallback(string moduleId, System.Action callback)
        {
            if (string.IsNullOrEmpty(moduleId) || callback == null) return;
            lock (StateLock)
            {
                UpdateCallbacks.Add(new CallbackEntry<System.Action> { ModuleId = moduleId, Callback = callback });
            }
        }

        internal static void RegisterSim200msCallback(string moduleId, System.Action<float> callback)
        {
            if (string.IsNullOrEmpty(moduleId) || callback == null) return;
            lock (StateLock)
            {
                Sim200msCallbacks.Add(new CallbackEntry<System.Action<float>> { ModuleId = moduleId, Callback = callback });
            }
        }

        internal static void RegisterSim1000msCallback(string moduleId, System.Action<float> callback)
        {
            if (string.IsNullOrEmpty(moduleId) || callback == null) return;
            lock (StateLock)
            {
                Sim1000msCallbacks.Add(new CallbackEntry<System.Action<float>> { ModuleId = moduleId, Callback = callback });
            }
        }

        private static void RemoveCallbacksForModule(string moduleId)
        {
            lock (StateLock)
            {
                UpdateCallbacks.RemoveAll(e => string.Equals(e.ModuleId, moduleId, StringComparison.Ordinal));
                Sim200msCallbacks.RemoveAll(e => string.Equals(e.ModuleId, moduleId, StringComparison.Ordinal));
                Sim1000msCallbacks.RemoveAll(e => string.Equals(e.ModuleId, moduleId, StringComparison.Ordinal));
            }
        }

        public static HotPatchOperationResult LoadFromPath(string dllPath)
        {
            if (string.IsNullOrWhiteSpace(dllPath))
            {
                return Fail(400, null, "path is required", null);
            }

            string fullPath = dllPath.Trim();
            if (!File.Exists(fullPath))
            {
                return Fail(400, null, $"Hot-patch DLL not found: {fullPath}", null);
            }

            byte[] dllBytes;
            byte[] pdbBytes = null;
            try
            {
                dllBytes = File.ReadAllBytes(fullPath);
                string pdbPath = Path.ChangeExtension(fullPath, ".pdb");
                if (!string.IsNullOrEmpty(pdbPath) && File.Exists(pdbPath))
                {
                    pdbBytes = File.ReadAllBytes(pdbPath);
                }
            }
            catch (Exception ex)
            {
                return Fail(500, null, $"Failed to read DLL bytes: {ex.Message}", ex.StackTrace);
            }

            return LoadFromBytes(dllBytes, pdbBytes, fullPath);
        }

        public static HotPatchOperationResult LoadFromBytes(byte[] dllBytes, byte[] pdbBytes, string sourceLabel)
        {
            if (dllBytes == null || dllBytes.Length == 0)
            {
                return Fail(400, null, "DLL payload is empty", null);
            }

            string sha256 = ComputeSha256(dllBytes);
            Assembly assembly;
            try
            {
                assembly = pdbBytes != null && pdbBytes.Length > 0
                    ? Assembly.Load(dllBytes, pdbBytes)
                    : Assembly.Load(dllBytes);
            }
            catch (Exception ex)
            {
                RecordHistory("LOAD", null, null, 0, false, $"Assembly.Load failed: {ex.Message}");
                return Fail(500, null, $"Assembly.Load failed: {ex.Message}", ex.StackTrace);
            }

            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException rtle)
            {
                types = rtle.Types.Where(t => t != null).ToArray();
            }
            catch (Exception ex)
            {
                RecordHistory("LOAD", null, null, 0, false, $"GetTypes failed: {ex.Message}");
                return Fail(500, null, $"Failed to inspect assembly types: {ex.Message}", ex.StackTrace);
            }

            Type iface = typeof(IOniUtilsHotPatch);
            List<Type> candidates = new List<Type>();
            for (int i = 0; i < types.Length; i++)
            {
                Type t = types[i];
                if (t == null || t.IsAbstract || t.IsInterface)
                {
                    continue;
                }
                if (iface.IsAssignableFrom(t) && t.GetConstructor(Type.EmptyTypes) != null)
                {
                    candidates.Add(t);
                }
            }

            if (candidates.Count == 0)
            {
                RecordHistory("LOAD", null, null, 0, false, "No IOniUtilsHotPatch implementation found");
                return Fail(400, null, "Assembly does not contain a concrete IOniUtilsHotPatch type with a parameterless constructor", null);
            }

            if (candidates.Count > 1)
            {
                string names = string.Join(", ", candidates.Select(c => c.FullName));
                RecordHistory("LOAD", null, null, 0, false, $"Multiple IOniUtilsHotPatch types: {names}");
                return Fail(400, null, $"Assembly contains multiple IOniUtilsHotPatch implementations: {names}", null);
            }

            IOniUtilsHotPatch instance;
            try
            {
                instance = (IOniUtilsHotPatch)Activator.CreateInstance(candidates[0]);
            }
            catch (Exception ex)
            {
                RecordHistory("LOAD", null, null, 0, false, $"Instantiation failed: {ex.Message}");
                return Fail(500, null, $"Failed to instantiate {candidates[0].FullName}: {ex.Message}", ex.StackTrace);
            }

            string moduleId = instance.ModuleId?.Trim();
            if (string.IsNullOrEmpty(moduleId))
            {
                return Fail(400, null, "Hot-patch ModuleId cannot be empty", null);
            }

            if (string.Equals(moduleId, "core", StringComparison.OrdinalIgnoreCase))
            {
                return Fail(400, moduleId, "Hot-patch ModuleId 'core' is reserved", null);
            }

            bool wasActive;
            lock (StateLock)
            {
                wasActive = ActiveModules.ContainsKey(moduleId);
            }
            if (wasActive)
            {
                Unload(moduleId);
            }

            string harmonyId = "com.oniutils.hotpatch." + moduleId;
            Harmony harmony = new Harmony(harmonyId);
            HotPatchContext ctx = new HotPatchContext(moduleId, harmony);

            try
            {
                instance.Apply(ctx);
            }
            catch (Exception ex)
            {
                // Atomic rollback so failed hot-patches never leak routes, callbacks, or Harmony patches
                try
                {
                    instance.Dispose(ctx);
                }
                catch
                {
                }
                DebugBridgeRegistry.UnregisterModuleRoutes(moduleId);
                RemoveCallbacksForModule(moduleId);
                try
                {
                    harmony.UnpatchAll(harmonyId);
                }
                catch
                {
                }

                string errMsg = $"Apply failed and rolled back for '{moduleId}': {ex.Message}";
                Debug.LogWarning($"[Oni-Utils][HotPatch] {errMsg}\n{ex.StackTrace}");
                DebugBridgeLogBuffer.Add($"hotpatch:{moduleId}", errMsg, "ERROR");
                RecordHistory("LOAD_ROLLBACK", moduleId, instance.Version, 0, false, ex.Message);

                return new HotPatchOperationResult
                {
                    Ok = false,
                    StatusCode = 500,
                    ModuleId = moduleId,
                    Version = instance.Version,
                    Description = instance.Description,
                    Sha256 = sha256,
                    Source = sourceLabel,
                    Error = errMsg,
                    StackTrace = ex.ToString()
                };
            }

            int generation;
            lock (StateLock)
            {
                Generations.TryGetValue(moduleId, out generation);
                generation++;
                Generations[moduleId] = generation;

                ActiveModules[moduleId] = new LoadedHotPatchRecord
                {
                    ModuleId = moduleId,
                    Version = instance.Version ?? "",
                    Description = instance.Description ?? "",
                    Generation = generation,
                    Sha256 = sha256,
                    SourcePath = sourceLabel,
                    LoadedAtUtc = System.DateTime.UtcNow,
                    Instance = instance,
                    Context = ctx
                };
            }

            List<string> patchedMethods = GetPatchedMethodNames(harmony);
            List<string> routes = DebugBridgeRegistry.ListModuleRoutes(moduleId);

            string summary = $"Loaded '{moduleId}' v{instance.Version} (gen={generation}, patched={patchedMethods.Count}, routes={routes.Count})";
            Debug.Log($"[Oni-Utils][HotPatch] {summary}");
            DebugBridgeLogBuffer.Add($"hotpatch:{moduleId}", summary);
            RecordHistory(wasActive ? "RELOAD" : "LOAD", moduleId, instance.Version, generation, true, sourceLabel);

            return new HotPatchOperationResult
            {
                Ok = true,
                StatusCode = 200,
                ModuleId = moduleId,
                Version = instance.Version ?? "",
                Description = instance.Description ?? "",
                Generation = generation,
                Sha256 = sha256,
                Source = sourceLabel,
                PatchedMethods = patchedMethods,
                Routes = routes
            };
        }

        public static HotPatchOperationResult Reload(string moduleId)
        {
            if (string.IsNullOrWhiteSpace(moduleId))
            {
                return Fail(400, null, "moduleId is required", null);
            }

            string id = moduleId.Trim();
            string sourcePath;
            lock (StateLock)
            {
                if (!ActiveModules.TryGetValue(id, out LoadedHotPatchRecord rec))
                {
                    return Fail(404, id, $"Hot-patch module not loaded: {id}", null);
                }
                sourcePath = rec.SourcePath;
            }

            if (string.IsNullOrEmpty(sourcePath) || !File.Exists(sourcePath))
            {
                return Fail(400, id, $"Module '{id}' does not have a valid source file on disk to reload", null);
            }

            return LoadFromPath(sourcePath);
        }

        public static HotPatchOperationResult Unload(string moduleId)
        {
            if (string.IsNullOrWhiteSpace(moduleId))
            {
                return Fail(400, null, "moduleId is required", null);
            }

            string id = moduleId.Trim();
            LoadedHotPatchRecord rec;
            lock (StateLock)
            {
                if (!ActiveModules.TryGetValue(id, out rec))
                {
                    return Fail(404, id, $"Hot-patch module not loaded: {id}", null);
                }
                ActiveModules.Remove(id);
            }

            try
            {
                rec.Instance?.Dispose(rec.Context);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Oni-Utils][HotPatch] Dispose error for '{id}': {ex.Message}");
                DebugBridgeLogBuffer.Add($"hotpatch:{id}", $"Dispose error: {ex.Message}", "WARN");
            }

            int removedRoutes = DebugBridgeRegistry.UnregisterModuleRoutes(id);
            RemoveCallbacksForModule(id);

            try
            {
                rec.Context?.Harmony?.UnpatchAll(rec.Context.Harmony.Id);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Oni-Utils][HotPatch] UnpatchAll error for '{id}': {ex.Message}");
                DebugBridgeLogBuffer.Add($"hotpatch:{id}", $"UnpatchAll error: {ex.Message}", "WARN");
            }

            string msg = $"Unloaded '{id}' v{rec.Version} (gen={rec.Generation}, removedRoutes={removedRoutes})";
            Debug.Log($"[Oni-Utils][HotPatch] {msg}");
            DebugBridgeLogBuffer.Add($"hotpatch:{id}", msg);
            RecordHistory("UNLOAD", id, rec.Version, rec.Generation, true, $"removedRoutes={removedRoutes}");

            return new HotPatchOperationResult
            {
                Ok = true,
                StatusCode = 200,
                ModuleId = id,
                Version = rec.Version,
                Description = rec.Description,
                Generation = rec.Generation,
                Sha256 = rec.Sha256,
                Source = rec.SourcePath
            };
        }

        public static List<HotPatchModuleSummary> ListActive()
        {
            List<LoadedHotPatchRecord> snapshot;
            lock (StateLock)
            {
                snapshot = ActiveModules.Values.ToList();
            }

            List<HotPatchModuleSummary> result = new List<HotPatchModuleSummary>(snapshot.Count);
            for (int i = 0; i < snapshot.Count; i++)
            {
                LoadedHotPatchRecord rec = snapshot[i];
                result.Add(new HotPatchModuleSummary
                {
                    ModuleId = rec.ModuleId,
                    Version = rec.Version,
                    Description = rec.Description,
                    Generation = rec.Generation,
                    Sha256 = rec.Sha256,
                    Source = rec.SourcePath,
                    LoadedAtUtc = rec.LoadedAtUtc.ToString("o", CultureInfo.InvariantCulture),
                    PatchedMethods = GetPatchedMethodNames(rec.Context?.Harmony),
                    Routes = DebugBridgeRegistry.ListModuleRoutes(rec.ModuleId)
                });
            }

            result.Sort((a, b) => string.Compare(a.ModuleId, b.ModuleId, StringComparison.OrdinalIgnoreCase));
            return result;
        }

        public static List<HotPatchHistoryEntry> GetHistory()
        {
            lock (StateLock)
            {
                return new List<HotPatchHistoryEntry>(History);
            }
        }

        internal static void DispatchUpdate()
        {
            List<CallbackEntry<System.Action>> snapshot;
            lock (StateLock)
            {
                if (UpdateCallbacks.Count == 0) return;
                snapshot = new List<CallbackEntry<System.Action>>(UpdateCallbacks);
            }

            for (int i = 0; i < snapshot.Count; i++)
            {
                CallbackEntry<System.Action> entry = snapshot[i];
                try
                {
                    entry.Callback();
                }
                catch (Exception ex)
                {
                    LogCallbackError(entry, "Update", ex);
                }
            }
        }

        internal static void DispatchSim200ms(float dt)
        {
            List<CallbackEntry<System.Action<float>>> snapshot;
            lock (StateLock)
            {
                if (Sim200msCallbacks.Count == 0) return;
                snapshot = new List<CallbackEntry<System.Action<float>>>(Sim200msCallbacks);
            }

            for (int i = 0; i < snapshot.Count; i++)
            {
                CallbackEntry<System.Action<float>> entry = snapshot[i];
                try
                {
                    entry.Callback(dt);
                }
                catch (Exception ex)
                {
                    LogCallbackError(entry, "Sim200ms", ex);
                }
            }
        }

        internal static void DispatchSim1000ms(float dt)
        {
            List<CallbackEntry<System.Action<float>>> snapshot;
            lock (StateLock)
            {
                if (Sim1000msCallbacks.Count == 0) return;
                snapshot = new List<CallbackEntry<System.Action<float>>>(Sim1000msCallbacks);
            }

            for (int i = 0; i < snapshot.Count; i++)
            {
                CallbackEntry<System.Action<float>> entry = snapshot[i];
                try
                {
                    entry.Callback(dt);
                }
                catch (Exception ex)
                {
                    LogCallbackError(entry, "Sim1000ms", ex);
                }
            }
        }

        private static void LogCallbackError<T>(CallbackEntry<T> entry, string hookName, Exception ex)
        {
            float now = Time.realtimeSinceStartup;
            if (now - entry.LastErrorLogRealtime < 5f)
            {
                return;
            }
            entry.LastErrorLogRealtime = now;
            string msg = $"{hookName} callback error: {ex.Message}";
            Debug.LogWarning($"[Oni-Utils][HotPatch:{entry.ModuleId}] {msg}");
            DebugBridgeLogBuffer.Add($"hotpatch:{entry.ModuleId}", msg, "ERROR");
        }

        private static List<string> GetPatchedMethodNames(Harmony harmony)
        {
            List<string> list = new List<string>();
            if (harmony == null) return list;

            try
            {
                foreach (MethodBase mb in harmony.GetPatchedMethods())
                {
                    if (mb != null)
                    {
                        list.Add($"{mb.DeclaringType?.FullName}.{mb.Name}");
                    }
                }
            }
            catch
            {
            }

            list.Sort(StringComparer.Ordinal);
            return list;
        }

        private static void RecordHistory(string action, string moduleId, string version, int generation, bool ok, string detail)
        {
            lock (StateLock)
            {
                if (History.Count >= MaxHistory)
                {
                    History.Dequeue();
                }
                History.Enqueue(new HotPatchHistoryEntry
                {
                    Utc = System.DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                    Action = action,
                    ModuleId = moduleId ?? "",
                    Version = version ?? "",
                    Generation = generation,
                    Ok = ok,
                    Detail = detail ?? ""
                });
            }
        }

        private static HotPatchOperationResult Fail(int statusCode, string moduleId, string error, string stackTrace)
        {
            return new HotPatchOperationResult
            {
                Ok = false,
                StatusCode = statusCode,
                ModuleId = moduleId,
                Error = error,
                StackTrace = stackTrace
            };
        }

        private static string ComputeSha256(byte[] bytes)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(bytes);
                StringBuilder sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++)
                {
                    sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                }
                return sb.ToString();
            }
        }
    }
}
