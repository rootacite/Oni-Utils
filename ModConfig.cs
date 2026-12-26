using System;
using System.IO;
using KMod;
using Newtonsoft.Json;
using UnityEngine;

namespace OniUtils
{
    public sealed class ModConfigData
    {
        [JsonProperty("enableSteamTurbinePressure")]
        public bool EnableSteamTurbinePressure { get; set; } = true;

        [JsonProperty("enableSmartChoreRouting")]
        public bool EnableSmartChoreRouting { get; set; } = true;

        [JsonProperty("enableDebugServer")]
        public bool EnableDebugServer { get; set; } = true;

        [JsonProperty("debugServerPort")]
        public int DebugServerPort { get; set; } = 18765;

        public ModConfigData Clone()
        {
            return new ModConfigData
            {
                EnableSteamTurbinePressure = EnableSteamTurbinePressure,
                EnableSmartChoreRouting = EnableSmartChoreRouting,
                EnableDebugServer = EnableDebugServer,
                DebugServerPort = DebugServerPort
            };
        }

        public static ModConfigData CreateDefaults()
        {
            return new ModConfigData();
        }
    }

    internal static class ModConfig
    {
        public const string ModStaticID = "OniUtils";
        public const int DefaultDebugServerPort = 18765;
        private const string ConfigFolderName = "Oni-Utils";
        private const string ConfigFileName = "config.json";

        private static ModConfigData current;

        public static ModConfigData Current
        {
            get
            {
                if (current == null)
                {
                    Load();
                }

                return current;
            }
        }

        public static int ClampDebugServerPort(int port)
        {
            if (port < 1024 || port > 65535)
            {
                return DefaultDebugServerPort;
            }

            return port;
        }

        public static string GetConfigPath()
        {
            try
            {
                string modsDir = Manager.GetDirectory();
                if (!string.IsNullOrEmpty(modsDir))
                {
                    return Path.Combine(modsDir, "config", ConfigFolderName, ConfigFileName);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Oni-Utils] Failed to resolve mods directory for config: {ex.Message}");
            }

            return Path.Combine(Application.persistentDataPath, "mods", "config", ConfigFolderName, ConfigFileName);
        }

        public static string GetConfigDirectory()
        {
            string path = GetConfigPath();
            return Path.GetDirectoryName(path);
        }

        public static void Load()
        {
            string path = GetConfigPath();
            try
            {
                if (File.Exists(path))
                {
                    string json = File.ReadAllText(path);
                    ModConfigData loaded = JsonConvert.DeserializeObject<ModConfigData>(json);
                    if (loaded != null)
                    {
                        loaded.DebugServerPort = ClampDebugServerPort(loaded.DebugServerPort);
                        current = loaded;
                        Debug.Log($"[Oni-Utils] Config loaded from {path} (SteamTurbinePressure={current.EnableSteamTurbinePressure}, SmartChoreRouting={current.EnableSmartChoreRouting}, DebugServer={current.EnableDebugServer}:{current.DebugServerPort})");
                        return;
                    }
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Oni-Utils] Failed to load config from {path}, using defaults: {ex.Message}");
            }

            current = ModConfigData.CreateDefaults();
        }

        public static void Save(ModConfigData data)
        {
            ModConfigData next = (data ?? ModConfigData.CreateDefaults()).Clone();
            next.DebugServerPort = ClampDebugServerPort(next.DebugServerPort);
            current = next;

            string path = GetConfigPath();
            try
            {
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }

                string json = JsonConvert.SerializeObject(current, Formatting.Indented);
                File.WriteAllText(path, json);
                Debug.Log($"[Oni-Utils] Config saved to {path} (SteamTurbinePressure={current.EnableSteamTurbinePressure}, SmartChoreRouting={current.EnableSmartChoreRouting}, DebugServer={current.EnableDebugServer}:{current.DebugServerPort})");
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[Oni-Utils] Failed to save config to {path}: {ex.Message}");
            }

            DebugBridgeServer.SyncWithConfig();
        }
    }
}
