using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;
using RealTimeFund.Wpf.Commands;
using RealTimeFund.Wpf.Models;
using RealTimeFund.Wpf.Services;

namespace RealTimeFund.Wpf.ViewModels
{
    public sealed class MainViewModel : ObservableObject, IDisposable
    {
        private static readonly Regex FundCodeRegex = new Regex(@"^\d{6}$", RegexOptions.Compiled);

        private readonly IFundDataService _fundDataService;
        private readonly IAppStateStore _stateStore;
        private readonly DispatcherTimer _timer;
        private readonly SemaphoreSlim _refreshLock = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource _disposeCts = new CancellationTokenSource();

        private string _searchKeyword = string.Empty;
        private string _codeToAdd = string.Empty;
        private FundSearchResult? _selectedSearchResult;
        private FundQuote? _selectedFund;
        private string _statusMessage = "就绪";
        private string _refreshSecondsText = "60";
        private int _refreshSeconds = 60;
        private string _selectedHistoryRange = "1m";
        private DateTime? _lastUpdatedUtc;
        private bool _isBusy;

        public MainViewModel()
            : this(new FundDataService(), new AppStateStore())
        {
        }

        public MainViewModel(IFundDataService fundDataService, IAppStateStore stateStore)
        {
            _fundDataService = fundDataService;
            _stateStore = stateStore;

            SearchCommand = new AsyncRelayCommand(SearchAsync);
            AddCodeCommand = new AsyncRelayCommand(AddByCodeAsync);
            AddSelectedSearchCommand = new AsyncRelayCommand(AddSelectedSearchAsync);
            RefreshAllCommand = new AsyncRelayCommand(RefreshAllAsync);
            RefreshIndicesCommand = new AsyncRelayCommand(RefreshIndicesAsync);
            LoadHistoryCommand = new AsyncRelayCommand(LoadHistoryAsync);
            ApplyRefreshIntervalCommand = new RelayCommand(_ => ApplyRefreshInterval());
            RemoveFundCommand = new RelayCommand(p => _ = RemoveFundAsync(p as FundQuote));

            _timer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromSeconds(_refreshSeconds)
            };
            _timer.Tick += OnTimerTick;

            _ = InitializeAsync();
        }

        public ObservableCollection<FundQuote> Funds { get; } = new ObservableCollection<FundQuote>();
        public ObservableCollection<FundSearchResult> SearchResults { get; } = new ObservableCollection<FundSearchResult>();
        public ObservableCollection<MarketIndexQuote> MarketIndices { get; } = new ObservableCollection<MarketIndexQuote>();
        public ObservableCollection<FundHistoryPoint> SelectedFundHistory { get; } = new ObservableCollection<FundHistoryPoint>();
        public ObservableCollection<string> HistoryRanges { get; } = new ObservableCollection<string>(new[] { "1m", "3m", "6m", "1y", "3y", "all" });

        public ICommand SearchCommand { get; }
        public ICommand AddCodeCommand { get; }
        public ICommand AddSelectedSearchCommand { get; }
        public ICommand RefreshAllCommand { get; }
        public ICommand RefreshIndicesCommand { get; }
        public ICommand ApplyRefreshIntervalCommand { get; }
        public ICommand RemoveFundCommand { get; }
        public ICommand LoadHistoryCommand { get; }

        public string SearchKeyword
        {
            get => _searchKeyword;
            set => SetProperty(ref _searchKeyword, value);
        }

        public string CodeToAdd
        {
            get => _codeToAdd;
            set => SetProperty(ref _codeToAdd, value);
        }

        public FundSearchResult? SelectedSearchResult
        {
            get => _selectedSearchResult;
            set => SetProperty(ref _selectedSearchResult, value);
        }

        public FundQuote? SelectedFund
        {
            get => _selectedFund;
            set
            {
                if (SetProperty(ref _selectedFund, value))
                {
                    SelectedFundHistory.Clear();
                }
            }
        }

        public string StatusMessage
        {
            get => _statusMessage;
            private set => SetProperty(ref _statusMessage, value);
        }

        public string RefreshSecondsText
        {
            get => _refreshSecondsText;
            set => SetProperty(ref _refreshSecondsText, value);
        }

        public int RefreshSeconds
        {
            get => _refreshSeconds;
            private set
            {
                if (SetProperty(ref _refreshSeconds, value))
                {
                    _timer.Interval = TimeSpan.FromSeconds(_refreshSeconds);
                    OnPropertyChanged(nameof(RefreshStatusText));
                }
            }
        }

        public string SelectedHistoryRange
        {
            get => _selectedHistoryRange;
            set => SetProperty(ref _selectedHistoryRange, value);
        }

        public bool IsBusy
        {
            get => _isBusy;
            private set => SetProperty(ref _isBusy, value);
        }

        public string RefreshStatusText => $"自动刷新：{RefreshSeconds} 秒";

        public string LastUpdatedText =>
            _lastUpdatedUtc.HasValue
                ? $"最后更新时间（UTC）：{_lastUpdatedUtc.Value:yyyy-MM-dd HH:mm:ss}"
                : "最后更新时间：--";

        private async Task InitializeAsync()
        {
            try
            {
                IsBusy = true;
                StatusMessage = "正在加载本地配置...";
                var state = await _stateStore.LoadAsync(_disposeCts.Token).ConfigureAwait(true);

                var nextSeconds = NormalizeRefreshSeconds(state.RefreshSeconds);
                RefreshSeconds = nextSeconds;
                RefreshSecondsText = nextSeconds.ToString();

                foreach (var code in state.FundCodes.Where(x => FundCodeRegex.IsMatch(x)).Distinct())
                {
                    Funds.Add(new FundQuote
                    {
                        Code = code,
                        Name = "加载中..."
                    });
                }

                _timer.Start();
                await RefreshAllAsync().ConfigureAwait(true);
                await RefreshIndicesAsync().ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                StatusMessage = $"初始化失败：{ex.Message}";
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task SearchAsync()
        {
            try
            {
                IsBusy = true;
                StatusMessage = "正在搜索基金...";
                SearchResults.Clear();
                var list = await _fundDataService.SearchFundsAsync(SearchKeyword.Trim(), _disposeCts.Token).ConfigureAwait(true);
                foreach (var item in list.Take(80))
                {
                    SearchResults.Add(item);
                }

                StatusMessage = $"搜索完成：共 {SearchResults.Count} 条结果。";
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                StatusMessage = $"搜索失败：{ex.Message}";
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task AddByCodeAsync()
        {
            var input = (CodeToAdd ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(input))
            {
                StatusMessage = "请输入基金代码，多个代码请用英文逗号分隔。";
                return;
            }

            var parsedCodes = ParseBatchCodes(input);
            if (parsedCodes.Count == 0)
            {
                StatusMessage = "未识别到有效基金代码，请使用英文逗号分隔，例如 018490,021823,015897。";
                return;
            }

            var validCodes = parsedCodes.Where(x => FundCodeRegex.IsMatch(x)).Distinct().ToList();
            var invalidCodes = parsedCodes.Where(x => !FundCodeRegex.IsMatch(x)).Distinct().ToList();

            if (validCodes.Count == 0)
            {
                StatusMessage = $"输入格式不正确，无有效基金代码。无效项：{string.Join("、", invalidCodes)}";
                return;
            }

            try
            {
                IsBusy = true;
                StatusMessage = $"正在批量添加，共 {validCodes.Count} 只基金...";

                var addedCount = 0;
                var existedCount = 0;
                var failedCodes = new List<string>();

                foreach (var code in validCodes)
                {
                    if (Funds.Any(x => string.Equals(x.Code, code, StringComparison.Ordinal)))
                    {
                        existedCount++;
                        continue;
                    }

                    try
                    {
                        var quote = await _fundDataService.TryFetchFundDataAsync(code, true, _disposeCts.Token).ConfigureAwait(true);
                        if (quote == null)
                        {
                            failedCodes.Add(code);
                            continue;
                        }

                        Funds.Add(quote);
                        SelectedFund = quote;
                        addedCount++;
                    }
                    catch
                    {
                        failedCodes.Add(code);
                    }
                }

                if (addedCount > 0)
                {
                    await SaveStateAsync().ConfigureAwait(true);
                }

                CodeToAdd = string.Empty;

                var parts = new List<string>
                {
                    $"新增 {addedCount} 只",
                    $"已存在 {existedCount} 只"
                };

                if (invalidCodes.Count > 0)
                {
                    parts.Add($"格式无效 {invalidCodes.Count} 只");
                }

                if (failedCodes.Count > 0)
                {
                    parts.Add($"请求失败 {failedCodes.Count} 只");
                }

                StatusMessage = $"批量添加完成：{string.Join("，", parts)}。";
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task AddSelectedSearchAsync()
        {
            var code = SelectedSearchResult?.Code?.Trim() ?? string.Empty;
            await AddFundInternalAsync(code).ConfigureAwait(true);
        }

        private async Task AddFundInternalAsync(string code)
        {
            if (!FundCodeRegex.IsMatch(code))
            {
                StatusMessage = "基金代码必须是 6 位数字。";
                return;
            }

            if (Funds.Any(x => string.Equals(x.Code, code, StringComparison.Ordinal)))
            {
                StatusMessage = $"基金 {code} 已存在。";
                return;
            }

            try
            {
                IsBusy = true;
                StatusMessage = $"正在添加基金 {code}...";
                var quote = await _fundDataService.TryFetchFundDataAsync(code, true, _disposeCts.Token).ConfigureAwait(true);
                if (quote == null)
                {
                    StatusMessage = $"添加基金失败：未获取到 {code} 的可用数据。";
                    return;
                }

                Funds.Add(quote);
                SelectedFund = quote;
                CodeToAdd = string.Empty;
                await SaveStateAsync().ConfigureAwait(true);
                StatusMessage = $"基金 {code} 添加成功。";
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                StatusMessage = $"添加基金失败：{ex.Message}";
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task RefreshAllAsync()
        {
            var lockTaken = false;

            try
            {
                lockTaken = await _refreshLock.WaitAsync(0, _disposeCts.Token).ConfigureAwait(true);
                if (!lockTaken)
                {
                    return;
                }

                IsBusy = true;
                if (Funds.Count == 0)
                {
                    StatusMessage = "当前没有可刷新的基金。";
                    await RefreshIndicesAsync().ConfigureAwait(true);
                    return;
                }

                StatusMessage = "正在刷新基金数据...";
                var codes = Funds.Select(x => x.Code).Where(x => FundCodeRegex.IsMatch(x)).Distinct().ToList();
                var failedCount = 0;
                foreach (var code in codes)
                {
                    try
                    {
                        var includeHoldings = ShouldIncludeHoldingsForRefresh(code);
                        var quote = await _fundDataService.TryFetchFundDataAsync(code, includeHoldings, _disposeCts.Token).ConfigureAwait(true);
                        if (quote == null)
                        {
                            failedCount++;
                            continue;
                        }

                        UpsertFund(quote);
                    }
                    catch (Exception ex)
                    {
                        failedCount++;
                        StatusMessage = $"刷新基金 {code} 失败：{ex.Message}";
                    }
                }

                _lastUpdatedUtc = DateTime.UtcNow;
                OnPropertyChanged(nameof(LastUpdatedText));
                await SaveStateAsync().ConfigureAwait(true);
                await RefreshIndicesAsync().ConfigureAwait(true);
                StatusMessage = failedCount == 0 ? "刷新完成。" : $"刷新完成，失败 {failedCount} 只基金。";
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                IsBusy = false;
                if (lockTaken)
                {
                    _refreshLock.Release();
                }
            }
        }

        private async void OnTimerTick(object? sender, EventArgs e)
        {
            try
            {
                await RefreshAllAsync().ConfigureAwait(true);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                StatusMessage = $"自动刷新异常：{ex.Message}";
            }
        }

        private async Task RefreshIndicesAsync()
        {
            try
            {
                var indices = await _fundDataService.FetchMarketIndicesAsync(_disposeCts.Token).ConfigureAwait(true);
                ReplaceCollection(MarketIndices, indices);
            }
            catch
            {
            }
        }

        private async Task LoadHistoryAsync()
        {
            if (SelectedFund == null)
            {
                StatusMessage = "请先选择一只基金。";
                return;
            }

            try
            {
                IsBusy = true;
                StatusMessage = $"正在加载 {SelectedFund.Code} 的历史净值（{SelectedHistoryRange}）...";
                var history = await _fundDataService.FetchFundHistoryAsync(SelectedFund.Code, SelectedHistoryRange, _disposeCts.Token).ConfigureAwait(true);
                ReplaceCollection(SelectedFundHistory, history);
                StatusMessage = $"历史净值加载完成：共 {SelectedFundHistory.Count} 个点。";
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                StatusMessage = $"加载历史净值失败：{ex.Message}";
            }
            finally
            {
                IsBusy = false;
            }
        }

        private async Task RemoveFundAsync(FundQuote? fund)
        {
            if (fund == null)
            {
                return;
            }

            Funds.Remove(fund);
            if (SelectedFund == fund)
            {
                SelectedFund = null;
            }

            await SaveStateAsync().ConfigureAwait(true);
            StatusMessage = $"已删除基金 {fund.Code}。";
        }

        private void ApplyRefreshInterval()
        {
            if (!int.TryParse(RefreshSecondsText, out var seconds))
            {
                StatusMessage = "刷新间隔必须是数字。";
                return;
            }

            seconds = NormalizeRefreshSeconds(seconds);
            RefreshSeconds = seconds;
            RefreshSecondsText = seconds.ToString();
            _ = SaveStateAsync();
            StatusMessage = $"刷新间隔已应用：{seconds} 秒。";
        }

        private static int NormalizeRefreshSeconds(int seconds)
        {
            if (seconds < 5)
            {
                return 5;
            }

            if (seconds > 300)
            {
                return 300;
            }

            return seconds;
        }

        private static List<string> ParseBatchCodes(string input)
        {
            return (input ?? string.Empty)
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToList();
        }

        private async Task SaveStateAsync()
        {
            try
            {
                var state = new AppState
                {
                    FundCodes = Funds.Select(x => x.Code).Where(x => FundCodeRegex.IsMatch(x)).Distinct().ToList(),
                    RefreshSeconds = RefreshSeconds
                };
                await _stateStore.SaveAsync(state, _disposeCts.Token).ConfigureAwait(true);
            }
            catch
            {
            }
        }

        private void UpsertFund(FundQuote quote)
        {
            var existing = Funds.FirstOrDefault(x => string.Equals(x.Code, quote.Code, StringComparison.Ordinal));
            if (existing == null)
            {
                Funds.Add(quote);
                return;
            }

            var idx = Funds.IndexOf(existing);
            Funds[idx] = quote;
            if (SelectedFund != null && string.Equals(SelectedFund.Code, quote.Code, StringComparison.Ordinal))
            {
                SelectedFund = quote;
            }
        }

        private bool ShouldIncludeHoldingsForRefresh(string code)
        {
            var existing = Funds.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.Ordinal));
            if (existing == null)
            {
                return false;
            }

            if (SelectedFund != null && string.Equals(SelectedFund.Code, code, StringComparison.Ordinal))
            {
                return true;
            }

            return existing.Holdings.Count == 0;
        }

        private static void ReplaceCollection<T>(ObservableCollection<T> target, IEnumerable<T> source)
        {
            target.Clear();
            foreach (var item in source)
            {
                target.Add(item);
            }
        }

        public void Dispose()
        {
            _timer.Stop();
            _disposeCts.Cancel();
            _disposeCts.Dispose();
            _refreshLock.Dispose();
        }
    }
}
