using System;

namespace GES.Data
{
    [Serializable]
    public sealed class CountryDefinition
    {
        public string id;
        public string name;
        public string currency;
        public double gdpBillionUsd;
        public double inflationAnnualPct;
        public double policyRateAnnualPct;
        public double unemploymentPct;
        public double populationMillion;
        public double consumptionShare;
        public double investmentShare;
        public double governmentShare;
        public double netExportsShare;
        public double productivityGrowthAnnualPct;
        public double riskPremiumAnnualPct;
    }

    [Serializable]
    public sealed class CountryDefinitions
    {
        public int baseYear;
        public string currencyUnit;
        public CountryDefinition[] countries;
    }
}
