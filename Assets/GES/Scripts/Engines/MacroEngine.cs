using System;
using System.Collections.Generic;
using GES.Core;
using GES.Data;
using GES.Integrated;

namespace GES.Engines
{
    /// <summary>
    /// Transparent monthly prototype. It is not calibrated and must not be treated as a forecast model.
    /// </summary>
    public sealed class MacroEngine
    {
        private readonly SimulationParameters p;
        public MacroEngine(SimulationParameters parameters)
        {
            p = parameters ?? throw new ArgumentNullException(nameof(parameters));
            if (p.MonthlyConvergence <= 0 || p.MonthlyConvergence > 1)
                throw new ArgumentOutOfRangeException("MonthlyConvergence", "Must be in (0,1].");
            if (p.MaximumMonthlyRealGdpGrowthPct <= 0 || p.MaximumMonthlyRealGdpGrowthPct > 3 ||
                p.MaximumMonthlyConsumptionGrowthPct <= 0 || p.MaximumMonthlyConsumptionGrowthPct > 3 ||
                p.MaximumMonthlyInvestmentGrowthPct <= 0 || p.MaximumMonthlyInvestmentGrowthPct > 5)
                throw new ArgumentOutOfRangeException("Monthly growth limits", "Monthly growth limits are outside safe prototype bounds.");
        }

        public WorldState CalculateNextMonth(WorldState current)
        {
            return CalculateNextMonth(current, null);
        }

        public WorldState CalculateNextMonth(WorldState current, CountryMonthlyImpulse[] impulses)
        {
            Validate(current);
            var next = Clone(current);
            next.monthsElapsed++;
            AdvanceCalendar(next);

            // Calculate each country from the same prior-month state; no country is updated in-place as an input.
            foreach (var c in next.countries)
            {
                CountryState old = Find(current, c.countryId);
                CountryMonthlyImpulse impulse = FindImpulse(impulses, c.countryId);
                double oldGdp = old.realGdpBillion;
                double confidenceGap = (old.confidenceIndex - 100.0) / 100.0;

                double annualTrend = Clamp(old.productivityGrowthAnnualPct, -2.0, 8.0);
                double monthlyTrend = Math.Pow(1.0 + annualTrend / 100.0, 1.0 / 12.0) - 1.0;

                double realRateGap = old.policyRateAnnualPct - old.inflationAnnualPct - p.NeutralRealRateAnnualPct;
                // Convert the annual productivity trend to a monthly rate. Consumption and
                // investment responses are monthly changes, with conservative prototype limits.
                double investmentGrowth = Clamp(monthlyTrend - p.InvestmentRateSensitivity * realRateGap + 0.001 * confidenceGap +
                    (impulse == null ? 0.0 : impulse.investmentGrowthAdjustment),
                    -p.MaximumMonthlyInvestmentGrowthPct / 100.0, p.MaximumMonthlyInvestmentGrowthPct / 100.0);
                double consumptionGrowth = Clamp(monthlyTrend + p.ConsumptionConfidenceSensitivity * confidenceGap +
                    (impulse == null ? 0.0 : impulse.consumptionGrowthAdjustment),
                    -p.MaximumMonthlyConsumptionGrowthPct / 100.0, p.MaximumMonthlyConsumptionGrowthPct / 100.0);

                double proposedConsumption = Math.Max(0.0, old.consumptionBillion * (1.0 + consumptionGrowth));
                double proposedInvestment = Math.Max(0.0, old.investmentBillion * (1.0 + investmentGrowth));
                c.governmentSpendingBillion = old.governmentSpendingBillion;
                c.netExportsBillion = old.netExportsBillion; // Trade/NX is held constant until a sourced trade model is added.

                // Keep the expenditure identity while preventing component-level assumptions from
                // producing implausible one-month GDP jumps. Scale only the monthly C/I changes;
                // never overwrite GDP with a separate smoothed value or create an accounting residual.
                double fixedDemand = c.governmentSpendingBillion + c.netExportsBillion;
                double proposedGdp = proposedConsumption + proposedInvestment + fixedDemand;
                double maxGrowth = p.MaximumMonthlyRealGdpGrowthPct / 100.0;
                double minAllowedGdp = old.realGdpBillion * (1.0 - maxGrowth);
                double maxAllowedGdp = old.realGdpBillion * (1.0 + maxGrowth);
                if (proposedGdp > maxAllowedGdp || proposedGdp < minAllowedGdp)
                {
                    // Re-scale adjustable domestic-demand components against fixed G+NX.
                    // This also handles legacy saves with small starting-account mismatches.
                    double boundedGdp = Clamp(proposedGdp, minAllowedGdp, maxAllowedGdp);
                    double availableDomesticDemand = boundedGdp - fixedDemand;
                    double proposedDomesticDemand = proposedConsumption + proposedInvestment;
                    if (availableDomesticDemand < 0.0 || proposedDomesticDemand <= 1e-12)
                        throw new InvalidOperationException("GDP growth guardrail cannot reconcile C+I with fixed G+NX for " + c.countryId + ". Check saved expenditure accounts.");
                    double adjustment = availableDomesticDemand / proposedDomesticDemand;
                    proposedConsumption *= adjustment;
                    proposedInvestment *= adjustment;
                }
                c.consumptionBillion = proposedConsumption;
                c.investmentBillion = proposedInvestment;

                // Expenditure-side national accounting identity (constant base-year USD):
                // Y = C + I + G + NX. GDP is derived only from its components.
                double expenditureGdp = c.consumptionBillion + c.investmentBillion +
                                        c.governmentSpendingBillion + c.netExportsBillion;
                if (double.IsNaN(expenditureGdp) || double.IsInfinity(expenditureGdp) || expenditureGdp <= 0.001)
                    throw new InvalidOperationException("Invalid expenditure-side GDP: " + c.countryId);
                double potentialGdp = oldGdp * (1.0 + monthlyTrend);
                double targetRealGdp = expenditureGdp;
                double outputGapPct = Clamp((targetRealGdp / Math.Max(0.001, potentialGdp) - 1.0) * 100.0, -8.0, 8.0);
                c.realGdpBillion = targetRealGdp;
                double monthlyRealGrowth = c.realGdpBillion / oldGdp - 1.0;
                if (Math.Abs(monthlyRealGrowth) > maxGrowth + 1e-8)
                    throw new InvalidOperationException("Monthly GDP growth guardrail failed for " + c.countryId);
                c.gdpGrowthAnnualPct = (Math.Pow(Math.Max(0.0001, 1.0 + monthlyRealGrowth), 12.0) - 1.0) * 100.0;

                double inflationTargetAdjustment = (1.0 - p.InflationPersistence) *
                                                   (p.InflationTargetAnnualPct - old.inflationAnnualPct);
                double demandInflation = p.DemandInflationCoefficient * outputGapPct;
                double costPushInflation = impulse == null ? 0.0 : impulse.costPushInflationAnnualPct;
                c.inflationAnnualPct = Clamp(old.inflationAnnualPct + inflationTargetAdjustment + demandInflation + costPushInflation, -2.0, 50.0);

                double desiredRate = p.NeutralRealRateAnnualPct + p.InflationTargetAnnualPct +
                    p.TaylorInflationResponse * (c.inflationAnnualPct - p.InflationTargetAnnualPct) +
                    p.TaylorOutputGapResponse * outputGapPct;
                c.policyRateAnnualPct = Clamp(old.policyRateAnnualPct + p.MonthlyConvergence *
                    (desiredRate - old.policyRateAnnualPct), p.MinimumPolicyRateAnnualPct, p.MaximumPolicyRateAnnualPct);

                double fxMonthlyPct = CalculateFxChange(old);
                c.exchangeRateIndex = Math.Max(20.0, old.exchangeRateIndex * (1.0 + fxMonthlyPct / 100.0));
                c.unemploymentPct = Clamp(old.unemploymentPct - p.GrowthToEmploymentCoefficient *
                    (monthlyRealGrowth * 100.0), 1.0, 35.0);
                c.productivityIndex = old.productivityIndex * (1.0 + monthlyTrend);
                c.confidenceIndex = Clamp(old.confidenceIndex + p.ConfidenceMeanReversion *
                    (100.0 - old.confidenceIndex), 50.0, 150.0);

                // Deflator compounds monthly from the annual inflation rate; nominal GDP = real GDP * deflator / 100.
                double monthlyPriceChange = Math.Pow(Math.Max(0.01, 1.0 + c.inflationAnnualPct / 100.0), 1.0 / 12.0) - 1.0;
                c.gdpDeflatorIndex = old.gdpDeflatorIndex * (1.0 + monthlyPriceChange);
                c.nominalGdpBillion = c.realGdpBillion * c.gdpDeflatorIndex / 100.0;
            }

            Validate(next);
            ValidateExpenditureTotal(next);
            return next;
        }

        public static void Validate(WorldState state)
        {
            if (state == null || state.countries == null || state.countries.Length == 0)
                throw new InvalidOperationException("World state has no countries.");
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in state.countries)
            {
                if (c == null || string.IsNullOrWhiteSpace(c.countryId) || !ids.Add(c.countryId))
                    throw new InvalidOperationException("Invalid or duplicate country state.");
                CheckFinite(c.realGdpBillion, "real GDP", c.countryId);
                CheckFinite(c.nominalGdpBillion, "nominal GDP", c.countryId);
                CheckFinite(c.gdpDeflatorIndex, "GDP deflator", c.countryId);
                CheckFinite(c.inflationAnnualPct, "inflation", c.countryId);
                CheckFinite(c.policyRateAnnualPct, "policy rate", c.countryId);
                CheckFinite(c.unemploymentPct, "unemployment", c.countryId);
                CheckFinite(c.exchangeRateIndex, "exchange rate index", c.countryId);
                CheckFinite(c.consumptionBillion, "consumption", c.countryId);
                CheckFinite(c.investmentBillion, "investment", c.countryId);
                CheckFinite(c.governmentSpendingBillion, "government spending", c.countryId);
                CheckFinite(c.netExportsBillion, "net exports", c.countryId);
                CheckFinite(c.productivityGrowthAnnualPct, "productivity growth", c.countryId);
                if (c.realGdpBillion <= 0 || c.nominalGdpBillion <= 0 || c.gdpDeflatorIndex <= 0 ||
                    c.inflationAnnualPct < -2 || c.inflationAnnualPct > 50 ||
                    c.policyRateAnnualPct < 0 || c.policyRateAnnualPct > 25 ||
                    c.unemploymentPct < 0 || c.unemploymentPct > 50 || c.exchangeRateIndex <= 0)
                    throw new InvalidOperationException("Economic state out of bounds: " + c.countryId);
            }
        }

        public static void ValidateExpenditureTotal(WorldState state)
        {
            foreach (var c in state.countries)
            {
                double sum = c.consumptionBillion + c.investmentBillion + c.governmentSpendingBillion + c.netExportsBillion;
                if (double.IsNaN(sum) || double.IsInfinity(sum) || sum <= 0)
                    throw new InvalidOperationException("Invalid expenditure total: " + c.countryId);
                double scale = Math.Max(1.0, Math.Abs(c.realGdpBillion));
                if (Math.Abs(sum - c.realGdpBillion) / scale > 1e-9)
                    throw new InvalidOperationException("GDP accounting identity failed (Y != C+I+G+NX): " + c.countryId);
            }
        }

        private double CalculateFxChange(CountryState c)
        {
            double rateSupport = (c.policyRateAnnualPct - 3.0) * p.ExchangeRateInterestSensitivity;
            double tradeSupport = (c.netExportsBillion / Math.Max(1.0, c.realGdpBillion)) *
                                  100.0 * p.ExchangeRateTradeSensitivity;
            double riskDrag = c.riskPremiumAnnualPct * 0.01;
            return Clamp(rateSupport + tradeSupport - riskDrag, -p.MaximumMonthlyFXChangePct, p.MaximumMonthlyFXChangePct);
        }

        private static CountryState Find(WorldState state, string id)
        {
            foreach (var c in state.countries) if (c.countryId == id) return c;
            throw new InvalidOperationException("Country missing: " + id);
        }

        private static CountryMonthlyImpulse FindImpulse(CountryMonthlyImpulse[] impulses, string countryId)
        {
            if (impulses == null) return null;
            foreach (CountryMonthlyImpulse impulse in impulses)
                if (impulse != null && impulse.countryId == countryId) return impulse;
            return null;
        }

        private static WorldState Clone(WorldState s)
        {
            var copy = new CountryState[s.countries.Length];
            for (int i = 0; i < copy.Length; i++)
            {
                var c = s.countries[i];
                copy[i] = new CountryState
                {
                    countryId = c.countryId, countryName = c.countryName, currency = c.currency,
                    year = c.year, month = c.month, realGdpBillion = c.realGdpBillion,
                    nominalGdpBillion = c.nominalGdpBillion, gdpDeflatorIndex = c.gdpDeflatorIndex,
                    gdpGrowthAnnualPct = c.gdpGrowthAnnualPct, inflationAnnualPct = c.inflationAnnualPct,
                    policyRateAnnualPct = c.policyRateAnnualPct, unemploymentPct = c.unemploymentPct,
                    exchangeRateIndex = c.exchangeRateIndex, consumptionBillion = c.consumptionBillion,
                    investmentBillion = c.investmentBillion, governmentSpendingBillion = c.governmentSpendingBillion,
                    netExportsBillion = c.netExportsBillion, productivityIndex = c.productivityIndex,
                    productivityGrowthAnnualPct = c.productivityGrowthAnnualPct,
                    confidenceIndex = c.confidenceIndex, riskPremiumAnnualPct = c.riskPremiumAnnualPct
                };
            }
            return new WorldState { baseYear = s.baseYear, year = s.year, month = s.month,
                monthsElapsed = s.monthsElapsed, countries = copy };
        }

        private static void AdvanceCalendar(WorldState s)
        {
            s.month++;
            if (s.month > 12) { s.month = 1; s.year++; }
            foreach (var c in s.countries) { c.year = s.year; c.month = s.month; }
        }

        private static void CheckFinite(double v, string label, string id)
        {
            if (double.IsNaN(v) || double.IsInfinity(v))
                throw new InvalidOperationException("Non-finite " + label + ": " + id);
        }

        private static double Clamp(double v, double min, double max) { return Math.Max(min, Math.Min(max, v)); }
    }
}

