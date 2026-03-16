using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media;

namespace RealTimeFund.Wpf.Models
{
    public sealed class FundQuote
    {
        public string Code { get; set; } = string.Empty;
        public string Name { get; set; } = string.Empty;
        public string? Type { get; set; }
        public double? Dwjz { get; set; }
        public double? Gsz { get; set; }
        public double? Gszzl { get; set; }
        public double? Zzl { get; set; }
        public string? Jzrq { get; set; }
        public string? Gztime { get; set; }
        public bool NoValuation { get; set; }
        public string? HoldingsReportDate { get; set; }
        public bool HoldingsIsLastQuarter { get; set; }
        public List<HoldingItem> Holdings { get; set; } = new List<HoldingItem>();

        public string DwjzDisplay => Dwjz.HasValue ? Dwjz.Value.ToString("0.0000", CultureInfo.InvariantCulture) : "--";
        public string GszDisplay => Gsz.HasValue ? Gsz.Value.ToString("0.0000", CultureInfo.InvariantCulture) : "--";
        public string GszzlDisplay => Gszzl.HasValue ? $"{Gszzl.Value:+0.00;-0.00;0.00}%" : "--";
        public string ZzlDisplay => Zzl.HasValue ? $"{Zzl.Value:+0.00;-0.00;0.00}%" : "--";
        public Brush GszzlColor => Gszzl.GetValueOrDefault() > 0 ? Brushes.Red : Brushes.Green;
        public Brush ZzlColor => Zzl.GetValueOrDefault() > 0 ? Brushes.Red : Brushes.Green;
        public string HoldingsSummary => Holdings.Count == 0 ? "暂无" : string.Join(", ", Holdings.Take(3).Select(x => string.IsNullOrWhiteSpace(x.Name) ? x.Code : x.Name));
        public string LastUpdateDisplay => !string.IsNullOrWhiteSpace(Gztime) ? Gztime! : (Jzrq ?? "--");

        public FundQuote Clone()
        {
            return new FundQuote
            {
                Code = Code,
                Name = Name,
                Type = Type,
                Dwjz = Dwjz,
                Gsz = Gsz,
                Gszzl = Gszzl,
                Zzl = Zzl,
                Jzrq = Jzrq,
                Gztime = Gztime,
                NoValuation = NoValuation,
                HoldingsReportDate = HoldingsReportDate,
                HoldingsIsLastQuarter = HoldingsIsLastQuarter,
                Holdings = Holdings.Select(h => new HoldingItem
                {
                    Code = h.Code,
                    Name = h.Name,
                    Weight = h.Weight,
                    Change = h.Change
                }).ToList()
            };
        }
    }
}
