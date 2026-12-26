using System;
using System.Collections.Generic;
using System.Diagnostics;
using Database;
using Klei.AI;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace OniUtils
{
    internal static class DebugBridgeEndpoints
    {
        private static readonly string[] KeyAttributeIds =
        {
            "Construction",
            "Digging",
            "Strength",
            "Athletics",
            "Machinery",
            "Cooking",
            "Botanist",
            "Ranching",
            "Learning"
        };

        private static bool registered;

        public static void RegisterAll()
        {
            if (registered)
            {
                return;
            }
            registered = true;

            DebugBridgeRegistry.RegisterRoute("core", "GET", "/health", HandleHealth);
            DebugBridgeRegistry.RegisterRoute("core", "GET", "/routes", HandleRoutes);
            DebugBridgeRegistry.RegisterRoute("core", "GET", "/debug/probe", HandleProbe);
            DebugBridgeRegistry.RegisterRoute("core", "GET", "/config", HandleGetConfig);
            DebugBridgeRegistry.RegisterRoute("core", "POST", "/config", HandleSetConfig);
            DebugBridgeRegistry.RegisterRoute("core", "GET", "/logs", HandleLogs);

            DebugBridgeRegistry.RegisterRoute("core", "GET", "/hotpatch/list", HandleHotPatchList);
            DebugBridgeRegistry.RegisterRoute("core", "POST", "/hotpatch/load", HandleHotPatchLoad);
            DebugBridgeRegistry.RegisterRoute("core", "POST", "/hotpatch/reload", HandleHotPatchReload);
            DebugBridgeRegistry.RegisterRoute("core", "POST", "/hotpatch/unload", HandleHotPatchUnload);

            DebugBridgeRegistry.RegisterRoute("core", "GET", "/game/worlds", HandleGameWorlds);
            DebugBridgeRegistry.RegisterRoute("core", "GET", "/game/dupes", HandleGameDupes);
            DebugBridgeRegistry.RegisterRoute("core", "GET", "/game/chores", HandleGameChores);
            DebugBridgeRegistry.RegisterRoute("core", "GET", "/smart-priority/state", HandleSmartPriorityState);

            DebugBridgeRegistry.RegisterRoute("core", "GET", "/routing/state", HandleRoutingState);
            DebugBridgeRegistry.RegisterRoute("core", "GET", "/routing/params", HandleRoutingGetParams);
            DebugBridgeRegistry.RegisterRoute("core", "POST", "/routing/params", HandleRoutingSetParams);
            DebugBridgeRegistry.RegisterRoute("core", "GET", "/routing/decisions", HandleRoutingDecisions);
            DebugBridgeRegistry.RegisterRoute("core", "GET", "/routing/recall-debug", HandleRoutingRecallDebug);
            DebugBridgeRegistry.RegisterRoute("core", "POST", "/routing/reset-stats", HandleRoutingResetStats);
        }

        private static bool IsInGame()
        {
            return Game.Instance != null && ClusterManager.Instance != null;
        }

        private static DebugHttpResponse HandleHealth(DebugHttpRequest req)
        {
            bool inGame = IsInGame();
            double uptime = DebugBridgeServer.StartedAtUtc == default
                ? 0.0
                : (System.DateTime.UtcNow - DebugBridgeServer.StartedAtUtc).TotalSeconds;

            bool isPaused = SpeedControlScreen.Instance != null && SpeedControlScreen.Instance.IsPaused;
            int cycle = GameClock.Instance != null ? GameClock.Instance.GetCycle() + 1 : 0;
            float timeInCycle = GameClock.Instance != null ? GameClock.Instance.GetTimeSinceStartOfCycle() : 0f;

            return DebugHttpResponse.Json(new
            {
                ok = true,
                host = "127.0.0.1",
                port = DebugBridgeServer.BoundPort,
                pid = Process.GetCurrentProcess().Id,
                uptimeSeconds = Math.Round(uptime, 2),
                requestCount = DebugBridgeServer.RequestCount,
                scene = inGame ? "InGame" : "MainMenu",
                isPaused,
                cycle,
                timeInCycle = Math.Round(timeInCycle, 2),
                activeHotPatches = HotPatchManager.ActiveCount,
                config = ModConfig.Current
            });
        }

        private static DebugHttpResponse HandleRoutes(DebugHttpRequest req)
        {
            return DebugHttpResponse.Json(new
            {
                ok = true,
                routes = DebugBridgeRegistry.ListRoutes()
            });
        }

        private static DebugHttpResponse HandleProbe(DebugHttpRequest req)
        {
            return DebugHttpResponse.Json(new
            {
                ok = true,
                probeValue = DebugBridgeProbeTarget.GetProbeValue(),
                probeMetric5 = DebugBridgeProbeTarget.ComputeProbeMetric(5)
            });
        }

        private static DebugHttpResponse HandleGetConfig(DebugHttpRequest req)
        {
            return DebugHttpResponse.Json(ModConfig.Current);
        }

        private static DebugHttpResponse HandleSetConfig(DebugHttpRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.BodyText))
            {
                return DebugHttpResponse.Error(400, "JSON body is required");
            }

            JObject body;
            try
            {
                body = JObject.Parse(req.BodyText);
            }
            catch (Exception ex)
            {
                return DebugHttpResponse.Error(400, "Invalid JSON body", ex.Message);
            }

            ModConfigData cfg = ModConfig.Current;
            bool persist = body["persist"]?.Value<bool>() ?? false;

            if (body["enableSteamTurbinePressure"] != null)
            {
                cfg.EnableSteamTurbinePressure = body["enableSteamTurbinePressure"].Value<bool>();
            }
            if (body["enableSmartChoreRouting"] != null)
            {
                cfg.EnableSmartChoreRouting = body["enableSmartChoreRouting"].Value<bool>();
            }

            if (persist)
            {
                ModConfig.Save(cfg);
            }
            else
            {
                DebugBridgeLogBuffer.Add("config", $"Runtime config updated (SteamTurbinePressure={cfg.EnableSteamTurbinePressure}, SmartChoreRouting={cfg.EnableSmartChoreRouting}, persist=false)");
            }

            return DebugHttpResponse.Json(new
            {
                ok = true,
                persisted = persist,
                config = ModConfig.Current
            });
        }

        private static DebugHttpResponse HandleLogs(DebugHttpRequest req)
        {
            int limit = req.GetQueryInt("limit", 100, 1, 500);
            return DebugHttpResponse.Json(new
            {
                ok = true,
                entries = DebugBridgeLogBuffer.GetRecent(limit)
            });
        }

        private static DebugHttpResponse HandleHotPatchList(DebugHttpRequest req)
        {
            return DebugHttpResponse.Json(new
            {
                ok = true,
                active = HotPatchManager.ListActive(),
                history = HotPatchManager.GetHistory()
            });
        }

        private static DebugHttpResponse HandleHotPatchLoad(DebugHttpRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.BodyText))
            {
                return DebugHttpResponse.Error(400, "JSON body with 'path' or 'dllBase64' is required");
            }

            JObject body;
            try
            {
                body = JObject.Parse(req.BodyText);
            }
            catch (Exception ex)
            {
                return DebugHttpResponse.Error(400, "Invalid JSON body", ex.Message);
            }

            string path = body["path"]?.Value<string>();
            string dllBase64 = body["dllBase64"]?.Value<string>();

            HotPatchOperationResult result;
            if (!string.IsNullOrWhiteSpace(path))
            {
                result = HotPatchManager.LoadFromPath(path);
            }
            else if (!string.IsNullOrWhiteSpace(dllBase64))
            {
                byte[] dllBytes;
                byte[] pdbBytes = null;
                try
                {
                    dllBytes = Convert.FromBase64String(dllBase64);
                    string pdbBase64 = body["pdbBase64"]?.Value<string>();
                    if (!string.IsNullOrWhiteSpace(pdbBase64))
                    {
                        pdbBytes = Convert.FromBase64String(pdbBase64);
                    }
                }
                catch (Exception ex)
                {
                    return DebugHttpResponse.Error(400, "Invalid base64 payload", ex.Message);
                }

                string source = body["source"]?.Value<string>() ?? "base64";
                result = HotPatchManager.LoadFromBytes(dllBytes, pdbBytes, source);
            }
            else
            {
                return DebugHttpResponse.Error(400, "Either 'path' or 'dllBase64' must be provided");
            }

            return DebugHttpResponse.Json(result, result.StatusCode);
        }

        private static DebugHttpResponse HandleHotPatchReload(DebugHttpRequest req)
        {
            string moduleId = ParseModuleIdFromBody(req, out string err);
            if (err != null)
            {
                return DebugHttpResponse.Error(400, err);
            }

            HotPatchOperationResult result = HotPatchManager.Reload(moduleId);
            return DebugHttpResponse.Json(result, result.StatusCode);
        }

        private static DebugHttpResponse HandleHotPatchUnload(DebugHttpRequest req)
        {
            string moduleId = ParseModuleIdFromBody(req, out string err);
            if (err != null)
            {
                return DebugHttpResponse.Error(400, err);
            }

            HotPatchOperationResult result = HotPatchManager.Unload(moduleId);
            return DebugHttpResponse.Json(result, result.StatusCode);
        }

        private static string ParseModuleIdFromBody(DebugHttpRequest req, out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(req.BodyText))
            {
                error = "JSON body with 'moduleId' is required";
                return null;
            }

            try
            {
                JObject body = JObject.Parse(req.BodyText);
                string moduleId = body["moduleId"]?.Value<string>();
                if (string.IsNullOrWhiteSpace(moduleId))
                {
                    error = "'moduleId' is required";
                    return null;
                }
                return moduleId.Trim();
            }
            catch (Exception ex)
            {
                error = $"Invalid JSON body: {ex.Message}";
                return null;
            }
        }

        private static DebugHttpResponse HandleGameWorlds(DebugHttpRequest req)
        {
            if (!IsInGame())
            {
                return DebugHttpResponse.Json(new { inGame = false, worlds = new object[0] });
            }

            List<object> worlds = new List<object>();
            IList<WorldContainer> containers = ClusterManager.Instance.WorldContainers;
            for (int i = 0; i < containers.Count; i++)
            {
                WorldContainer wc = containers[i];
                if (wc == null || !wc.IsDiscovered)
                {
                    continue;
                }

                int minionCount = 0;
                List<MinionIdentity> minions = Components.LiveMinionIdentities.GetWorldItems(wc.id);
                if (minions != null)
                {
                    minionCount = minions.Count;
                }

                worlds.Add(new
                {
                    worldId = wc.id,
                    name = wc.GetProperName(),
                    parentWorldId = wc.ParentWorldId,
                    minionCount,
                    dynamicSmartPriority = SmartPriorityManager.IsDynamicEnabled(wc.id)
                });
            }

            return DebugHttpResponse.Json(new { inGame = true, worlds });
        }

        private static DebugHttpResponse HandleGameDupes(DebugHttpRequest req)
        {
            if (!IsInGame())
            {
                return DebugHttpResponse.Json(new { inGame = false, dupes = new object[0] });
            }

            int filterWorldId = req.GetQueryInt("worldId", -1, -1, 10000);
            List<object> dupes = new List<object>();

            foreach (MinionIdentity mi in Components.LiveMinionIdentities.Items)
            {
                if (mi == null || mi.gameObject == null)
                {
                    continue;
                }

                int worldId = mi.GetMyWorldId();
                if (filterWorldId >= 0 && worldId != filterWorldId)
                {
                    continue;
                }

                int cell = Grid.PosToCell(mi.gameObject);
                Grid.CellToXY(cell, out int x, out int y);

                Navigator nav = mi.GetComponent<Navigator>();
                bool isMoving = nav != null && nav.IsMoving();
                int remainingPathNodes = (nav != null && nav.path.nodes != null) ? nav.path.nodes.Count : 0;

                object currentChoreObj = null;
                ChoreDriver driver = mi.GetComponent<ChoreDriver>();
                Chore cur = driver != null ? driver.GetCurrentChore() : null;
                if (cur != null)
                {
                    currentChoreObj = BuildChoreSummary(cur, "active", false);
                }

                Dictionary<string, float> attrs = new Dictionary<string, float>(KeyAttributeIds.Length);
                AttributeLevels attrLevels = mi.GetComponent<AttributeLevels>();
                Klei.AI.Attributes aiAttrs = mi.GetAttributes();
                for (int a = 0; a < KeyAttributeIds.Length; a++)
                {
                    string id = KeyAttributeIds[a];
                    float val = 0f;
                    if (aiAttrs != null)
                    {
                        AttributeInstance inst = aiAttrs.Get(id);
                        if (inst != null)
                        {
                            val = inst.GetTotalValue();
                        }
                    }
                    else if (attrLevels != null)
                    {
                        AttributeLevel lvl = attrLevels.GetAttributeLevel(id);
                        if (lvl != null)
                        {
                            val = lvl.GetLevel();
                        }
                    }
                    attrs[id] = (float)Math.Round(val, 2);
                }

                dupes.Add(new
                {
                    name = mi.GetProperName(),
                    worldId,
                    cell,
                    x,
                    y,
                    isMoving,
                    remainingPathNodes,
                    currentChore = currentChoreObj,
                    attributes = attrs
                });
            }

            return DebugHttpResponse.Json(new { inGame = true, dupes });
        }

        private static DebugHttpResponse HandleGameChores(DebugHttpRequest req)
        {
            if (!IsInGame() || GlobalChoreProvider.Instance == null)
            {
                return DebugHttpResponse.Json(new { inGame = false, chores = new object[0] });
            }

            int filterWorldId = req.GetQueryInt("worldId", -1, -1, 10000);
            int limit = req.GetQueryInt("limit", 100, 1, 500);
            List<object> chores = new List<object>();

            Dictionary<int, List<Chore>> standardMap = GlobalChoreProvider.Instance.choreWorldMap;
            if (standardMap != null)
            {
                foreach (KeyValuePair<int, List<Chore>> kv in standardMap)
                {
                    List<Chore> list = kv.Value;
                    if (list == null) continue;
                    for (int i = 0; i < list.Count && chores.Count < limit; i++)
                    {
                        Chore c = list[i];
                        if (c == null || c.gameObject == null) continue;
                        if (filterWorldId >= 0 && c.gameObject.GetMyWorldId() != filterWorldId) continue;
                        chores.Add(BuildChoreSummary(c, "standard", true));
                    }
                }
            }

            Dictionary<int, List<FetchChore>> fetchMap = GlobalChoreProvider.Instance.fetchMap;
            if (fetchMap != null && chores.Count < limit)
            {
                foreach (KeyValuePair<int, List<FetchChore>> kv in fetchMap)
                {
                    List<FetchChore> list = kv.Value;
                    if (list == null) continue;
                    for (int i = 0; i < list.Count && chores.Count < limit; i++)
                    {
                        FetchChore fc = list[i];
                        if (fc == null || fc.gameObject == null) continue;
                        if (filterWorldId >= 0 && fc.gameObject.GetMyWorldId() != filterWorldId) continue;
                        chores.Add(BuildChoreSummary(fc, "fetch", true));
                    }
                }
            }

            return DebugHttpResponse.Json(new
            {
                inGame = true,
                returned = chores.Count,
                limit,
                chores
            });
        }

        private static object BuildChoreSummary(Chore chore, string kind, bool includeCoords)
        {
            List<string> groups = new List<string>();
            if (chore.choreType?.groups != null)
            {
                for (int i = 0; i < chore.choreType.groups.Length; i++)
                {
                    ChoreGroup g = chore.choreType.groups[i];
                    if (g != null)
                    {
                        groups.Add(g.Id);
                    }
                }
            }

            float? estWorkTime = EstimateWorkTime(chore);
            GameObject go = chore.gameObject;
            int cell = go != null ? Grid.PosToCell(go) : -1;
            int x = 0;
            int y = 0;
            if (includeCoords && cell >= 0 && Grid.IsValidCell(cell))
            {
                Grid.CellToXY(cell, out x, out y);
            }

            string targetName = null;
            if (!chore.target.isNull && chore.target.gameObject != null)
            {
                targetName = chore.target.gameObject.name;
            }
            else if (go != null)
            {
                targetName = go.name;
            }

            if (includeCoords)
            {
                return new
                {
                    id = chore.id,
                    kind,
                    choreType = chore.choreType?.Id,
                    groups,
                    masterPriorityClass = chore.masterPriority.priority_class.ToString(),
                    masterPriorityValue = chore.masterPriority.priority_value,
                    target = targetName,
                    cell,
                    x,
                    y,
                    driver = chore.driver != null ? chore.driver.GetProperName() : null,
                    estimatedWorkTime = estWorkTime
                };
            }

            return new
            {
                id = chore.id,
                choreType = chore.choreType?.Id,
                groups,
                masterPriorityClass = chore.masterPriority.priority_class.ToString(),
                masterPriorityValue = chore.masterPriority.priority_value,
                target = targetName,
                workTimeRemaining = estWorkTime
            };
        }

        private static float? EstimateWorkTime(Chore chore)
        {
            if (chore == null || chore.gameObject == null)
            {
                return null;
            }

            Diggable diggable = chore.gameObject.GetComponent<Diggable>();
            if (diggable != null)
            {
                float approx = diggable.GetApproximateDigTime();
                if (!float.IsNaN(approx) && !float.IsInfinity(approx) && approx >= 0f && approx < 10000f)
                {
                    float remaining = approx * Mathf.Clamp01(1f - diggable.GetPercentComplete());
                    return (float)Math.Round(remaining, 2);
                }
                return null;
            }

            Workable workable = chore.gameObject.GetComponent<Workable>();
            if (workable != null)
            {
                float wt = workable.WorkTimeRemaining;
                if (float.IsInfinity(wt) || float.IsNaN(wt))
                {
                    wt = workable.GetWorkTime();
                }
                if (!float.IsNaN(wt) && !float.IsInfinity(wt) && wt >= 0f && wt < 10000f)
                {
                    return (float)Math.Round(wt, 2);
                }
            }

            return null;
        }

        private static DebugHttpResponse HandleSmartPriorityState(DebugHttpRequest req)
        {
            if (!IsInGame())
            {
                return DebugHttpResponse.Json(new { inGame = false });
            }

            int filterWorldId = req.GetQueryInt("worldId", -1, -1, 10000);
            List<int> enabledWorlds = SmartPriorityManager.GetEnabledWorldIds();
            List<object> worlds = new List<object>();

            IList<WorldContainer> containers = ClusterManager.Instance.WorldContainers;
            ChoreGroups cg = Db.Get().ChoreGroups;

            for (int i = 0; i < containers.Count; i++)
            {
                WorldContainer wc = containers[i];
                if (wc == null || !wc.IsDiscovered)
                {
                    continue;
                }
                if (filterWorldId >= 0 && wc.id != filterWorldId)
                {
                    continue;
                }

                WorldFacilityStats fac = SmartPrioritySolver.ScanWorldFacilities(wc.id);
                Dictionary<string, object> demandsObj = new Dictionary<string, object>();
                string summaryLine = null;

                if (SmartPriorityManager.TryGetLastReport(wc.id, out SmartPriorityWorldReport report) && report != null)
                {
                    summaryLine = report.SummaryLine;
                    foreach (ChoreGroup grp in cg.resources)
                    {
                        if (grp == null || !grp.userPrioritizable) continue;
                        if (report.Demands.TryGetValue(grp.IdHash, out ChoreGroupDemand d) && d.ExecutableCount > 0)
                        {
                            demandsObj[grp.Id] = new
                            {
                                executableCount = d.ExecutableCount,
                                hasTopPriority = d.HasTopPriority,
                                maxUnclaimedPriority = d.MaxUnclaimedPriority,
                                urgencyScore = Math.Round(d.UrgencyScore, 2)
                            };
                        }
                    }
                }

                worlds.Add(new
                {
                    worldId = wc.id,
                    name = wc.GetProperName(),
                    dynamicEnabled = SmartPriorityManager.IsDynamicEnabled(wc.id),
                    facilities = new
                    {
                        minionCount = fac.MinionCount,
                        effectiveFarmPlotCount = fac.EffectiveFarmPlotCount,
                        powerPlantCount = fac.PowerPlantCount,
                        ranchStationCount = fac.RanchStationCount,
                        activeCookStationCount = fac.ActiveCookStationCount,
                        activeIndustryMachineCount = fac.ActiveIndustryMachineCount
                    },
                    summaryLine,
                    demands = demandsObj,
                    activeShortages = SmartPriorityShortageNotifier.GetActiveShortages(wc.id)
                });
            }

            return DebugHttpResponse.Json(new
            {
                inGame = true,
                enabledWorlds,
                worlds
            });
        }

        private static DebugHttpResponse HandleRoutingState(DebugHttpRequest req)
        {
            List<TargetReservation> activeReservations = SmartChoreRouter.GetActiveReservations();
            return DebugHttpResponse.Json(new
            {
                ok = true,
                enabled = ModConfig.Current.EnableSmartChoreRouting,
                stats = new
                {
                    totalEvaluations = SmartChoreRouter.TotalEvaluations,
                    reorderedDecisions = SmartChoreRouter.ReorderedDecisions,
                    localMaterialOverrides = SmartChoreRouter.LocalMaterialOverrides,
                    chainHandoffHits = SmartChoreRouter.ChainHandoffHits,
                    softReservationYields = SmartChoreRouter.SoftReservationYields,
                    chainRecalls = SmartChoreRouter.ChainRecalls,
                    activeReservationsCount = activeReservations.Count
                },
                activeReservations,
                chainMemories = SmartChoreRouter.GetChainMemories()
            });
        }

        private static DebugHttpResponse HandleRoutingGetParams(DebugHttpRequest req)
        {
            return DebugHttpResponse.Json(new
            {
                ok = true,
                @params = SmartChoreRouter.Params
            });
        }

        private static DebugHttpResponse HandleRoutingSetParams(DebugHttpRequest req)
        {
            if (string.IsNullOrWhiteSpace(req.BodyText))
            {
                return DebugHttpResponse.Error(400, "JSON body is required");
            }

            JObject body;
            try
            {
                body = JObject.Parse(req.BodyText);
            }
            catch (Exception ex)
            {
                return DebugHttpResponse.Error(400, "Invalid JSON body", ex.Message);
            }

            SmartChoreRouter.ApplyParamPatch(body);
            return DebugHttpResponse.Json(new
            {
                ok = true,
                @params = SmartChoreRouter.Params
            });
        }

        private static DebugHttpResponse HandleRoutingDecisions(DebugHttpRequest req)
        {
            int limit = req.GetQueryInt("limit", 50, 1, 200);
            string dupe = req.GetQuery("dupe");
            string changedOnlyRaw = req.GetQuery("changedOnly");
            bool changedOnly = string.Equals(changedOnlyRaw, "true", StringComparison.OrdinalIgnoreCase)
                || string.Equals(changedOnlyRaw, "1", StringComparison.Ordinal);

            return DebugHttpResponse.Json(new
            {
                ok = true,
                decisions = SmartChoreRouter.GetRecentDecisions(limit, dupe, changedOnly)
            });
        }

        private static DebugHttpResponse HandleRoutingRecallDebug(DebugHttpRequest req)
        {
            return DebugHttpResponse.Json(new
            {
                ok = true,
                recallsTriggered = SmartChoreRouter.ChainRecalls,
                recentEvents = SmartChoreRouter.GetRecentRecallEvents()
            });
        }

        private static DebugHttpResponse HandleRoutingResetStats(DebugHttpRequest req)
        {
            SmartChoreRouter.ResetStatsOnly();
            return DebugHttpResponse.Json(new { ok = true });
        }
    }
}
