using System.Collections.Generic;
using HarmonyLib;
using Klei.AI;
using UnityEngine;

namespace OniUtils
{
    /// <summary>
    /// Debug-only custom sickness "尿频" (Frequent Urination).
    /// Has no natural infection vectors; can only be applied via DebugDupeSicknessPanel.
    /// Every 30 seconds of in-game simulation time, sets the affected duplicant's Bladder to 99%.
    /// </summary>
    public sealed class FrequentUrinationSickness : Sickness
    {
        public const string ID = "OniUtils_FrequentUrination";
        public const float IntervalSeconds = 30f;
        public const float DefaultDurationSeconds = 1800f; // 3 cycles (easily cured/extended in debug panel)
        public const float TargetBladderRatio = 0.99f;

        public static FrequentUrinationSickness Instance { get; private set; }

        public static void RegisterStrings()
        {
            string upper = ID.ToUpperInvariant();
            Strings.Add($"STRINGS.DUPLICANTS.DISEASES.{upper}.NAME", "尿频");
            Strings.Add($"STRINGS.DUPLICANTS.DISEASES.{upper}.DESCRIPTIVE_SYMPTOMS", "每隔 30 秒膀胱充盈至 99%");
            Strings.Add($"STRINGS.DUPLICANTS.DISEASES.{upper}.SYMPTOMS", "每隔 30 秒膀胱充盈至 99%");
            Strings.Add($"STRINGS.DUPLICANTS.ATTRIBUTES.{upper}CURESPEED.NAME", "尿频自愈速度");
        }

        public static void RegisterInDb(Db db)
        {
            if (db == null || db.Sicknesses == null)
            {
                return;
            }

            RegisterStrings();

            Sickness existing = db.Sicknesses.TryGet(ID);
            if (existing is FrequentUrinationSickness typed)
            {
                Instance = typed;
                SulfurChemistryHazards.RegisterResourceInDbTable(db, typed);
                return;
            }

            if (existing != null)
            {
                return;
            }

            FrequentUrinationSickness sickness = new FrequentUrinationSickness();
            db.Sicknesses.Add(sickness);
            SulfurChemistryHazards.RegisterResourceInDbTable(db, sickness);
            Instance = sickness;
        }

        public FrequentUrinationSickness()
            : base(
                ID,
                SicknessType.Ailment,
                Severity.Minor,
                0f,
                new List<InfectionVector>(), // No natural infection vectors (debug-only)
                DefaultDurationSeconds,
                null)
        {
            AddSicknessComponent(new FrequentUrinationComponent());
        }
    }

    public sealed class FrequentUrinationComponent : Sickness.SicknessComponent
    {
        public sealed class StatesInstance : GameStateMachine<States, StatesInstance, SicknessInstance, object>.GameInstance
        {
            private float elapsedSeconds;

            public StatesInstance(SicknessInstance master)
                : base(master)
            {
            }

            public void Tick(float dt)
            {
                if (dt <= 0f || gameObject == null)
                {
                    return;
                }

                if (gameObject.TryGetComponent(out KPrefabID kpid) && kpid != null && kpid.HasTag(GameTags.Dead))
                {
                    return;
                }

                elapsedSeconds += dt;
                if (elapsedSeconds < FrequentUrinationSickness.IntervalSeconds)
                {
                    return;
                }

                elapsedSeconds = 0f;

                AmountInstance bladder = Db.Get()?.Amounts?.Bladder?.Lookup(gameObject);
                if (bladder == null)
                {
                    return;
                }

                float maxVal = bladder.GetMax();
                if (maxVal > 0f)
                {
                    bladder.SetValue(maxVal * FrequentUrinationSickness.TargetBladderRatio);
                }
            }
        }

        public sealed class States : GameStateMachine<States, StatesInstance, SicknessInstance>
        {
            public State active;

            public override void InitializeStates(out BaseState default_state)
            {
                default_state = active;
                active.Update("TickFrequentUrination", (smi, dt) => smi.Tick(dt), UpdateRate.SIM_1000ms);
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
                smi.StopSM("Cured");
            }
        }

        public override List<Descriptor> GetSymptoms()
        {
            return new List<Descriptor>
            {
                new Descriptor(
                    "每 30 秒膀胱 → 99%",
                    "患病期间，每经过 30 秒游戏时间，膀胱会被立刻设为 99%。正常情况下不会自然感染，仅可通过调试施加。",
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

    [HarmonyPatch(typeof(Db), nameof(Db.Initialize))]
    public static class Db_Initialize_FrequentUrinationSickness_Patch
    {
        public static void Postfix(Db __instance)
        {
            FrequentUrinationSickness.RegisterInDb(__instance);
        }
    }
}
