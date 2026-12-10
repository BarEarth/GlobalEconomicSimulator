using System;
using System.Collections.Generic;
using GES.Data;
using GES.Engines;

namespace GES.Core
{
    public static class WorldStateFactory
    {
        public static WorldState Create(CountryDefinitions definitions)
        {
            if (definitions == null || definitions.countries == null || definitions.countries.Length == 0)
                throw new ArgumentException("Country definitions are empty.");
            if (definitions.baseYear < 1900 || definitions.baseYear > 2200)
                throw new ArgumentException("Invalid base year.");

            var states = new List<CountryState>();
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var d in definitions.countries)
            {
                if (d == null || string.IsNullOrWhiteSpace(d.id) || string.IsNullOrWhiteSpace(d.name))
                    throw new ArgumentException("A country definition is missing its ID or name.");
                if (!ids.Add(d.id)) throw new ArgumentException("Duplicate country ID: " + d.id);
                CheckFinitePositive(d.gdpBillionUsd, "GDP", d.id);
                CheckRange(d.inflationAnnualPct, -2, 50, "inflation", d.id);
                CheckRange(d.policyRateAnnualPct, 0, 25, "policy rate", d.id);
                CheckRange(d.unemploymentPct, 0, 50, "unemployment", d.id);
                CheckRange(d.productivityGrowthAnnualPct, -2, 8, "productivity growth", d.id);
                CheckRange(d.riskPremiumAnnualPct, 0, 20, "risk premium", d.id);

                // Keep NX as supplied and scale C/I/G proportionally so C+I+G+NX equals GDP.
                double domesticShare = d.consumptionShare + d.investmentShare + d.governmentShare;
                double requiredDomesticShare = 1.0 - d.netExportsShare;
                if (d.consumptionShare < 0 || d.investmentShare < 0 || d.governmentShare < 0 ||
                    requiredDomesticShare <= 0 || domesticShare <= 0 || Math.Abs(d.netExportsShare) > 0.5)
                    throw new ArgumentException("Invalid expenditure shares for " + d.id);
                double scale = requiredDomesticShare / domesticShare;
                double gdp = d.gdpBillionUsd;

                states.Add(new CountryState
                {
                    countryId = d.id, countryName = d.name, currency = d.currency,
                    year = definitions.baseYear, month = 1,
                    realGdpBillion = gdp, nominalGdpBillion = gdp, gdpDeflatorIndex = 100.0,
                    gdpGrowthAnnualPct = 0.0, inflationAnnualPct = d.inflationAnnualPct,
                    policyRateAnnualPct = d.policyRateAnnualPct, unemploymentPct = d.unemploymentPct,
                    exchangeRateIndex = 100.0,
                    consumptionBillion = gdp * d.consumptionShare * scale,
                    investmentBillion = gdp * d.investmentShare * scale,
                    governmentSpendingBillion = gdp * d.governmentShare * scale,
                    netExportsBillion = gdp * d.netExportsShare,
                    productivityIndex = 100.0, productivityGrowthAnnualPct = d.productivityGrowthAnnualPct, confidenceIndex = 100.0,
                    riskPremiumAnnualPct = Math.Max(0.0, d.riskPremiumAnnualPct)
                });
            }

            var world = new WorldState
            {
                baseYear = definitions.baseYear, year = definitions.baseYear,
                month = 1, monthsElapsed = 0, countries = states.ToArray()
            };
            MacroEngine.Validate(world);
            return world;
        }

        private static void CheckFinitePositive(double value, string label, string id)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value <= 0)
                throw new ArgumentException("Invalid " + label + " for " + id);
        }

        private static void CheckRange(double value, double min, double max, string label, string id)
        {
            if (double.IsNaN(value) || double.IsInfinity(value) || value < min || value > max)
                throw new ArgumentException("Invalid " + label + " for " + id);
        }
    }
}
