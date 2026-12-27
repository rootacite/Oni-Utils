using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Klei.AI;
using STRINGS;
using TUNING;
using UnityEngine;

namespace OniUtils
{
    public static class FoodSicknessEnhanced
    {
        public const float ExpectedVomitsPerSickness = 3f;
        public const float EstimatedVomitChoreDurationSeconds = 15f;
        public const float VomitFoodPoisoningGerms = 300000f;
        public const float CalorieBurnBonusRatio = 0.2f;
        public const string EdibleQualityStompGroup = "EdibleQuality";
        public const string GrislyMealEffectId = "EdibleMinus3";

        private static readonly string[] FoodQualityEffectsToDowngrade =
        {
            "EdibleMinus2",
            "EdibleMinus1",
            "Edible0",
            "Edible1",
            "Edible2",
            "Edible3"
        };

        private static HashSet<HashedString> uninterruptibleChoreTypeIds;

        internal static readonly MethodInfo AddSicknessComponentMethod =
            AccessTools.Method(typeof(Sickness), "AddSicknessComponent");

        internal static readonly AccessTools.FieldRef<VomitChore.StatesInstance, AmountInstance> VomitBodyTemperatureRef =
            AccessTools.FieldRefAccess<VomitChore.StatesInstance, AmountInstance>("bodyTemperature");

        internal static bool CanEmitVomitLiquid(int cell)
        {
            return Grid.IsValidCell(cell) && !Grid.Solid[cell] && (Grid.Properties[cell] & 2) == 0;
        }

        public static readonly Chore.Precondition CanVomitNowPrecondition = new Chore.Precondition
        {
            id = "OniUtils_CanVomitNow",
            description = "当前状态无法呕吐",
            fn = delegate(ref Chore.Precondition.Context context, object data)
            {
                return !IsVomitDeferred(context.consumerState.gameObject);
            }
        };

        private static HashSet<HashedString> GetUninterruptibleChoreTypeIds()
        {
            if (uninterruptibleChoreTypeIds != null)
            {
                return uninterruptibleChoreTypeIds;
            }

            Database.ChoreTypes ct = Db.Get()?.ChoreTypes;
            if (ct == null)
            {
                return null;
            }

            HashSet<HashedString> set = new HashSet<HashedString>();
            void AddId(ChoreType t)
            {
                if (t != null)
                {
                    set.Add(t.IdHash);
                }
            }

            // Movement / transition locks
            AddId(ct.TravelTubeEntrance);
            AddId(ct.SuitMarker);
            AddId(ct.Checkpoint);
            AddId(ct.RocketEnterExit);
            AddId(ct.GeneShuffle);
            AddId(ct.Migrate);

            // Life-safety, incapacity, bladder/gunk urgency, and active vomit
            AddId(ct.Die);
            AddId(ct.Entombed);
            AddId(ct.HealCritical);
            AddId(ct.BeIncapacitated);
            AddId(ct.BeOffline);
            AddId(ct.RecoverBreath);
            AddId(ct.FindOxygenSourceItem_Critical);
            AddId(ct.BionicAbsorbOxygen_Critical);
            AddId(ct.Pee);
            AddId(ct.ExpellGunk);
            AddId(ct.Flee);
            AddId(ct.RescueIncapacitated);
            AddId(ct.StressVomit);
            AddId(ct.Vomit);

            uninterruptibleChoreTypeIds = set;
            return set;
        }

        public static bool HasFoodSickness(GameObject go)
        {
            if (go == null)
            {
                return false;
            }

            Sicknesses sicknesses = go.GetSicknesses();
            return sicknesses != null && sicknesses.Get(FoodSickness.ID) != null;
        }

        public static bool IsVomitDeferred(GameObject go)
        {
            if (go == null)
            {
                return true;
            }

            KPrefabID kpid = go.GetComponent<KPrefabID>();
            if (kpid == null
                || kpid.HasTag(GameTags.Dead)
                || kpid.HasTag(GameTags.InTransitTube)
                || kpid.HasTag(GameTags.Stored)
                || kpid.HasTag(GameTags.Incapacitated)
                || kpid.HasTag(GameTags.SuffocatingIncapacitated)
                || kpid.HasTag(GameTags.Entombed)
                || kpid.HasTag(GameTags.RecoveringBreath)
                || kpid.HasTag(GameTags.MakingMess))
            {
                return true;
            }

            Navigator nav = go.GetComponent<Navigator>();
            if (nav != null && nav.CurrentNavType == NavType.Tube)
            {
                return true;
            }

            FallMonitor.Instance fallSmi = go.GetSMI<FallMonitor.Instance>();
            if (fallSmi != null
                && (fallSmi.IsInsideState(fallSmi.sm.falling_pre)
                    || fallSmi.IsInsideState(fallSmi.sm.falling)
                    || fallSmi.IsInsideState(fallSmi.sm.instorage)))
            {
                return true;
            }

            BladderMonitor.Instance bladderSmi = go.GetSMI<BladderMonitor.Instance>();
            if (bladderSmi != null && bladderSmi.IsPeeing())
            {
                return true;
            }

            ChoreDriver driver = go.GetComponent<ChoreDriver>();
            Chore currentChore = driver != null ? driver.GetCurrentChore() : null;
            if (currentChore?.choreType != null)
            {
                HashSet<HashedString> blocked = GetUninterruptibleChoreTypeIds();
                if (blocked != null && blocked.Contains(currentChore.choreType.IdHash))
                {
                    return true;
                }

                ChoreType vomitType = Db.Get()?.ChoreTypes?.Vomit;
                if (vomitType != null
                    && currentChore.choreType.interruptExclusion != null
                    && currentChore.choreType.interruptExclusion.Overlaps(vomitType.tags))
                {
                    return true;
                }
            }

            return false;
        }

        internal static void DowngradeExistingFoodQualityEffect(GameObject go)
        {
            Effects effects = go != null ? go.GetComponent<Effects>() : null;
            if (effects == null)
            {
                return;
            }

            for (int i = 0; i < FoodQualityEffectsToDowngrade.Length; i++)
            {
                string id = FoodQualityEffectsToDowngrade[i];
                EffectInstance existing = effects.Get(id);
                if (existing != null)
                {
                    float remaining = existing.timeRemaining;
                    effects.Remove(id);
                    EffectInstance downgraded = effects.Add(GrislyMealEffectId, should_save: true);
                    if (downgraded != null && remaining > 0f)
                    {
                        downgraded.timeRemaining = remaining;
                    }
                }
            }
        }
    }

    public sealed class FoodSicknessEnhancedComponent : Sickness.SicknessComponent
    {
        public sealed class StatesInstance : GameStateMachine<States, StatesInstance, SicknessInstance, object>.GameInstance
        {
            private AttributeModifier caloriesDeltaModifier;
            private bool effectsApplied;

            public StatesInstance(SicknessInstance master)
                : base(master)
            {
            }

            public void ApplyEffects()
            {
                if (effectsApplied || gameObject == null)
                {
                    return;
                }

                Attributes attributes = gameObject.GetAttributes();
                if (attributes == null)
                {
                    return;
                }

                Amount caloriesAmount = Db.Get().Amounts.Calories;
                caloriesDeltaModifier = new AttributeModifier(
                    caloriesAmount.deltaAttribute.Id,
                    DUPLICANTSTATS.STANDARD.BaseStats.CALORIES_BURNED_PER_SECOND * FoodSicknessEnhanced.CalorieBurnBonusRatio,
                    DUPLICANTS.DISEASES.FOODSICKNESS.NAME);

                attributes.Add(caloriesDeltaModifier);
                FoodSicknessEnhanced.DowngradeExistingFoodQualityEffect(gameObject);
                effectsApplied = true;
            }

            public void CleanupEffects()
            {
                if (!effectsApplied)
                {
                    return;
                }

                effectsApplied = false;

                if (gameObject != null && caloriesDeltaModifier != null)
                {
                    Attributes attributes = gameObject.GetAttributes();
                    attributes?.Remove(caloriesDeltaModifier);
                }

                caloriesDeltaModifier = null;
            }

            public bool CanRollVomit()
            {
                if (gameObject == null || master == null || master.IsDoctored)
                {
                    return false;
                }

                KPrefabID kpid = gameObject.GetComponent<KPrefabID>();
                return kpid != null && !kpid.HasTag(GameTags.Dead);
            }

            public bool ShouldVomitThisTick(float dt)
            {
                if (dt <= 0f || !CanRollVomit())
                {
                    return false;
                }

                float totalDuration = master.modifier != null ? master.modifier.SicknessDuration : 1020f;
                float activeDuration = Mathf.Max(
                    60f,
                    totalDuration - FoodSicknessEnhanced.ExpectedVomitsPerSickness * FoodSicknessEnhanced.EstimatedVomitChoreDurationSeconds);
                float ratePerSecond = FoodSicknessEnhanced.ExpectedVomitsPerSickness / activeDuration;
                float prob = 1f - Mathf.Exp(-ratePerSecond * dt);
                return UnityEngine.Random.value < prob;
            }

            public bool CanStartPendingVomitNow()
            {
                return CanRollVomit() && !FoodSicknessEnhanced.IsVomitDeferred(gameObject);
            }

            public void PrioritizeBrain()
            {
                if (gameObject == null || Game.BrainScheduler == null)
                {
                    return;
                }

                Brain brain = gameObject.GetComponent<Brain>();
                if (brain != null)
                {
                    Game.BrainScheduler.PrioritizeBrain(brain);
                }
            }

            public Chore CreateVomitChore()
            {
                ChoreProvider choreProvider = gameObject != null ? gameObject.GetComponent<ChoreProvider>() : null;
                if (choreProvider == null)
                {
                    return null;
                }

                Notification notification = new Notification(
                    DUPLICANTS.STATUSITEMS.VOMITING.NOTIFICATION_NAME,
                    NotificationType.Bad,
                    (List<Notification> notificationList, object data) =>
                        string.Concat(DUPLICANTS.STATUSITEMS.VOMITING.NOTIFICATION_TOOLTIP, notificationList.ReduceMessages(countNames: false)));

                VomitChore chore = new VomitChore(
                    Db.Get().ChoreTypes.Vomit,
                    choreProvider,
                    Db.Get().DuplicantStatusItems.Vomiting,
                    notification);
                chore.AddPrecondition(FoodSicknessEnhanced.CanVomitNowPrecondition);
                return chore;
            }
        }

        public sealed class States : GameStateMachine<States, StatesInstance, SicknessInstance>
        {
            public State waiting;
            public State pendingVomit;
            public State vomiting;

            public override void InitializeStates(out BaseState default_state)
            {
                default_state = waiting;
                root
                    .Enter("ApplyFoodSicknessEffects", smi => smi.ApplyEffects())
                    .Exit("CleanupFoodSicknessEffects", smi => smi.CleanupEffects());
                waiting.Update("RollFoodSicknessVomit", (smi, dt) =>
                {
                    if (smi.ShouldVomitThisTick(dt))
                    {
                        smi.GoTo(FoodSicknessEnhanced.IsVomitDeferred(smi.gameObject) ? pendingVomit : vomiting);
                    }
                }, UpdateRate.SIM_4000ms);
                pendingVomit
                    .TagTransition(GameTags.Dead, waiting)
                    .EventHandler(GameHashes.TagsChanged, smi =>
                    {
                        if (smi.CanStartPendingVomitNow())
                        {
                            smi.GoTo(vomiting);
                        }
                    })
                    .Update("CheckPendingVomit", (smi, dt) =>
                    {
                        if (!smi.CanRollVomit())
                        {
                            smi.GoTo(waiting);
                        }
                        else if (smi.CanStartPendingVomitNow())
                        {
                            smi.GoTo(vomiting);
                        }
                    }, UpdateRate.SIM_200ms);
                vomiting
                    .Enter("PrioritizeVomitBrain", smi => smi.PrioritizeBrain())
                    .ToggleChore(smi => smi.CreateVomitChore(), waiting);
            }
        }

        public override object OnInfect(GameObject go, SicknessInstance diseaseInstance)
        {
            if (go == null || go.PrefabID() != MinionConfig.ID)
            {
                return null;
            }

            StatesInstance smi = new StatesInstance(diseaseInstance);
            smi.StartSM();
            return smi;
        }

        public override void OnCure(GameObject go, object instance_data)
        {
            if (instance_data is StatesInstance smi)
            {
                smi.CleanupEffects();
                smi.StopSM("Cured");
            }
        }

        public override List<Descriptor> GetSymptoms()
        {
            return new List<Descriptor>
            {
                new Descriptor(
                    DUPLICANTS.DISEASES.FOODSICKNESS.VOMIT_SYMPTOM,
                    "复制人会不定时随地呕吐，打断工作与睡眠，排出含 30 万食物中毒病菌的污染水并消耗卡路里。",
                    Descriptor.DescriptorType.Symptom),
                new Descriptor(
                    "如厕产菌: +100%",
                    "使用厕所时排出的食物中毒病菌翻倍。",
                    Descriptor.DescriptorType.Symptom),
                new Descriptor(
                    "卡路里消耗: +20%",
                    "每日额外消耗 200 千卡卡路里。",
                    Descriptor.DescriptorType.Symptom),
                new Descriptor(
                    "食不知味: 始终视为「恶心的一餐」",
                    "屏蔽食物品质士气加成，进食任何食物均获得恶心的一餐（-1 士气）。",
                    Descriptor.DescriptorType.Symptom)
            };
        }

        public override List<Descriptor> GetSymptoms(GameObject victim)
        {
            if (victim != null && victim.PrefabID() != MinionConfig.ID)
            {
                return null;
            }

            return GetSymptoms();
        }
    }

    [HarmonyPatch(typeof(FoodSickness), MethodType.Constructor)]
    public static class FoodSickness_Ctor_Patch
    {
        public static void Postfix(FoodSickness __instance)
        {
            if (__instance == null)
            {
                return;
            }

            if (FoodSicknessEnhanced.AddSicknessComponentMethod != null)
            {
                FoodSicknessEnhanced.AddSicknessComponentMethod.Invoke(__instance, new object[] { new FoodSicknessEnhancedComponent() });
            }
            else
            {
                Debug.LogWarning("[Oni-Utils] FoodSickness enhanced patch: missing Sickness.AddSicknessComponent method.");
            }
        }
    }

    [HarmonyPatch(typeof(Effects), nameof(Effects.Add), new[] { typeof(Effect), typeof(bool), typeof(System.Func<string, object, string>) })]
    public static class Effects_Add_FoodSicknessGrislyMeal_Patch
    {
        public static void Prefix(Effects __instance, ref Effect newEffect)
        {
            if (newEffect != null
                && newEffect.stompGroup == FoodSicknessEnhanced.EdibleQualityStompGroup
                && newEffect.Id != FoodSicknessEnhanced.GrislyMealEffectId
                && FoodSicknessEnhanced.HasFoodSickness(__instance.gameObject))
            {
                Effect grisly = Db.Get().effects.TryGet(FoodSicknessEnhanced.GrislyMealEffectId);
                if (grisly != null)
                {
                    newEffect = grisly;
                }
            }
        }
    }

    public struct ToiletDiseaseBackup
    {
        public bool Modified;
        public int DiseasePerFlush;
        public int DiseaseOnDupePerFlush;
    }

    [HarmonyPatch(typeof(VomitChore.StatesInstance), nameof(VomitChore.StatesInstance.SpawnVomitLiquid))]
    public static class VomitChore_SpawnVomitLiquid_FoodSicknessGerms_Patch
    {
        public static bool Prefix(VomitChore.StatesInstance __instance, float dt, SimHashes element)
        {
            if (dt <= 0f || __instance == null)
            {
                return true;
            }

            GameObject vomiter = __instance.sm.vomiter.Get(__instance);
            if (vomiter == null || !FoodSicknessEnhanced.HasFoodSickness(vomiter))
            {
                return true;
            }

            KBatchedAnimController kbac = __instance.GetComponent<KBatchedAnimController>();
            float totalTime = kbac?.CurrentAnim != null ? kbac.CurrentAnim.totalTime : 0f;
            if (totalTime <= 0f)
            {
                return false;
            }

            float frac = dt / totalTime;
            float mass = STRESS.VOMIT_AMOUNT * frac;
            byte diseaseIdx = Db.Get().Diseases.GetIndex(Db.Get().Diseases.FoodGerms.Id);
            int diseaseCount = Mathf.RoundToInt(FoodSicknessEnhanced.VomitFoodPoisoningGerms * frac);
            if (frac > 0f && diseaseCount <= 0)
            {
                diseaseCount = 1;
            }

            AmountInstance bodyTemp = FoodSicknessEnhanced.VomitBodyTemperatureRef(__instance);
            float temp = bodyTemp != null ? bodyTemp.value : DUPLICANTSTATS.STANDARD.Temperature.Internal.IDEAL;

            Facing facing = vomiter.GetComponent<Facing>();
            int baseCell = Grid.PosToCell(vomiter.transform.GetPosition());
            int emitCell = facing != null ? facing.GetFrontCell() : baseCell;
            if (!FoodSicknessEnhanced.CanEmitVomitLiquid(emitCell))
            {
                emitCell = baseCell;
            }

            Equippable equippable = __instance.GetComponent<SuitEquipper>()?.IsWearingAirtightSuit();
            if (equippable != null)
            {
                equippable.GetComponent<Storage>().AddLiquid(element, mass, temp, diseaseIdx, diseaseCount);
            }
            else
            {
                SimMessages.AddRemoveSubstance(emitCell, element, CellEventLogger.Instance.Vomit, mass, temp, diseaseIdx, diseaseCount);
            }

            return false;
        }
    }

    [HarmonyPatch(typeof(Toilet), nameof(Toilet.FlushMultiple))]
    public static class Toilet_FlushMultiple_FoodSicknessGerms_Patch
    {
        public static void Prefix(Toilet __instance, WorkerBase worker, out ToiletDiseaseBackup __state)
        {
            __state = default;
            if (__instance != null && worker != null && FoodSicknessEnhanced.HasFoodSickness(worker.gameObject))
            {
                __state.Modified = true;
                __state.DiseasePerFlush = __instance.diseasePerFlush;
                __state.DiseaseOnDupePerFlush = __instance.diseaseOnDupePerFlush;
                __instance.diseasePerFlush *= 2;
                __instance.diseaseOnDupePerFlush *= 2;
            }
        }

        public static void Finalizer(Toilet __instance, ToiletDiseaseBackup __state)
        {
            if (__state.Modified && __instance != null)
            {
                __instance.diseasePerFlush = __state.DiseasePerFlush;
                __instance.diseaseOnDupePerFlush = __state.DiseaseOnDupePerFlush;
            }
        }
    }

    [HarmonyPatch(typeof(FlushToilet), "AddDisseaseToWorker", new[] { typeof(WorkerBase) })]
    public static class FlushToilet_AddDisseaseToWorker_FoodSicknessGerms_Patch
    {
        public static void Prefix(FlushToilet __instance, WorkerBase worker, out ToiletDiseaseBackup __state)
        {
            __state = default;
            if (__instance != null && worker != null && FoodSicknessEnhanced.HasFoodSickness(worker.gameObject))
            {
                __state.Modified = true;
                __state.DiseasePerFlush = __instance.diseasePerFlush;
                __state.DiseaseOnDupePerFlush = __instance.diseaseOnDupePerFlush;
                __instance.diseasePerFlush *= 2;
                __instance.diseaseOnDupePerFlush *= 2;
            }
        }

        public static void Finalizer(FlushToilet __instance, ToiletDiseaseBackup __state)
        {
            if (__state.Modified && __instance != null)
            {
                __instance.diseasePerFlush = __state.DiseasePerFlush;
                __instance.diseaseOnDupePerFlush = __state.DiseaseOnDupePerFlush;
            }
        }
    }

    [HarmonyPatch(typeof(FlushToilet), "Flush", new[] { typeof(WorkerBase) })]
    public static class FlushToilet_Flush_FoodSicknessGerms_Patch
    {
        public static void Prefix(FlushToilet __instance, WorkerBase worker, out ToiletDiseaseBackup __state)
        {
            __state = default;
            if (__instance != null && worker != null && FoodSicknessEnhanced.HasFoodSickness(worker.gameObject))
            {
                __state.Modified = true;
                __state.DiseasePerFlush = __instance.diseasePerFlush;
                __state.DiseaseOnDupePerFlush = __instance.diseaseOnDupePerFlush;
                __instance.diseasePerFlush *= 2;
                __instance.diseaseOnDupePerFlush *= 2;
            }
        }

        public static void Finalizer(FlushToilet __instance, ToiletDiseaseBackup __state)
        {
            if (__state.Modified && __instance != null)
            {
                __instance.diseasePerFlush = __state.DiseasePerFlush;
                __instance.diseaseOnDupePerFlush = __state.DiseaseOnDupePerFlush;
            }
        }
    }
}
