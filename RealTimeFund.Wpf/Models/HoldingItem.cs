namespace RealTimeFund.Wpf.Models
{
    public sealed class HoldingItem
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string Weight { get; set; } = string.Empty;
        public double? Change { get; set; }

        public string ChangeDisplay => Change.HasValue ? $"{Change.Value:+0.00;-0.00;0.00}%" : "--";
    }
}
