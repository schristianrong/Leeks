using System.Globalization;

namespace RealTimeFund.Wpf.Models
{
    public sealed class MarketIndexQuote
    {
        public string Name { get; set; } = string.Empty;
        public string Code { get; set; } = string.Empty;
        public double Price { get; set; }
        public double Change { get; set; }
        public double ChangePercent { get; set; }

        public string PriceDisplay => Price.ToString("0.00", CultureInfo.InvariantCulture);
        public string ChangePercentDisplay => $"{ChangePercent:+0.00;-0.00;0.00}%";
    }
}
