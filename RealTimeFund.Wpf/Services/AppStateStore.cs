using System;
using System.IO;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using RealTimeFund.Wpf.Models;

namespace RealTimeFund.Wpf.Services
{
    public sealed class AppStateStore : IAppStateStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            WriteIndented = true
        };

        private readonly string _stateFilePath;

        public AppStateStore(string? stateFilePath = null)
        {
            _stateFilePath = stateFilePath ?? BuildDefaultPath();
        }

        public async Task<AppState> LoadAsync(CancellationToken cancellationToken = default)
        {
            if (!File.Exists(_stateFilePath))
            {
                return new AppState();
            }

            await using var stream = File.OpenRead(_stateFilePath);
            var state = await JsonSerializer.DeserializeAsync<AppState>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);
            return state ?? new AppState();
        }

        public async Task SaveAsync(AppState state, CancellationToken cancellationToken = default)
        {
            if (state == null)
            {
                throw new ArgumentNullException(nameof(state));
            }

            var directory = Path.GetDirectoryName(_stateFilePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            await using var stream = File.Create(_stateFilePath);
            await JsonSerializer.SerializeAsync(stream, state, JsonOptions, cancellationToken).ConfigureAwait(false);
        }

        private static string BuildDefaultPath()
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(appData, "RealTimeFund.Wpf", "state.json");
        }
    }
}
