using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using GES.Data;
using GES.Engines;
using GES.Persistence;
using GES.UI;
using GES.Integrated;
using GES.Diagnostics;

namespace GES.Core
{
    public sealed class GESBootstrap : MonoBehaviour
    {
        [Min(0)] public int AutoRunMonths = 12;
        public bool SaveAfterRun = true;

        private WorldState world;
        private MacroEngine engine;
        private IntegratedSimulationEngine integratedEngine;
        private readonly List<WorldState> history = new List<WorldState>();
        private GESDashboard dashboard;

        public WorldState CurrentWorld { get { return world; } }
        public IntegratedWorld IntegratedState { get { return integratedEngine == null ? null : integratedEngine.State; } }
        public IList<WorldState> History { get { return history.AsReadOnly(); } }

        private void Awake()
        {
            if (GetComponent<GESRuntimeLog>() == null) gameObject.AddComponent<GESRuntimeLog>();
        }

        private void Start()
        {
            GESRuntimeLog.Info("Bootstrap", "시뮬레이션 초기화 시작", "", 1);
            try
            {
                CountryDefinitions definitions = LoadDefinitions();
                var saveRepository = new JsonSaveRepository();
                world = saveRepository.Load();
                bool loadedExistingSave = world != null;
                IntegratedWorld savedIntegrated = saveRepository.LoadIntegrated();
                WorldState[] savedHistory = saveRepository.LoadHistory();
                if (!loadedExistingSave) world = WorldStateFactory.Create(definitions);
                GESRuntimeLog.Info("Data", loadedExistingSave ? "기존 저장 데이터를 불러왔습니다." : "초기 국가 데이터를 생성했습니다.",
                    world.year + "-" + world.month.ToString("00"), 1);
                engine = new MacroEngine(new SimulationParameters());
                integratedEngine = new IntegratedSimulationEngine(world, savedIntegrated);
                GESRuntimeLog.Info("100Stage", "국가별 200개 계산 지표 초기화 완료: " +
                    integratedEngine.State.stageMetrics.Length + "개 지표", world.year + "-" + world.month.ToString("00"), 100);
                if (savedHistory != null)
                {
                    foreach (WorldState snapshot in savedHistory)
                    {
                        if (snapshot != null && snapshot.countries != null && snapshot.countries.Length > 0) history.Add(snapshot);
                    }
                }
                if (history.Count == 0 || !IsSamePeriod(history[history.Count - 1], world)) RecordSnapshot();
                // Auto-run is an initial demonstration only. Reopening a saved simulation resumes
                // at its saved date and must not silently advance another 12 months.
                for (int i = 0; !loadedExistingSave && i < AutoRunMonths; i++)
                {
                    CountryMonthlyImpulse[] impulses = integratedEngine.PrepareNextMonth(world);
                    world = engine.CalculateNextMonth(world, impulses);
                    integratedEngine.Step(world);
                    RecordSnapshot();
                }

                MacroEngine.Validate(world);
                PrintSummary();
                GESRuntimeLog.Info("Simulation", "초기 시뮬레이션 완료: " + AutoRunMonths + "개월 처리", world.year + "-" + world.month.ToString("00"), 2);
                if (SaveAfterRun) saveRepository.Save(world, integratedEngine.State, history.ToArray());

                dashboard = GetComponent<GESDashboard>();
                if (dashboard == null) dashboard = gameObject.AddComponent<GESDashboard>();
                dashboard.Initialize(this);
            }
            catch (Exception ex)
            {
                GESRuntimeLog.Error("Bootstrap", "Startup/simulation failed: " + ex.Message, ex.ToString(),
                    world == null ? "" : world.year + "-" + world.month.ToString("00"), 1);
                Debug.LogError("[GES] Startup/simulation failed: " + ex);
            }
        }

        public void AdvanceMonths(int count)
        {
            if (world == null || engine == null || count <= 0) return;
            try
            {
                for (int i = 0; i < count; i++)
                {
                    CountryMonthlyImpulse[] impulses = integratedEngine.PrepareNextMonth(world);
                    world = engine.CalculateNextMonth(world, impulses);
                    integratedEngine.Step(world);
                    RecordSnapshot();
                }
                MacroEngine.Validate(world);
                if (SaveAfterRun) new JsonSaveRepository().Save(world, integratedEngine.State, history.ToArray());
                GESRuntimeLog.Info("Simulation", count + "개월 진행 완료 · 200단계 지표 " +
                    (integratedEngine.State.stageMetrics == null ? 0 : integratedEngine.State.stageMetrics.Length) + "개 갱신",
                    world.year + "-" + world.month.ToString("00"), 100);
                Debug.Log("[GES] Advanced " + count + " month(s). Current period=" + world.year + "-" + world.month.ToString("00"));
            }
            catch (Exception ex)
            {
                GESRuntimeLog.Error("Simulation", "Advance failed: " + ex.Message, ex.ToString(),
                    world == null ? "" : world.year + "-" + world.month.ToString("00"), 2);
                Debug.LogError("[GES] Advance failed: " + ex.Message);
            }
        }

        private static bool IsSamePeriod(WorldState a, WorldState b)
        {
            return a != null && b != null && a.year == b.year && a.month == b.month;
        }

        private void RecordSnapshot()
        {
            WorldState copy = JsonUtility.FromJson<WorldState>(JsonUtility.ToJson(world));
            history.Add(copy);
            // Keep up to 121 monthly points (10 years + initial point) in memory.
            if (history.Count > 121) history.RemoveAt(0);
        }

        private CountryDefinitions LoadDefinitions()
        {
            string path = Path.Combine(Application.streamingAssetsPath, "GES", "countries.json");
            if (!File.Exists(path)) throw new FileNotFoundException("Country data not found. Expected: " + path);
            var result = JsonUtility.FromJson<CountryDefinitions>(File.ReadAllText(path));
            if (result == null) throw new InvalidDataException("Could not parse countries.json.");
            return result;
        }

        private void PrintSummary()
        {
            Debug.Log("[GES] Simulation completed: " + world.year + "-" + world.month.ToString("00") +
                      " | elapsed months=" + world.monthsElapsed + " | countries=" + world.countries.Length);
            foreach (CountryState c in world.countries)
            {
                double expenditure = c.consumptionBillion + c.investmentBillion +
                                     c.governmentSpendingBillion + c.netExportsBillion;
                Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "[GES] {0} | Real GDP {1:N1}B | Nominal GDP {2:N1}B | Annualized monthly growth {3:N2}% | Inflation {4:N2}% | Policy {5:N2}% | C+I+G+NX {6:N1}B",
                    c.countryId, c.realGdpBillion, c.nominalGdpBillion, c.gdpGrowthAnnualPct,
                    c.inflationAnnualPct, c.policyRateAnnualPct, expenditure));
            }
            Debug.Log("[GES] Prototype only: initial values and coefficients are not calibrated real-world observations.");
        }
    }
}

