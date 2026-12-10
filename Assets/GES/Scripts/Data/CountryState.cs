using System;

namespace GES.Data
{
    [Serializable]
    public sealed class CountryState
    {
        public string countryId;
        public string countryName;
        public string currency;
        public int year;
        public int month;

        // GDP and expenditure values: constant base-year USD, billions.
        public double realGdpBillion;
        public double nominalGdpBillion;
        public double gdpDeflatorIndex;
        // Annualized pace implied by the latest monthly real-GDP change; not a trailing-12-month rate.
        public double gdpGrowthAnnualPct;
        // Rates are annual percentages; exchangeRateIndex is a relative index with base=100.
        public double inflationAnnualPct;
        public double policyRateAnnualPct;
        public double unemploymentPct;
        public double exchangeRateIndex;
        public double consumptionBillion;
        public double investmentBillion;
        public double governmentSpendingBillion;
        public double netExportsBillion;
        public double productivityIndex;
        public double productivityGrowthAnnualPct;
        public double confidenceIndex;
        public double riskPremiumAnnualPct;
    }

    [Serializable]
    public sealed class WorldState
    {
        public int baseYear;
        public int year;
        public int month;
        public int monthsElapsed;
        public CountryState[] countries;
    }
}
