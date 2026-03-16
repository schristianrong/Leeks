using System.Threading;
using System.Threading.Tasks;
using RealTimeFund.Wpf.Models;

namespace RealTimeFund.Wpf.Services
{
    public interface IAppStateStore
    {
        Task<AppState> LoadAsync(CancellationToken cancellationToken = default);
        Task SaveAsync(AppState state, CancellationToken cancellationToken = default);
    }
}
