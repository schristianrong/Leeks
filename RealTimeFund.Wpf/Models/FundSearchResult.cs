namespace RealTimeFund.Wpf.Models
{
    public sealed class FundSearchResult
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string ShortName { get; set; } = string.Empty;

        public string DisplayText
        {
            get
            {
                var displayName = string.IsNullOrWhiteSpace(Name) ? ShortName : Name;
                return $"{Code} - {displayName}";
            }
        }
    }
}
