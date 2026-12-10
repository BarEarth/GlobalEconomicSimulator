using System;
using System.Collections.Generic;
using GES.Data;
using GES.Diagnostics;

namespace GES.Integrated
{
    [Serializable]
    public sealed class GESStageMetric
    {
        public string countryId;
        public int stageId;
        public string domain;
        public string name;
        public string unit;
        public double value;
        public int periodYear;
        public int periodMonth;
    }

    /// <summary>
    /// First integrated execution layer for the 100 GES work packages.
    /// Metrics are transparent analytical indicators derived from the existing simulation accounts.
    /// Coefficients are prototype assumptions, not empirically calibrated estimates.
    /// </summary>
    public sealed class GES100StageEngine
    {
        private static readonly List<GESStageDefinition> StageDefinitions = GESStageCatalog.All();
        private readonly string[] domains = {
            "경제 데이터 기반","거시경제","산업경제","국제무역·공급망","금융시장",
            "원자재·에너지","정부·중앙은행 정책","경제주체·행동 모델","국제 충격·위기·환경","분석·예측·통합",
            "국가·인구·가계 심화","기업·생산 네트워크 심화","노동·임금·사회경제","부동산·인프라·지역",
            "에너지 전환·환경경제","국제금융·외환 심화","금융상품·시장구조","정책·제도·지정학",
            "데이터·계량·검증","시나리오·전략·시스템 통합"
        };

        public GESStageMetric[] Calculate(WorldState world, IntegratedWorld integrated)
        {
            if (world == null || world.countries == null) throw new ArgumentNullException(nameof(world));
            var output = new List<GESStageMetric>(world.countries.Length * 200);
            foreach (CountryState c in world.countries)
            {
                IndustryAccount[] industries = FilterIndustries(integrated, c.countryId);
                FinancialAccount finance = FindFinance(integrated, c.countryId);
                GovernmentAccount government = FindGovernment(integrated, c.countryId);
                DecisionAgent agent = FindAgent(integrated, c.countryId);
                double gdp = Math.Max(0.001, c.realGdpBillion);
                double nominal = Math.Max(0.001, c.nominalGdpBillion);
                double cShare = c.consumptionBillion / gdp;
                double iShare = c.investmentBillion / gdp;
                double gShare = c.governmentSpendingBillion / gdp;
                double nxShare = c.netExportsBillion / gdp;
                double totalIndustry = SumOutput(industries);
                double capacity = SumCapacity(industries);
                double inventory = SumInventory(industries);
                double employment = SumEmployment(industries);
                double weightedWage = WeightedWage(industries);
                double averageMargin = AverageMargin(industries);
                double tradeValue = TradeValue(integrated, c.countryId);
                double commodityPrice = AverageCommodityPrice(integrated);
                double commoditySupply = AverageCommoditySupply(integrated);
                double commodityDemand = AverageCommodityDemand(integrated);
                double debt = government == null ? nominal * .65 : government.debt;
                double tax = government == null ? nominal * .18 : government.taxRevenue;
                double spending = government == null ? c.governmentSpendingBillion : government.spending;
                double bondYield = finance == null ? c.policyRateAnnualPct + 1.2 : finance.bondYieldPct;
                double creditGrowth = finance == null ? 0 : finance.creditGrowthPct;
                double creditSpread = finance == null ? 0 : finance.creditSpreadPct;
                double equity = finance == null ? 100 : finance.equityIndex;
                double defaultRate = finance == null ? 0 : finance.defaultRatePct;
                double capitalFlow = finance == null ? 100 : finance.capitalFlowIndex;
                double confidence = c.confidenceIndex;
                double realRate = c.policyRateAnnualPct - c.inflationAnnualPct;
                double debtRatio = debt / nominal * 100.0;
                double fiscalBalance = tax - spending;
                double capacityUtil = capacity <= 0 ? 0 : totalIndustry / capacity * 100.0;
                double inventoryMonths = totalIndustry <= 0 ? 0 : inventory / totalIndustry * 12.0;
                double tradeOpenness = tradeValue / gdp * 100.0;
                double outputGapProxy = (capacityUtil - 82.0);
                double stress = Clamp((defaultRate * 8.0 + creditSpread * 5.0 + Math.Max(0, debtRatio - 80) * .12 +
                                       Math.Max(0, c.riskPremiumAnnualPct - 2) * 2.0) / 4.0, 0, 100);
                double householdPressure = Clamp((c.unemploymentPct - 5) * 2.0 + (c.inflationAnnualPct - 2) * 1.5 -
                                                 (confidence - 100) * .15, -100, 100);
                double policyGap = c.inflationAnnualPct - 2.0;
                double commodityGap = commodityDemand - commoditySupply;

                double[] v = new double[100];
                string[] units = new string[100];
                // 1-10: data foundation and account integrity
                Set(v, units, 1, gdp, "USD bn"); Set(v, units, 2, nominal, "USD bn");
                Set(v, units, 3, c.gdpDeflatorIndex, "index"); Set(v, units, 4, c.gdpGrowthAnnualPct, "% ann.");
                Set(v, units, 5, c.inflationAnnualPct, "%"); Set(v, units, 6, c.unemploymentPct, "%");
                Set(v, units, 7, c.policyRateAnnualPct, "%"); Set(v, units, 8, c.exchangeRateIndex, "index");
                Set(v, units, 9, confidence, "index"); Set(v, units, 10, Math.Abs(gdp - (c.consumptionBillion + c.investmentBillion + c.governmentSpendingBillion + c.netExportsBillion)), "USD bn residual");
                // 11-20: macroeconomics
                Set(v, units, 11, cShare * 100, "% GDP"); Set(v, units, 12, iShare * 100, "% GDP");
                Set(v, units, 13, gShare * 100, "% GDP"); Set(v, units, 14, nxShare * 100, "% GDP");
                Set(v, units, 15, (1.0 - cShare - gShare) * 100, "% GDP proxy");
                Set(v, units, 16, c.gdpDeflatorIndex / 100.0 * 100.0, "index");
                Set(v, units, 17, outputGapProxy, "pp proxy"); Set(v, units, 18, realRate, "%");
                Set(v, units, 19, Clamp(c.policyRateAnnualPct - 2.0 - c.inflationAnnualPct, -20, 20), "pp");
                Set(v, units, 20, gdp * (1.0 + Clamp(c.productivityGrowthAnnualPct, -2, 8) / 100.0), "USD bn proxy");
                // 21-30: industry and production
                Set(v, units, 21, totalIndustry, "USD bn"); Set(v, units, 22, capacity, "USD bn");
                Set(v, units, 23, capacityUtil, "%"); Set(v, units, 24, inventory, "USD bn");
                Set(v, units, 25, inventoryMonths, "months"); Set(v, units, 26, employment, "index");
                Set(v, units, 27, weightedWage, "index"); Set(v, units, 28, SumInvestment(industries), "USD bn");
                Set(v, units, 29, averageMargin * 100, "%"); Set(v, units, 30, capacity <= 0 ? 0 : (capacity-totalIndustry)/capacity*100, "% spare");
                // 31-40: trade and supply chains
                Set(v, units, 31, tradeValue, "USD bn proxy"); Set(v, units, 32, tradeOpenness, "% GDP");
                Set(v, units, 33, c.netExportsBillion, "USD bn"); Set(v, units, 34, nxShare * 100, "% GDP");
                Set(v, units, 35, commoditySupply, "index"); Set(v, units, 36, commodityDemand, "index");
                Set(v, units, 37, commodityGap, "index gap"); Set(v, units, 38, c.exchangeRateIndex, "index");
                Set(v, units, 39, tradeValue * Clamp(c.exchangeRateIndex, 50, 200)/100.0, "USD bn FX proxy");
                Set(v, units, 40, Clamp(tradeOpenness * .4 + Math.Abs(nxShare)*100, 0, 200), "exposure index");
                // 41-50: finance
                Set(v, units, 41, bondYield, "%"); Set(v, units, 42, creditGrowth, "%");
                Set(v, units, 43, creditSpread, "pp"); Set(v, units, 44, equity, "index");
                Set(v, units, 45, defaultRate, "%"); Set(v, units, 46, capitalFlow, "index");
                Set(v, units, 47, debtRatio, "% GDP"); Set(v, units, 48, c.riskPremiumAnnualPct, "%");
                Set(v, units, 49, Clamp((bondYield-c.policyRateAnnualPct), -10, 30), "term/risk spread pp");
                Set(v, units, 50, stress, "stress index");
                // 51-60: commodities and energy
                Set(v, units, 51, CommodityPrice(integrated, "CrudeOil"), "index");
                Set(v, units, 52, CommodityPrice(integrated, "NaturalGas"), "index");
                Set(v, units, 53, CommodityPrice(integrated, "Coal"), "index");
                Set(v, units, 54, CommodityPrice(integrated, "Copper"), "index");
                Set(v, units, 55, CommodityPrice(integrated, "IronOre"), "index");
                Set(v, units, 56, CommodityPrice(integrated, "Lithium"), "index");
                Set(v, units, 57, CommodityPrice(integrated, "Gold"), "index");
                Set(v, units, 58, CommodityPrice(integrated, "Wheat"), "index");
                Set(v, units, 59, commodityPrice, "index avg");
                Set(v, units, 60, Clamp(commodityGap + 100, 0, 200), "balance index");
                // 61-70: fiscal and monetary policy
                Set(v, units, 61, tax, "USD bn"); Set(v, units, 62, spending, "USD bn");
                Set(v, units, 63, fiscalBalance, "USD bn"); Set(v, units, 64, debt, "USD bn");
                Set(v, units, 65, debtRatio, "% GDP"); Set(v, units, 66, tax/nominal*100, "% GDP");
                Set(v, units, 67, spending/nominal*100, "% GDP"); Set(v, units, 68, c.policyRateAnnualPct, "%");
                Set(v, units, 69, realRate, "%"); Set(v, units, 70, Clamp(policyGap, -20, 30), "pp vs 2% target");
                // 71-80: agents and behavior
                Set(v, units, 71, agent == null ? 1 : agent.householdConsumptionBias, "bias");
                Set(v, units, 72, agent == null ? 1 : agent.firmInvestmentBias, "bias");
                Set(v, units, 73, agent == null ? 1 : agent.policyResponseBias, "bias");
                Set(v, units, 74, householdPressure, "pressure index");
                Set(v, units, 75, confidence, "index"); Set(v, units, 76, c.unemploymentPct, "%");
                Set(v, units, 77, weightedWage, "index"); Set(v, units, 78, cShare*100, "% GDP");
                Set(v, units, 79, iShare*100, "% GDP"); Set(v, units, 80, Clamp((confidence-100)*.5 - householdPressure*.2, -100, 100), "sentiment proxy");
                // 81-90: shocks and systemic risk
                Set(v, units, 81, stress, "stress index"); Set(v, units, 82, c.riskPremiumAnnualPct, "%");
                Set(v, units, 83, Math.Max(0, commodityGap), "shortage index"); Set(v, units, 84, Math.Max(0, -commodityGap), "surplus index");
                Set(v, units, 85, Math.Max(0, c.unemploymentPct-5), "pp"); Set(v, units, 86, Math.Max(0, c.inflationAnnualPct-4), "pp");
                Set(v, units, 87, Math.Max(0, debtRatio-80), "pp"); Set(v, units, 88, Math.Abs(c.exchangeRateIndex-100), "deviation");
                Set(v, units, 89, Clamp(stress + Math.Max(0,householdPressure)*.2, 0, 100), "composite risk");
                Set(v, units, 90, Clamp(100-stress, 0, 100), "resilience index");
                // 91-100: analytical and forecast indicators
                Set(v, units, 91, c.gdpGrowthAnnualPct, "% ann."); Set(v, units, 92, c.inflationAnnualPct, "%");
                Set(v, units, 93, c.unemploymentPct, "%"); Set(v, units, 94, realRate, "%");
                Set(v, units, 95, Clamp(c.gdpGrowthAnnualPct - c.inflationAnnualPct, -50, 50), "growth-inflation spread");
                Set(v, units, 96, Clamp(c.gdpGrowthAnnualPct + c.productivityGrowthAnnualPct, -50, 50), "% proxy");
                Set(v, units, 97, Clamp((capacityUtil-80)*.25 + c.gdpGrowthAnnualPct*.15, -20, 20), "cycle proxy");
                Set(v, units, 98, Clamp((100-stress)*.4 + confidence*.3 + (100-defaultRate*10)*.3, 0, 100), "stability index");
                Set(v, units, 99, Clamp((c.gdpGrowthAnnualPct*.4) - (c.inflationAnnualPct*.25) - (stress*.03), -30, 30), "scenario score");
                Set(v, units, 100, AccountResidual(c), "USD bn residual");

                for (int id = 1; id <= 100; id++)
                {
                    double value = Finite(v[id-1]) ? v[id-1] : 0.0;
                    output.Add(new GESStageMetric {
                        countryId = c.countryId, stageId = id, domain = domains[(id-1)/10],
                        name = StageDefinitions[id-1].name, unit = units[id-1] ?? "index",
                        value = value, periodYear = world.year, periodMonth = world.month
                    });
                }

                // Stages 101-200: extended distributional, corporate, labor, infrastructure,
                // energy-transition, cross-border finance, policy and model-validation indicators.
                // These are explicit prototype proxies until detailed microdata and calibrated models are connected.
                double[] x = new double[100];
                string[] xu = new string[100];
                double tradePerGdp = tradeValue / gdp * 100.0;
                double investmentRate = iShare * 100.0;
                double fiscalRatio = fiscalBalance / nominal * 100.0;
                double wagePressure = weightedWage - 100.0;
                double energyPrice = (CommodityPrice(integrated, "CrudeOil") +
                    CommodityPrice(integrated, "NaturalGas") + CommodityPrice(integrated, "Coal")) / 3.0;
                double metalsPrice = (CommodityPrice(integrated, "Copper") +
                    CommodityPrice(integrated, "IronOre") + CommodityPrice(integrated, "Lithium")) / 3.0;
                double foodPrice = (CommodityPrice(integrated, "Wheat") + CommodityPrice(integrated, "Corn")) / 2.0;
                double financialStress = Clamp(stress + creditSpread * 2.0 + defaultRate * 1.5, 0, 100);
                double externalExposure = Clamp(tradePerGdp + Math.Abs(capitalFlow-100)*.25, 0, 250);
                double fiscalSpace = Clamp(100.0 - debtRatio, -100, 100);
                double laborTightness = Clamp(100.0 - c.unemploymentPct * 5.0, 0, 150);
                double infrastructurePressure = Clamp(capacityUtil - 85.0, -100, 100);
                double transitionPressure = Clamp(energyPrice - 100.0, -100, 200);
                double inequalityProxy = Clamp(Math.Abs(weightedWage-100.0)*.5 + Math.Max(0,c.unemploymentPct-5)*1.5, 0, 100);
                double forecastRisk = Clamp(financialStress*.35 + Math.Abs(c.gdpGrowthAnnualPct)*.25 +
                    Math.Abs(c.inflationAnnualPct-2)*.8, 0, 100);

                SetExtended(x,xu,101, Math.Max(0, employment), "employment index proxy");
                SetExtended(x,xu,102, Clamp(employment/Math.Max(1,gdp)*1000,0,500), "labor intensity proxy");
                SetExtended(x,xu,103, Clamp(weightedWage,0,500), "wage index");
                SetExtended(x,xu,104, Clamp(cShare*100,0,150), "% GDP");
                SetExtended(x,xu,105, Clamp((1-cShare)*100,-100,100), "% GDP residual proxy");
                SetExtended(x,xu,106, Clamp(investmentRate,0,100), "% GDP");
                SetExtended(x,xu,107, Clamp(debtRatio,0,1000), "% GDP");
                SetExtended(x,xu,108, Clamp(laborTightness,0,150), "labor tightness index");
                SetExtended(x,xu,109, Clamp(c.productivityGrowthAnnualPct,-20,30), "%");
                SetExtended(x,xu,110, Clamp(c.unemploymentPct,0,100), "%");
                SetExtended(x,xu,111, Clamp(capacityUtil,0,200), "%");
                SetExtended(x,xu,112, Clamp(averageMargin*100,-100,100), "%");
                SetExtended(x,xu,113, Clamp(totalIndustry/Math.Max(.001,gdp)*100,0,200), "% GDP");
                SetExtended(x,xu,114, Clamp(inventoryMonths,0,120), "months");
                SetExtended(x,xu,115, Clamp(SumInvestment(industries)/Math.Max(.001,gdp)*100,0,200), "% GDP");
                SetExtended(x,xu,116, Clamp(weightedWage/Math.Max(1,c.unemploymentPct),0,500), "wage/unemployment proxy");
                SetExtended(x,xu,117, Clamp(capacity/Math.Max(.001,gdp)*100,0,500), "% GDP");
                SetExtended(x,xu,118, Clamp(infrastructurePressure,-100,100), "capacity pressure pp");
                SetExtended(x,xu,119, Clamp(averageMargin*100 - creditSpread, -100,100), "margin-credit spread");
                SetExtended(x,xu,120, Clamp((capacityUtil+averageMargin*100)*.5, -100,200), "production condition");
                SetExtended(x,xu,121, Clamp(c.unemploymentPct,0,100), "%");
                SetExtended(x,xu,122, Clamp(wagePressure,-100,300), "wage index deviation");
                SetExtended(x,xu,123, Clamp(laborTightness,0,150), "labor tightness");
                SetExtended(x,xu,124, Clamp(c.productivityGrowthAnnualPct, -20,30), "%");
                SetExtended(x,xu,125, Clamp(weightedWage * c.unemploymentPct / 100.0,0,500), "wage-unemployment proxy");
                SetExtended(x,xu,126, Clamp(investmentRate + c.productivityGrowthAnnualPct,-50,150), "growth capacity proxy");
                SetExtended(x,xu,127, Clamp(inequalityProxy,0,100), "inequality proxy");
                SetExtended(x,xu,128, Clamp(c.inflationAnnualPct - c.gdpGrowthAnnualPct,-50,50), "real income pressure");
                SetExtended(x,xu,129, Clamp(Math.Max(0,c.unemploymentPct-5)*c.inflationAnnualPct,0,500), "social pressure");
                SetExtended(x,xu,130, Clamp((c.gdpGrowthAnnualPct+c.productivityGrowthAnnualPct)*.5,-50,50), "labor productivity outlook");
                SetExtended(x,xu,131, Clamp(capacityUtil,0,200), "%");
                SetExtended(x,xu,132, Clamp(inventoryMonths,0,120), "months");
                SetExtended(x,xu,133, Clamp(averageMargin*100,-100,100), "%");
                SetExtended(x,xu,134, Clamp(capacity/Math.Max(.001,gdp)*100,0,500), "capacity/GDP");
                SetExtended(x,xu,135, Clamp(totalIndustry/Math.Max(.001,capacity)*100,0,200), "%");
                SetExtended(x,xu,136, Clamp(investmentRate,0,100), "% GDP");
                SetExtended(x,xu,137, Clamp(tradePerGdp,0,500), "% GDP");
                SetExtended(x,xu,138, Clamp(externalExposure,0,250), "exposure index");
                SetExtended(x,xu,139, Clamp(financialStress,0,100), "stress index");
                SetExtended(x,xu,140, Clamp(100-financialStress,0,100), "resilience index");
                SetExtended(x,xu,141, energyPrice, "energy price index");
                SetExtended(x,xu,142, metalsPrice, "metals price index");
                SetExtended(x,xu,143, foodPrice, "food price index");
                SetExtended(x,xu,144, commoditySupply, "supply index");
                SetExtended(x,xu,145, commodityDemand, "demand index");
                SetExtended(x,xu,146, Clamp(commodityDemand-commoditySupply,-200,200), "supply gap");
                SetExtended(x,xu,147, Clamp(transitionPressure,-100,200), "transition cost pressure");
                SetExtended(x,xu,148, Clamp(energyPrice/Math.Max(1,commodityPrice)*100,0,500), "energy relative price");
                SetExtended(x,xu,149, Clamp(metalsPrice/Math.Max(1,commodityPrice)*100,0,500), "metals relative price");
                SetExtended(x,xu,150, Clamp(foodPrice/Math.Max(1,commodityPrice)*100,0,500), "food relative price");
                SetExtended(x,xu,151, Clamp(externalExposure,0,250), "external exposure index");
                SetExtended(x,xu,152, Clamp(capitalFlow,0,500), "capital flow index");
                SetExtended(x,xu,153, Clamp(c.exchangeRateIndex,1,10000), "FX index");
                SetExtended(x,xu,154, Clamp(Math.Abs(c.exchangeRateIndex-100),0,10000), "FX deviation");
                SetExtended(x,xu,155, Clamp(debtRatio,0,1000), "% GDP");
                SetExtended(x,xu,156, Clamp(bondYield-c.policyRateAnnualPct,-50,50), "term spread pp");
                SetExtended(x,xu,157, Clamp(creditSpread,0,100), "credit spread pp");
                SetExtended(x,xu,158, Clamp(financialStress,0,100), "financial stress");
                SetExtended(x,xu,159, Clamp(defaultRate,0,100), "%");
                SetExtended(x,xu,160, Clamp(fiscalSpace,-100,100), "fiscal space proxy");
                SetExtended(x,xu,161, Clamp(creditGrowth,-100,200), "%");
                SetExtended(x,xu,162, Clamp(equity,0,1000000), "equity index");
                SetExtended(x,xu,163, Clamp(bondYield,-20,100), "%");
                SetExtended(x,xu,164, Clamp(realRate,-50,100), "%");
                SetExtended(x,xu,165, Clamp(c.riskPremiumAnnualPct,0,100), "%");
                SetExtended(x,xu,166, Clamp(financialStress + Math.Max(0,debtRatio-60)*.1,0,100), "systemic risk");
                SetExtended(x,xu,167, Clamp(tax/nominal*100,0,100), "% GDP");
                SetExtended(x,xu,168, Clamp(spending/nominal*100,0,200), "% GDP");
                SetExtended(x,xu,169, Clamp(fiscalRatio,-100,100), "% GDP");
                SetExtended(x,xu,170, Clamp(fiscalSpace,-100,100), "fiscal space proxy");
                SetExtended(x,xu,171, Clamp(c.policyRateAnnualPct, -20,100), "%");
                SetExtended(x,xu,172, Clamp(policyGap,-50,50), "pp vs target");
                SetExtended(x,xu,173, Clamp(realRate,-50,100), "%");
                SetExtended(x,xu,174, Clamp(c.inflationAnnualPct, -50,200), "%");
                SetExtended(x,xu,175, Clamp(c.gdpGrowthAnnualPct,-100,200), "% ann.");
                SetExtended(x,xu,176, Clamp(confidence,0,300), "confidence index");
                SetExtended(x,xu,177, Clamp(agent==null?1:agent.householdConsumptionBias,0,10), "behavior bias");
                SetExtended(x,xu,178, Clamp(agent==null?1:agent.firmInvestmentBias,0,10), "behavior bias");
                SetExtended(x,xu,179, Clamp(agent==null?1:agent.policyResponseBias,0,10), "policy bias");
                SetExtended(x,xu,180, Clamp(forecastRisk,0,100), "forecast risk");
                SetExtended(x,xu,181, Clamp(Math.Abs(AccountResidual(c)),0,1000000), "accounting residual");
                SetExtended(x,xu,182, Clamp(Math.Abs(totalIndustry-gdp),0,1000000), "industry-GDP residual");
                SetExtended(x,xu,183, Clamp(Math.Abs(tradeValue),0,1000000), "trade value");
                SetExtended(x,xu,184, Clamp(Math.Abs(commodityGap),0,1000), "commodity imbalance");
                SetExtended(x,xu,185, Clamp(Math.Abs(debt-nominal*.65)/nominal*100,0,1000), "debt deviation proxy");
                SetExtended(x,xu,186, Clamp(Math.Abs(capacityUtil-80),0,200), "capacity cycle deviation");
                SetExtended(x,xu,187, Clamp(Math.Abs(c.inflationAnnualPct-2),0,200), "inflation target deviation");
                SetExtended(x,xu,188, Clamp(Math.Abs(c.gdpGrowthAnnualPct-2),0,300), "growth target deviation");
                SetExtended(x,xu,189, Clamp(Math.Abs(realRate-1),0,200), "real-rate target deviation");
                SetExtended(x,xu,190, Clamp(Math.Abs(c.unemploymentPct-5),0,200), "employment target deviation");
                SetExtended(x,xu,191, Clamp((c.gdpGrowthAnnualPct*.3)+(c.productivityGrowthAnnualPct*.2)-(c.inflationAnnualPct*.2),-100,100), "growth quality proxy");
                SetExtended(x,xu,192, Clamp((100-financialStress)*.35+fiscalSpace*.15+confidence*.25+(100-forecastRisk)*.25,0,100), "macro resilience");
                SetExtended(x,xu,193, Clamp(externalExposure*.25+financialStress*.35+Math.Max(0,commodityGap)*.2,0,100), "external shock vulnerability");
                SetExtended(x,xu,194, Clamp(forecastRisk*.5+Math.Abs(c.gdpGrowthAnnualPct)*.2+Math.Abs(c.inflationAnnualPct-2)*.3,0,100), "forecast uncertainty");
                SetExtended(x,xu,195, Clamp((capacityUtil-80)*.3+(c.gdpGrowthAnnualPct-2)*.2,-100,100), "cycle position proxy");
                SetExtended(x,xu,196, Clamp((c.productivityGrowthAnnualPct*.4)+(investmentRate*.03)+(laborTightness*.01),-100,100), "potential growth proxy");
                SetExtended(x,xu,197, Clamp((fiscalSpace*.4)+(100-financialStress)*.3+(100-forecastRisk)*.3,0,100), "policy room index");
                SetExtended(x,xu,198, Clamp((100-financialStress)*.4+(100-forecastRisk)*.3+confidence*.3,0,100), "stability index");
                SetExtended(x,xu,199, Clamp((c.gdpGrowthAnnualPct*.25)+(c.inflationAnnualPct*.15)-(financialStress*.1),-100,100), "scenario score");
                SetExtended(x,xu,200, Clamp(Math.Abs(AccountResidual(c))+Math.Abs(totalIndustry-gdp),0,1000000), "model residual");

                for (int id = 101; id <= 200; id++)
                {
                    double value = Finite(x[id-101]) ? x[id-101] : 0.0;
                    GESStageDefinition def = StageDefinitions[id-1];
                    output.Add(new GESStageMetric {
                        countryId = c.countryId, stageId = id, domain = domains[(id-1)/10],
                        name = def.name, unit = xu[id-101] ?? "index", value = value,
                        periodYear = world.year, periodMonth = world.month
                    });
                }
            }
            return output.ToArray();
        }

        private static void Set(double[] values, string[] units, int id, double value, string unit)
        { values[id-1] = value; units[id-1] = unit; }

        // Extended metrics use a local 0-99 array while retaining global stage IDs 101-200.
        private static void SetExtended(double[] values, string[] units, int stageId, double value, string unit)
        {
            int index = stageId - 101;
            if (index < 0 || index >= values.Length) return;
            values[index] = value;
            units[index] = unit;
        }
        private static double AccountResidual(CountryState c)
        { return c.realGdpBillion - (c.consumptionBillion+c.investmentBillion+c.governmentSpendingBillion+c.netExportsBillion); }
        private static IndustryAccount[] FilterIndustries(IntegratedWorld s, string id)
        {
            if(s==null || s.industries==null) return new IndustryAccount[0];
            var a=new List<IndustryAccount>(); foreach(var x in s.industries) if(x!=null && x.countryId==id) a.Add(x); return a.ToArray();
        }
        private static FinancialAccount FindFinance(IntegratedWorld s,string id)
        { if(s==null||s.finance==null)return null; foreach(var x in s.finance)if(x!=null&&x.countryId==id)return x;return null; }
        private static GovernmentAccount FindGovernment(IntegratedWorld s,string id)
        { if(s==null||s.government==null)return null; foreach(var x in s.government)if(x!=null&&x.countryId==id)return x;return null; }
        private static DecisionAgent FindAgent(IntegratedWorld s,string id)
        { if(s==null||s.agents==null)return null; foreach(var x in s.agents)if(x!=null&&x.countryId==id)return x;return null; }
        private static double SumOutput(IndustryAccount[] a){double v=0;foreach(var x in a)v+=x.output;return v;}
        private static double SumCapacity(IndustryAccount[] a){double v=0;foreach(var x in a)v+=x.capacity;return v;}
        private static double SumInventory(IndustryAccount[] a){double v=0;foreach(var x in a)v+=x.inventory;return v;}
        private static double SumEmployment(IndustryAccount[] a){double v=0;foreach(var x in a)v+=x.employment;return v;}
        private static double SumInvestment(IndustryAccount[] a){double v=0;foreach(var x in a)v+=x.investment;return v;}
        private static double WeightedWage(IndustryAccount[] a){double n=0,d=0;foreach(var x in a){n+=x.wageIndex*x.employment;d+=x.employment;}return d<=0?0:n/d;}
        private static double AverageMargin(IndustryAccount[] a){if(a.Length==0)return 0;double v=0;foreach(var x in a)v+=x.operatingMargin;return v/a.Length;}
        private static double TradeValue(IntegratedWorld s,string id){if(s==null||s.trade==null)return 0;double v=0;foreach(var x in s.trade)if(x!=null&&(x.exporterId==id||x.importerId==id))v+=x.value;return v;}
        private static double AverageCommodityPrice(IntegratedWorld s){if(s==null||s.commodities==null||s.commodities.Length==0)return 100;double v=0;foreach(var x in s.commodities)v+=x.priceIndex;return v/s.commodities.Length;}
        private static double AverageCommoditySupply(IntegratedWorld s){if(s==null||s.commodities==null||s.commodities.Length==0)return 100;double v=0;foreach(var x in s.commodities)v+=x.supplyIndex;return v/s.commodities.Length;}
        private static double AverageCommodityDemand(IntegratedWorld s){if(s==null||s.commodities==null||s.commodities.Length==0)return 100;double v=0;foreach(var x in s.commodities)v+=x.demandIndex;return v/s.commodities.Length;}
        private static double CommodityPrice(IntegratedWorld s,string id){if(s==null||s.commodities==null)return 100;foreach(var x in s.commodities)if(x!=null&&x.commodityId==id)return x.priceIndex;return 100;}
        private static bool Finite(double v){return !double.IsNaN(v)&&!double.IsInfinity(v);}
        private static double Clamp(double v,double lo,double hi){return Math.Max(lo,Math.Min(hi,v));}
    }
}
