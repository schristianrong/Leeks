using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using RealTimeFund.Wpf.Models;

namespace RealTimeFund.Wpf.Services
{
    public interface IFundDataService
    {
        Task<IReadOnlyList<FundSearchResult>> SearchFundsAsync(string keyword, CancellationToken cancellationToken = default);
        Task<FundQuote> FetchFundDataAsync(string code, bool includeHoldings = true, CancellationToken cancellationToken = default);
        Task<FundQuote?> TryFetchFundDataAsync(string code, bool includeHoldings = true, CancellationToken cancellationToken = default);
        Task<IReadOnlyList<FundHistoryPoint>> FetchFundHistoryAsync(string code, string range = "1m", CancellationToken cancellationToken = default);
        Task<IReadOnlyList<MarketIndexQuote>> FetchMarketIndicesAsync(CancellationToken cancellationToken = default);
    }
}
