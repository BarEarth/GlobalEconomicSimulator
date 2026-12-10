using System;
using System.Collections.Generic;
using GES.Data;

namespace GES.Integrated
{
    // Monthly integrated accounts. Coefficients and starting shares are transparent prototype assumptions.
    [Serializable] public sealed class IndustryAccount
    {
        public string countryId, industryId;
        public double output, capacity, inventory, employment, wageIndex, investment, operatingMargin;
    }
    [Serializable] public sealed class BilateralTrade
    {
        public string exporterId, importerId, commodityId;
        public double value;
    }
    [Serializable] public sealed class CommodityMarket
    {
        public string commodityId, unit;
        public double priceIndex, supplyIndex, demandIndex, inventoryIndex;
    }
    [Serializable] public sealed class FinancialAccount
    {
        public string countryId;
        public double bondYieldPct, creditGrowthPct, creditSpreadPct, equityIndex, defaultRatePct, capitalFlowIndex;
    }
    [Serializable] public sealed class GovernmentAccount
    {
        public string countryId;
        public double taxRevenue, spending, deficit, debt, debtToGdpPct;
    }
    [Serializable] public sealed class EconomicEvent
    {
        public string eventId, title, targetCountryId;
        public int monthsRemaining;
        public double supplyShockPct, demandShockPct, confidenceShock;
    }
    [Serializable] public sealed class DecisionAgent
    {
        public string countryId;
        public double householdConsumptionBias, firmInvestmentBias, policyResponseBias;
    }
    [Serializable] public sealed class IntegratedWorld
    {
        public IndustryAccount[] industries;
        public BilateralTrade[] trade;
        public CommodityMarket[] commodities;
        public FinancialAccount[] finance;
        public GovernmentAccount[] government;
        public EconomicEvent[] events;
        public DecisionAgent[] agents;
        public GESStageMetric[] stageMetrics;
        public int simulationVersion = 4;
    }

    public sealed class IntegratedSimulationEngine
    {
        private readonly GES100StageEngine stageEngine = new GES100StageEngine();
        private static readonly string[] SectorNames = { "Agriculture", "Energy", "Mining", "Manufacturing", "Construction", "Transport", "Services", "Technology" };
        private static readonly double[] SectorShares = { .04, .06, .04, .18, .07, .08, .43, .10 };
        public IntegratedWorld State { get; private set; }

        public IntegratedSimulationEngine(WorldState world) { State = CreateInitial(world); }
        public IntegratedSimulationEngine(WorldState world, IntegratedWorld savedState)
        {
            State = savedState == null ? CreateInitial(world) : savedState;
            MigrateAndValidate(world, State);
            State.stageMetrics = stageEngine.Calculate(world, State);
            if (State.stageMetrics == null || State.stageMetrics.Length != world.countries.Length * 200)
                throw new InvalidOperationException("100-stage engine did not produce exactly 200 metrics per country.");
        }

        // Called BEFORE the macro engine. Events and decision signals therefore affect this month's macro outcomes.
        public void PrepareNextMonth(WorldState world)
        {
            foreach (CountryState c in world.countries)
            {
                DecisionAgent agent = FindAgent(c.countryId);
                double eventDemand = 0.0, eventConfidence = 0.0;
                foreach (EconomicEvent ev in State.events)
                {
                    if (!Targets(ev, c.countryId)) continue;
                    eventDemand += ev.demandShockPct;
                    eventConfidence += ev.confidenceShock;
                }
                double behaviorSignal = (agent.householdConsumptionBias - 1.0) * 1.5 +
                                        (agent.firmInvestmentBias - 1.0) * 1.0;
                c.confidenceIndex = Clamp(c.confidenceIndex + eventConfidence + behaviorSignal + eventDemand * 0.08, 50, 150);
            }

            // Build bilateral trade from relative productivity/FX competitiveness, then
            // feed each country's balanced net exports into next month's GDP identity.
            RefreshTradeAndNetExports(world);
        }

        public void AddEvent(EconomicEvent economicEvent)
        {
            if (economicEvent == null || string.IsNullOrWhiteSpace(economicEvent.eventId) || economicEvent.monthsRemaining <= 0)
                throw new ArgumentException("Event requires an ID and positive duration.");
            foreach (EconomicEvent existing in State.events)
                if (existing.eventId == economicEvent.eventId) throw new ArgumentException("Duplicate event ID: " + economicEvent.eventId);
            var list = new List<EconomicEvent>(State.events ?? new EconomicEvent[0]); list.Add(economicEvent); State.events = list.ToArray();
        }

        public void Step(WorldState world)
        {
            if (world == null || world.countries == null) throw new ArgumentNullException(nameof(world));
            UpdateIndustries(world);       // output is allocated to exactly 100% of real GDP
            UpdateCommodities(world);      // supply/demand proxy from industry accounts + active shocks
            UpdateTrade(world);            // gross bilateral turnover; explicitly not used as NX
            UpdateGovernment(world);       // monthly debt stock-flow update
            UpdateFinance(world);          // rates, credit, equity and capital-flow indicators
            UpdateAgents(world);           // bounded adaptive decision parameters for next month
            DecayEvents();
            Validate(world, State);
            State.stageMetrics = stageEngine.Calculate(world, State);
            if (State.stageMetrics == null || State.stageMetrics.Length != world.countries.Length * 200)
                throw new InvalidOperationException("100-stage engine did not produce exactly 200 metrics per country.");
        }

        private IntegratedWorld CreateInitial(WorldState w)
        {
            if (w == null || w.countries == null) throw new ArgumentException("World state is missing.");
            var s = new IntegratedWorld();
            var inds = new List<IndustryAccount>(); var fin = new List<FinancialAccount>();
            var gov = new List<GovernmentAccount>(); var agents = new List<DecisionAgent>();
            foreach (CountryState c in w.countries)
            {
                for (int i = 0; i < SectorNames.Length; i++)
                {
                    double output = c.realGdpBillion * SectorShares[i];
                    inds.Add(new IndustryAccount { countryId = c.countryId, industryId = SectorNames[i], output = output,
                        capacity = output * 1.10, inventory = output / 12.0, employment = SectorShares[i] * 100.0,
                        wageIndex = 100, investment = c.investmentBillion * SectorShares[i], operatingMargin = .12 });
                }
                fin.Add(new FinancialAccount { countryId = c.countryId, bondYieldPct = c.policyRateAnnualPct + 1.2,
                    creditGrowthPct = 3, creditSpreadPct = 1.5, equityIndex = 100, defaultRatePct = 1.2, capitalFlowIndex = 100 });
                double tax = c.nominalGdpBillion * .18;
                gov.Add(new GovernmentAccount { countryId = c.countryId, taxRevenue = tax,
                    spending = c.governmentSpendingBillion * c.gdpDeflatorIndex / 100.0,
                    deficit = c.governmentSpendingBillion * c.gdpDeflatorIndex / 100.0 - tax,
                    debt = c.nominalGdpBillion * .65, debtToGdpPct = 65 });
                agents.Add(new DecisionAgent { countryId = c.countryId, householdConsumptionBias = 1,
                    firmInvestmentBias = 1, policyResponseBias = 1 });
            }
            var comm = new List<CommodityMarket>();
            string[] names = { "CrudeOil", "NaturalGas", "Coal", "Copper", "Aluminium", "IronOre", "Lithium", "Nickel", "Wheat", "Corn", "Soybeans", "Gold" };
            foreach (string n in names) comm.Add(new CommodityMarket { commodityId = n, unit = "index", priceIndex = 100, supplyIndex = 100, demandIndex = 100, inventoryIndex = 100 });
            s.industries = inds.ToArray(); s.finance = fin.ToArray(); s.government = gov.ToArray(); s.agents = agents.ToArray();
            s.commodities = comm.ToArray(); s.trade = new BilateralTrade[0]; s.events = new EconomicEvent[0];
            return s;
        }

        private void UpdateIndustries(WorldState w)
        {
            foreach (CountryState c in w.countries)
            {
                double totalWeight = 0;
                for (int i = 0; i < SectorNames.Length; i++) totalWeight += SectorShares[i] * SectorProductivityFactor(c, i);
                foreach (IndustryAccount a in State.industries)
                {
                    if (a.countryId != c.countryId) continue;
                    int index = Array.IndexOf(SectorNames, a.industryId);
                    double weight = SectorShares[index] * SectorProductivityFactor(c, index) / totalWeight;
                    double targetOutput = c.realGdpBillion * weight;
                    double oldOutput = Math.Max(0.001, a.output);
                    double sectorGrowth = targetOutput / oldOutput - 1.0;
                    a.output = targetOutput;
                    a.capacity = Math.Max(a.output, a.capacity * (1.0 + Clamp(sectorGrowth * .20, -.01, .01)));
                    a.inventory = Math.Max(0, a.inventory + (a.output / 12.0 - a.output / Math.Max(1.0, a.capacity) * a.output / 12.0) * .15);
                    a.employment = Math.Max(.01, a.employment * (1.0 + Clamp(sectorGrowth * .35, -.03, .03)));
                    a.wageIndex = Math.Max(50, Math.Min(250, a.wageIndex * (1.0 + c.inflationAnnualPct / 1200.0)));
                    a.investment = Math.Max(0, c.investmentBillion * weight);
                    a.operatingMargin = Clamp(.12 + (a.capacity <= 0 ? 0 : (a.output / a.capacity - .85) * .08), -.10, .35);
                }
            }
        }

        private double SectorProductivityFactor(CountryState c, int sector)
        {
            // A small differential response keeps sector shares dynamic without creating an artificial GDP residual.
            double technologyTilt = sector == 7 ? (c.productivityIndex / 100.0 - 1.0) * .15 : 0;
            return Math.Max(.5, 1.0 + technologyTilt);
        }

        private void UpdateCommodities(WorldState w)
        {
            double worldOutput = 0, energyMining = 0, agriculture = 0, manufacturing = 0;
            foreach (IndustryAccount a in State.industries)
            {
                worldOutput += a.output;
                if (a.industryId == "Energy" || a.industryId == "Mining") energyMining += a.output;
                if (a.industryId == "Agriculture") agriculture += a.output;
                if (a.industryId == "Manufacturing") manufacturing += a.output;
            }
            foreach (CommodityMarket m in State.commodities)
            {
                bool food = m.commodityId == "Wheat" || m.commodityId == "Corn" || m.commodityId == "Soybeans";
                bool metal = m.commodityId == "Copper" || m.commodityId == "Aluminium" || m.commodityId == "IronOre" || m.commodityId == "Lithium" || m.commodityId == "Nickel";
                double supply = food ? agriculture : (metal || m.commodityId == "CrudeOil" || m.commodityId == "NaturalGas" || m.commodityId == "Coal") ? energyMining : worldOutput * .025;
                double demand = food ? worldOutput * .045 : metal ? manufacturing * .30 : worldOutput * .055;
                double eventShock = 0;
                foreach (EconomicEvent ev in State.events) eventShock += ev.supplyShockPct;
                double imbalance = Clamp((demand - supply) / Math.Max(1, supply), -.25, .25) + Clamp(-eventShock / 100.0, -.20, .20);
                m.supplyIndex = 100.0 * supply / Math.Max(1, worldOutput * (food ? .04 : .06));
                m.demandIndex = 100.0 * demand / Math.Max(1, worldOutput * (food ? .045 : metal ? .054 : .055));
                m.priceIndex = Clamp(m.priceIndex * (1.0 + imbalance * .015), 20, 500);
                m.inventoryIndex = Clamp(m.inventoryIndex + (supply - demand) / Math.Max(1, worldOutput) * 12.0, 10, 300);
            }
        }

        private void UpdateTrade(WorldState w)
        {
            RefreshTradeAndNetExports(w);
        }

        private void RefreshTradeAndNetExports(WorldState w)
        {
            var rows = new List<BilateralTrade>();
            CountryState[] countries = w.countries;
            var netExports = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (CountryState c in countries) netExports[c.countryId] = 0.0;

            // Every bilateral flow is recorded once as an export and once as the partner's import.
            // Relative productivity and FX indices tilt direction, while the pair total remains balanced.
            for (int i = 0; i < countries.Length; i++)
            {
                for (int j = i + 1; j < countries.Length; j++)
                {
                    CountryState a = countries[i], b = countries[j];
                    double baseFlow = Math.Min(a.realGdpBillion, b.realGdpBillion) * 0.0007;
                    double compA = Clamp(a.productivityIndex / Math.Max(1.0, a.exchangeRateIndex), 0.25, 4.0);
                    double compB = Clamp(b.productivityIndex / Math.Max(1.0, b.exchangeRateIndex), 0.25, 4.0);
                    double shareA = compA / (compA + compB);
                    double flowAToB = baseFlow * (0.5 + shareA);
                    double flowBToA = baseFlow * (1.5 - shareA);

                    rows.Add(new BilateralTrade { exporterId = a.countryId, importerId = b.countryId, commodityId = "TradeProxy", value = flowAToB });
                    rows.Add(new BilateralTrade { exporterId = b.countryId, importerId = a.countryId, commodityId = "TradeProxy", value = flowBToA });
                    netExports[a.countryId] += flowAToB - flowBToA;
                    netExports[b.countryId] += flowBToA - flowAToB;
                }
            }

            // Keep NX within a conservative prototype range and reconcile C+I+G+NX to existing GDP.
            foreach (CountryState c in countries)
            {
                double nx = Clamp(netExports[c.countryId], -c.realGdpBillion * 0.02, c.realGdpBillion * 0.02);
                double domesticDemand = c.consumptionBillion + c.investmentBillion;
                double targetDomesticDemand = c.realGdpBillion - c.governmentSpendingBillion - nx;
                if (targetDomesticDemand < 0.0)
                    throw new InvalidOperationException("Trade/NX leaves negative domestic demand for " + c.countryId);
                if (domesticDemand > 1e-9)
                {
                    double scale = targetDomesticDemand / domesticDemand;
                    c.consumptionBillion *= scale;
                    c.investmentBillion *= scale;
                }
                else
                {
                    c.consumptionBillion = targetDomesticDemand * 0.8;
                    c.investmentBillion = targetDomesticDemand * 0.2;
                }
                c.netExportsBillion = nx;
            }
            State.trade = rows.ToArray();
        }

        private void UpdateGovernment(WorldState w)
        {
            foreach (GovernmentAccount g in State.government)
            {
                CountryState c = Find(w, g.countryId);
                g.taxRevenue = c.nominalGdpBillion * .18;
                g.spending = c.governmentSpendingBillion * c.gdpDeflatorIndex / 100.0;
                g.deficit = g.spending - g.taxRevenue;
                g.debt = Math.Max(0, g.debt + g.deficit / 12.0);
                g.debtToGdpPct = g.debt / Math.Max(1, c.nominalGdpBillion) * 100.0;
            }
        }

        private void UpdateFinance(WorldState w)
        {
            foreach (FinancialAccount f in State.finance)
            {
                CountryState c = Find(w, f.countryId);
                DecisionAgent agent = FindAgent(c.countryId);
                f.bondYieldPct = Clamp(c.policyRateAnnualPct * agent.policyResponseBias + f.creditSpreadPct, 0, 30);
                f.creditGrowthPct = Clamp(2.0 + (c.gdpGrowthAnnualPct - c.policyRateAnnualPct) * .15, -10, 20);
                f.equityIndex = Clamp(f.equityIndex * (1.0 + c.gdpGrowthAnnualPct / 1200.0 - c.policyRateAnnualPct / 24000.0), 1, 100000);
                f.defaultRatePct = Clamp(1.5 + (c.policyRateAnnualPct - c.gdpGrowthAnnualPct) * .08, .1, 20);
                f.capitalFlowIndex = Clamp(f.capitalFlowIndex + (c.policyRateAnnualPct - 3.0) * .02 - c.riskPremiumAnnualPct * .01, 20, 200);
            }
        }

        private void UpdateAgents(WorldState w)
        {
            foreach (DecisionAgent a in State.agents)
            {
                CountryState c = Find(w, a.countryId);
                a.householdConsumptionBias = Clamp(a.householdConsumptionBias + (2.0 - c.inflationAnnualPct) * .0008 - (c.unemploymentPct - 5.0) * .0003, .75, 1.25);
                a.firmInvestmentBias = Clamp(a.firmInvestmentBias + (c.gdpGrowthAnnualPct - 2.0) * .0005 - (c.policyRateAnnualPct - 3.0) * .0002, .70, 1.30);
                a.policyResponseBias = Clamp(a.policyResponseBias + (c.inflationAnnualPct - 2.0) * .0002, .75, 1.25);
            }
        }

        private void DecayEvents()
        {
            var active = new List<EconomicEvent>();
            foreach (EconomicEvent e in State.events) { e.monthsRemaining--; if (e.monthsRemaining > 0) active.Add(e); }
            State.events = active.ToArray();
        }

        public static void Validate(WorldState w) { Validate(w, null); }
        public static void Validate(WorldState w, IntegratedWorld s)
        {
            if (w == null || w.countries == null || w.countries.Length == 0) throw new InvalidOperationException("Integrated engine: missing world/countries.");
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CountryState c in w.countries)
            {
                if (c == null || string.IsNullOrEmpty(c.countryId) || !ids.Add(c.countryId)) throw new InvalidOperationException("Integrated engine: invalid country ID.");
                if (!Finite(c.realGdpBillion) || c.realGdpBillion <= 0 || !Finite(c.nominalGdpBillion) || c.nominalGdpBillion <= 0) throw new InvalidOperationException("Integrated engine: invalid GDP " + c.countryId);
            }
            if (s == null) return;
            Require(s.industries, "industries"); Require(s.trade, "trade"); Require(s.commodities, "commodities");
            Require(s.finance, "finance"); Require(s.government, "government"); Require(s.events, "events"); Require(s.agents, "agents");
            if (s.industries.Length != w.countries.Length * SectorNames.Length || s.finance.Length != w.countries.Length || s.government.Length != w.countries.Length || s.agents.Length != w.countries.Length)
                throw new InvalidOperationException("Integrated engine: account count does not match countries/sectors.");
            foreach (CountryState c in w.countries)
            {
                double sectorTotal = 0; var sectorIds = new HashSet<string>();
                foreach (IndustryAccount a in s.industries) if (a.countryId == c.countryId)
                {
                    if (!sectorIds.Add(a.industryId) || !Finite(a.output) || a.output < 0 || !Finite(a.capacity) || a.capacity < a.output || !Finite(a.inventory) || a.inventory < 0 || !Finite(a.employment) || a.employment < 0 || !Finite(a.wageIndex) || !Finite(a.investment) || a.investment < 0 || !Finite(a.operatingMargin)) throw new InvalidOperationException("Integrated engine: invalid industry account.");
                    sectorTotal += a.output;
                }
                if (sectorIds.Count != SectorNames.Length || Math.Abs(sectorTotal - c.realGdpBillion) / Math.Max(1, c.realGdpBillion) > 1e-8)
                    throw new InvalidOperationException("Industry output does not reconcile to GDP: " + c.countryId);
            }
            foreach (BilateralTrade t in s.trade) if (t == null || !ids.Contains(t.exporterId) || !ids.Contains(t.importerId) || t.exporterId == t.importerId || !Finite(t.value) || t.value < 0) throw new InvalidOperationException("Integrated engine: invalid trade row.");
            foreach (CommodityMarket m in s.commodities) if (m == null || !Finite(m.priceIndex) || m.priceIndex <= 0 || !Finite(m.supplyIndex) || !Finite(m.demandIndex) || !Finite(m.inventoryIndex)) throw new InvalidOperationException("Integrated engine: invalid commodity market.");
            foreach (FinancialAccount f in s.finance) if (f == null || !ids.Contains(f.countryId) || !Finite(f.bondYieldPct) || !Finite(f.equityIndex) || f.equityIndex <= 0 || !Finite(f.creditGrowthPct) || !Finite(f.defaultRatePct) || !Finite(f.capitalFlowIndex)) throw new InvalidOperationException("Integrated engine: invalid financial account.");
            foreach (GovernmentAccount g in s.government) if (g == null || !ids.Contains(g.countryId) || !Finite(g.taxRevenue) || !Finite(g.spending) || !Finite(g.deficit) || !Finite(g.debt) || g.debt < 0 || !Finite(g.debtToGdpPct)) throw new InvalidOperationException("Integrated engine: invalid government account.");
            foreach (DecisionAgent a in s.agents) if (a == null || !ids.Contains(a.countryId) || !Finite(a.householdConsumptionBias) || !Finite(a.firmInvestmentBias) || !Finite(a.policyResponseBias) || a.householdConsumptionBias < .5 || a.firmInvestmentBias < .5) throw new InvalidOperationException("Integrated engine: invalid decision agent.");
            foreach (EconomicEvent e in s.events) if (e == null || string.IsNullOrEmpty(e.eventId) || e.monthsRemaining < 0 || !Finite(e.supplyShockPct) || !Finite(e.demandShockPct) || !Finite(e.confidenceShock)) throw new InvalidOperationException("Integrated engine: invalid economic event.");
        }

        private void MigrateAndValidate(WorldState world, IntegratedWorld state)
        {
            if (state == null) state = CreateInitial(world);
            if (state.simulationVersion < 4) state.simulationVersion = 4;

            // Keep valid non-industry accounts from the save. Rebuild only industry rows
            // when their layout is incomplete or sector identities cannot be mapped.
            bool rebuildIndustries = state.simulationVersion < 2 || state.industries == null ||
                state.industries.Length != world.countries.Length * SectorNames.Length;
            if (!rebuildIndustries)
            {
                foreach (CountryState c in world.countries)
                {
                    var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (IndustryAccount a in state.industries)
                    {
                        if (a == null || a.countryId == null || a.countryId != c.countryId) continue;
                        if (Array.IndexOf(SectorNames, a.industryId) < 0 || !seen.Add(a.industryId) ||
                            !Finite(a.output) || a.output < 0)
                        { rebuildIndustries = true; break; }
                    }
                    if (seen.Count != SectorNames.Length) rebuildIndustries = true;
                    if (rebuildIndustries) break;
                }
            }

            if (rebuildIndustries)
            {
                IntegratedWorld fresh = CreateInitial(world);
                state.industries = fresh.industries;
            }
            else
            {
                // Reconcile legacy saved sector totals to the current real GDP while
                // retaining each sector's relative share and its other saved indicators.
                foreach (CountryState c in world.countries)
                {
                    double total = 0.0;
                    foreach (IndustryAccount a in state.industries)
                        if (a.countryId == c.countryId && Finite(a.output) && a.output > 0) total += a.output;
                    if (!Finite(total) || total <= 0)
                    {
                        IntegratedWorld fresh = CreateInitial(world);
                        foreach (IndustryAccount replacement in fresh.industries)
                            if (replacement.countryId == c.countryId)
                                for (int i = 0; i < state.industries.Length; i++)
                                    if (state.industries[i].countryId == c.countryId && state.industries[i].industryId == replacement.industryId)
                                        state.industries[i] = replacement;
                    }
                    else
                    {
                        double scale = c.realGdpBillion / total;
                        foreach (IndustryAccount a in state.industries)
                        {
                            if (a.countryId != c.countryId) continue;
                            a.output = Math.Max(0.0, a.output) * scale;
                            a.capacity = Math.Max(a.output, Finite(a.capacity) ? a.capacity * scale : a.output * 1.10);
                            if (!Finite(a.inventory) || a.inventory < 0) a.inventory = a.output / 12.0;
                            if (!Finite(a.employment) || a.employment < 0) a.employment = 0.01;
                            if (!Finite(a.wageIndex) || a.wageIndex <= 0) a.wageIndex = 100.0;
                            if (!Finite(a.investment) || a.investment < 0) a.investment = 0.0;
                            if (!Finite(a.operatingMargin)) a.operatingMargin = 0.12;
                        }
                    }
                }
            }

            // Repair optional arrays independently so one missing account family does
            // not erase the other saved account families.
            IntegratedWorld defaults = CreateInitial(world);
            if (state.trade == null) state.trade = new BilateralTrade[0];
            if (state.commodities == null) state.commodities = defaults.commodities;
            if (state.finance == null || state.finance.Length != world.countries.Length) state.finance = defaults.finance;
            if (state.government == null || state.government.Length != world.countries.Length) state.government = defaults.government;
            if (state.agents == null || state.agents.Length != world.countries.Length) state.agents = defaults.agents;
            if (state.events == null) state.events = new EconomicEvent[0];
            state.simulationVersion = 4;
            State = state;
            Validate(world, State);
        }
        private DecisionAgent FindAgent(string id) { foreach (DecisionAgent a in State.agents) if (a.countryId == id) return a; throw new InvalidOperationException("Missing decision agent: " + id); }
        private static bool Targets(EconomicEvent e, string id) { return string.IsNullOrEmpty(e.targetCountryId) || e.targetCountryId == id; }
        private static CountryState Find(WorldState w, string id) { foreach (CountryState c in w.countries) if (c.countryId == id) return c; throw new InvalidOperationException("Unknown country " + id); }
        private static void Require(Array value, string name) { if (value == null) throw new InvalidOperationException("Integrated engine: missing " + name + " array."); }
        private static bool Finite(double x) { return !double.IsNaN(x) && !double.IsInfinity(x); }
        private static double Clamp(double v, double min, double max) { return Math.Max(min, Math.Min(max, v)); }
    }
}
