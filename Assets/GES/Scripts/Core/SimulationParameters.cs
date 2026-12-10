namespace GES.Core
{
    // Prototype parameters. These are transparent placeholders, not econometrically estimated coefficients.
    public sealed class SimulationParameters
    {
        public double MonthlyConvergence = 0.08;
        public double InflationPersistence = 0.85;
        public double DemandInflationCoefficient = 0.08;
        public double TaylorInflationResponse = 0.50;
        public double TaylorOutputGapResponse = 0.25;
        public double NeutralRealRateAnnualPct = 1.50;
        public double InflationTargetAnnualPct = 2.00;
        public double MinimumPolicyRateAnnualPct = 0.00;
        public double MaximumPolicyRateAnnualPct = 25.00;
        public double GrowthToEmploymentCoefficient = 0.18;
        public double InvestmentRateSensitivity = 0.0025;
        public double ConsumptionConfidenceSensitivity = 0.0015;
        public double ExchangeRateInterestSensitivity = 0.015;
        public double ExchangeRateTradeSensitivity = 0.010;
        public double MaximumMonthlyFXChangePct = 3.0;
        public double ConfidenceMeanReversion = 0.02;

        // Prototype volatility guardrails. These are numerical stability limits, not calibrated forecasts.
        // GDP is capped at +/-0.60% per month (about +/-7.44% annualized at the upper bound).
        public double MaximumMonthlyRealGdpGrowthPct = 0.60;
        public double MaximumMonthlyConsumptionGrowthPct = 0.50;
        public double MaximumMonthlyInvestmentGrowthPct = 1.00;
    }
}
