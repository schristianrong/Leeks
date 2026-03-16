using System.Collections.Generic;

namespace RealTimeFund.Wpf.Models
{
    public sealed class AppState
    {
        public List<string> FundCodes { get; set; } = new List<string>();
        public int RefreshSeconds { get; set; } = 60;
    }
}
