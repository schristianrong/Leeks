using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using RealTimeFund.Wpf.Models;

namespace RealTimeFund.Wpf.Services
{
    public sealed class FundDataService : IFundDataService
    {
        private static readonly Regex JsonpRegex = new Regex(@"\(([\s\S]*)\)\s*;?\s*$", RegexOptions.Compiled);
        private static readonly Regex ContentRegex = new Regex(@"content\s*:\s*(?<quote>[""'])(?<value>(?:\\.|(?!\k<quote>)[\s\S])*)\k<quote>", RegexOptions.Compiled);
        private static readonly Regex RowRegex = new Regex(@"<tr[\s\S]*?<\/tr>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex CellRegex = new Regex(@"<td[^>]*>(?<value>[\s\S]*?)<\/td>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex HeaderCellRegex = new Regex(@"<th[^>]*>(?<value>[\s\S]*?)<\/th>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex TagRegex = new Regex(@"<[^>]+>", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex PercentRegex = new Regex(@"([-+]?\d+(?:\.\d+)?)\s*%", RegexOptions.Compiled);
        private static readonly Regex TencentVarRegex = new Regex(@"v_(?<key>[a-zA-Z0-9_]+)\s*=\s*""(?<value>[^""]*)"";?", RegexOptions.Compiled);
        private static readonly Regex TrendRegex = new Regex(@"Data_netWorthTrend\s*=\s*(?<arr>\[[\s\S]*?\]);", RegexOptions.Compiled);
        private static readonly Regex TrendPointRegex = new Regex(@"\{[^{}]*?x\s*:\s*(?<x>\d+)[^{}]*?y\s*:\s*(?<y>-?\d+(?:\.\d+)?)", RegexOptions.Compiled);
        private static readonly Regex ReportDateRegex = new Regex(@"(报告期|截止日期)[^0-9]{0,20}(?<date>\d{4}-\d{2}-\d{2})", RegexOptions.Compiled);
        private static readonly Regex DateRegex = new Regex(@"(?<date>\d{4}-\d{2}-\d{2})", RegexOptions.Compiled);
        private static readonly Regex FundCodeRegex = new Regex(@"^\d{6}$", RegexOptions.Compiled);
        private static readonly Regex HoldingCodeRegex = new Regex(@"^\d{5,6}$", RegexOptions.Compiled);

        private static readonly IReadOnlyList<MarketIndexMeta> IndexMetas = new[]
        {
            new MarketIndexMeta("sh000001", "v_sh000001", "SSE Composite"),
            new MarketIndexMeta("sh000300", "v_sh000300", "CSI 300"),
            new MarketIndexMeta("sz399001", "v_sz399001", "SZSE Component"),
            new MarketIndexMeta("sz399006", "v_sz399006", "ChiNext"),
            new MarketIndexMeta("sh000905", "v_sh000905", "CSI 500"),
            new MarketIndexMeta("sh000852", "v_sh000852", "CSI 1000"),
            new MarketIndexMeta("usIXIC", "v_usIXIC", "Nasdaq"),
            new MarketIndexMeta("usINX", "v_usINX", "S&P 500"),
            new MarketIndexMeta("usDJI", "v_usDJI", "Dow Jones"),
            new MarketIndexMeta("hkHSI", "v_hkHSI", "Hang Seng")
        };

        private readonly HttpClient _httpClient;

        public FundDataService(HttpClient? httpClient = null)
        {
            _httpClient = httpClient ?? CreateDefaultClient();
        }

        public async Task<IReadOnlyList<FundSearchResult>> SearchFundsAsync(string keyword, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(keyword))
            {
                return Array.Empty<FundSearchResult>();
            }

            var callback = $"SuggestData_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
            var url =
                $"http://fundsuggest.eastmoney.com/FundSearch/api/FundSearchAPI.ashx?m=1&key={Uri.EscapeDataString(keyword)}&callback={callback}&_={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";

            var raw = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return Array.Empty<FundSearchResult>();
            }

            var payload = ExtractJsonp(raw);
            if (string.IsNullOrWhiteSpace(payload))
            {
                return Array.Empty<FundSearchResult>();
            }

            try
            {
                using var doc = JsonDocument.Parse(payload);
                if (!doc.RootElement.TryGetProperty("Datas", out var datas) || datas.ValueKind != JsonValueKind.Array)
                {
                    return Array.Empty<FundSearchResult>();
                }

                var result = new List<FundSearchResult>();
                foreach (var item in datas.EnumerateArray())
                {
                    if (!IsFundCategory(item))
                    {
                        continue;
                    }

                    result.Add(new FundSearchResult
                    {
                        Code = GetString(item, "CODE"),
                        Name = GetString(item, "NAME"),
                        ShortName = GetString(item, "SHORTNAME")
                    });
                }

                return result;
            }
            catch (JsonException)
            {
                return Array.Empty<FundSearchResult>();
            }
        }

        public async Task<FundQuote> FetchFundDataAsync(string code, bool includeHoldings = true, CancellationToken cancellationToken = default)
        {
            var quote = await TryFetchFundDataAsync(code, includeHoldings, cancellationToken).ConfigureAwait(false);
            if (quote != null)
            {
                return quote;
            }

            var normalizedCode = (code ?? string.Empty).Trim();
            return new FundQuote
            {
                Code = normalizedCode,
                Name = string.IsNullOrWhiteSpace(normalizedCode) ? "未知基金" : $"基金 {normalizedCode}",
                NoValuation = true,
                Holdings = new List<HoldingItem>(),
                HoldingsIsLastQuarter = false
            };
        }

        public async Task<FundQuote?> TryFetchFundDataAsync(string code, bool includeHoldings = true, CancellationToken cancellationToken = default)
        {
            var normalizedCode = (code ?? string.Empty).Trim();
            if (!FundCodeRegex.IsMatch(normalizedCode))
            {
                return null;
            }

            var quote = await FetchGzAsync(normalizedCode, cancellationToken).ConfigureAwait(false);

            if (quote == null)
            {
                quote = await FetchFallbackAsync(normalizedCode, cancellationToken).ConfigureAwait(false);
            }

            if (quote == null)
            {
                return null;
            }

            var latestTask = FetchLatestNetValueAsync(normalizedCode, cancellationToken);
            HoldingsPayload? holdings = null;

            if (includeHoldings)
            {
                var holdingsTask = FetchHoldingsAsync(normalizedCode, cancellationToken);
                await Task.WhenAll(latestTask, holdingsTask).ConfigureAwait(false);
                holdings = holdingsTask.Result;
            }
            else
            {
                await latestTask.ConfigureAwait(false);
            }

            var latest = latestTask.Result;
            if (latest != null && latest.Nav.HasValue && !string.IsNullOrWhiteSpace(latest.Date))
            {
                if (string.IsNullOrWhiteSpace(quote.Jzrq) || string.CompareOrdinal(latest.Date, quote.Jzrq) >= 0)
                {
                    quote.Dwjz = latest.Nav;
                    quote.Jzrq = latest.Date;
                    quote.Zzl = latest.Growth;
                }
            }

            if (holdings != null)
            {
                quote.Holdings = holdings.Holdings;
                quote.HoldingsReportDate = holdings.ReportDate;
                quote.HoldingsIsLastQuarter = holdings.IsLastQuarter;
            }

            return quote;
        }

        public async Task<IReadOnlyList<FundHistoryPoint>> FetchFundHistoryAsync(string code, string range = "1m", CancellationToken cancellationToken = default)
        {
            if (!FundCodeRegex.IsMatch(code ?? string.Empty))
            {
                return Array.Empty<FundHistoryPoint>();
            }

            var url = $"http://fund.eastmoney.com/pingzhongdata/{code}.js?v={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
            var script = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
            var points = ParseTrend(script);

            var end = DateTime.UtcNow.Date;
            var start = range switch
            {
                "1m" => end.AddMonths(-1),
                "3m" => end.AddMonths(-3),
                "6m" => end.AddMonths(-6),
                "1y" => end.AddYears(-1),
                "3y" => end.AddYears(-3),
                "all" => DateTime.MinValue.Date,
                _ => end.AddMonths(-1)
            };

            return points.Where(p =>
            {
                if (!DateTime.TryParseExact(p.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
                {
                    return false;
                }

                return day.Date >= start && day.Date <= end;
            }).ToList();
        }

        public async Task<IReadOnlyList<MarketIndexQuote>> FetchMarketIndicesAsync(CancellationToken cancellationToken = default)
        {
            var codes = string.Join(",", IndexMetas.Select(x => x.Code));
            var url = $"http://qt.gtimg.cn/q={codes}&_t={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
            var raw = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
            var vars = ParseTencentVars(raw);

            var result = new List<MarketIndexQuote>();
            foreach (var meta in IndexMetas)
            {
                if (vars.TryGetValue(meta.VarKey, out var payload))
                {
                    var parsed = ParseIndex(payload);
                    if (parsed != null)
                    {
                        result.Add(parsed);
                        continue;
                    }
                }

                result.Add(new MarketIndexQuote
                {
                    Name = meta.DefaultName,
                    Code = meta.Code,
                    Price = 0,
                    Change = 0,
                    ChangePercent = 0
                });
            }

            return result;
        }

        private async Task<FundQuote?> FetchGzAsync(string code, CancellationToken cancellationToken)
        {
            try
            {
                var url = $"http://fundgz.1234567.com.cn/js/{code}.js?rt={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
                var raw = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
                var payload = ExtractJsonp(raw);
                if (string.IsNullOrWhiteSpace(payload))
                {
                    return null;
                }

                using var doc = JsonDocument.Parse(payload);
                if (doc.RootElement.ValueKind != JsonValueKind.Object)
                {
                    return null;
                }

                var root = doc.RootElement;
                var fundCode = GetString(root, "fundcode");
                if (string.IsNullOrWhiteSpace(fundCode))
                {
                    return null;
                }

                return new FundQuote
                {
                    Code = fundCode,
                    Name = GetString(root, "name"),
                    Dwjz = ParseNullableDouble(GetString(root, "dwjz")),
                    Gsz = ParseNullableDouble(GetString(root, "gsz")),
                    Gszzl = ParseNullableDouble(GetString(root, "gszzl")),
                    Jzrq = GetString(root, "jzrq"),
                    Gztime = GetString(root, "gztime"),
                    NoValuation = false
                };
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return null;
            }
        }

        private async Task<FundQuote?> FetchFallbackAsync(string code, CancellationToken cancellationToken)
        {
            var searchResults = await SearchFundsAsync(code, cancellationToken).ConfigureAwait(false);
            var name = searchResults.FirstOrDefault(x => string.Equals(x.Code, code, StringComparison.Ordinal))?.Name;
            var latest = await FetchLatestNetValueAsync(code, cancellationToken).ConfigureAwait(false);
            if (latest == null || !latest.Nav.HasValue)
            {
                return null;
            }

            return new FundQuote
            {
                Code = code,
                Name = string.IsNullOrWhiteSpace(name) ? $"Unknown Fund({code})" : name,
                Dwjz = latest.Nav,
                Jzrq = latest.Date,
                Zzl = latest.Growth,
                NoValuation = true,
                Holdings = new List<HoldingItem>(),
                HoldingsIsLastQuarter = false
            };
        }

        private async Task<LatestNetValue?> FetchLatestNetValueAsync(string code, CancellationToken cancellationToken)
        {
            var url = $"http://fundf10.eastmoney.com/F10DataApi.aspx?type=lsjz&code={code}&page=1&per=1&sdate=&edate=";
            var raw = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
            var html = ExtractContent(raw);
            if (string.IsNullOrWhiteSpace(html) || html.Contains("暂无数据", StringComparison.Ordinal))
            {
                return null;
            }

            foreach (Match row in RowRegex.Matches(html))
            {
                var cells = CellRegex.Matches(row.Value);
                if (cells.Count < 2)
                {
                    continue;
                }

                var date = ToText(cells[0].Groups["value"].Value);
                if (!DateRegex.IsMatch(date))
                {
                    continue;
                }

                var navText = ToText(cells[1].Groups["value"].Value);
                if (!TryParseDouble(navText, out var nav))
                {
                    continue;
                }

                double? growth = null;
                foreach (Match cell in cells)
                {
                    var txt = ToText(cell.Groups["value"].Value);
                    var m = PercentRegex.Match(txt);
                    if (m.Success && TryParseDouble(m.Groups[1].Value, out var parsedGrowth))
                    {
                        growth = parsedGrowth;
                        break;
                    }
                }

                return new LatestNetValue { Date = date, Nav = nav, Growth = growth };
            }

            return null;
        }

        private async Task<HoldingsPayload> FetchHoldingsAsync(string code, CancellationToken cancellationToken)
        {
            var url = $"http://fundf10.eastmoney.com/FundArchivesDatas.aspx?type=jjcc&code={code}&topline=10&year=&month=&_={DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}";
            var raw = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
            var html = ExtractContent(raw);
            if (string.IsNullOrWhiteSpace(html))
            {
                return new HoldingsPayload();
            }

            var reportDate = ExtractReportDate(html);
            if (!IsLastQuarter(reportDate))
            {
                return new HoldingsPayload
                {
                    ReportDate = reportDate,
                    IsLastQuarter = false
                };
            }

            var items = ParseHoldings(html).Take(10).ToList();
            await PopulateHoldingChangesAsync(items, cancellationToken).ConfigureAwait(false);
            return new HoldingsPayload
            {
                Holdings = items,
                ReportDate = reportDate,
                IsLastQuarter = true
            };
        }

        private async Task PopulateHoldingChangesAsync(List<HoldingItem> holdings, CancellationToken cancellationToken)
        {
            var symbolMap = new Dictionary<string, string>(StringComparer.Ordinal);
            var symbols = new List<string>();
            foreach (var item in holdings)
            {
                var symbol = ToTencentSymbol(item.Code);
                if (string.IsNullOrWhiteSpace(symbol))
                {
                    continue;
                }

                symbols.Add(symbol);
                symbolMap[item.Code] = symbol;
            }

            if (symbols.Count == 0)
            {
                return;
            }

            var url = $"http://qt.gtimg.cn/q={string.Join(",", symbols)}";
            var raw = await GetStringAsync(url, cancellationToken).ConfigureAwait(false);
            var vars = ParseTencentVars(raw);

            foreach (var item in holdings)
            {
                if (!symbolMap.TryGetValue(item.Code, out var symbol))
                {
                    continue;
                }

                if (!vars.TryGetValue($"v_{symbol}", out var payload))
                {
                    continue;
                }

                var parts = payload.Split('~');
                if (parts.Length > 5 && TryParseDouble(parts[5], out var change))
                {
                    item.Change = change;
                }
            }
        }

        private static IEnumerable<HoldingItem> ParseHoldings(string html)
        {
            var headerMatch = Regex.Match(html, @"<thead[\s\S]*?<tr[\s\S]*?<\/tr>[\s\S]*?<\/thead>", RegexOptions.IgnoreCase);
            var headers = headerMatch.Success
                ? HeaderCellRegex.Matches(headerMatch.Value).Cast<Match>().Select(m => ToText(m.Groups["value"].Value).Replace(" ", string.Empty)).ToList()
                : new List<string>();

            var idxCode = FindHeader(headers, "股票代码", "证券代码");
            var idxName = FindHeader(headers, "股票名称", "证券名称");
            var idxWeight = FindHeader(headers, "占净值比例", "占比");

            var tbodyMatch = Regex.Match(html, @"<tbody[\s\S]*?<\/tbody>", RegexOptions.IgnoreCase);
            var rows = RowRegex.Matches(tbodyMatch.Success ? tbodyMatch.Value : html);

            foreach (Match row in rows)
            {
                var cells = CellRegex.Matches(row.Value).Cast<Match>().Select(m => ToText(m.Groups["value"].Value)).ToList();
                if (cells.Count == 0)
                {
                    continue;
                }

                var code = SelectCode(cells, idxCode);
                var name = SelectName(cells, idxName, code);
                var weight = SelectWeight(cells, idxWeight);

                if (string.IsNullOrWhiteSpace(code) && string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(weight))
                {
                    continue;
                }

                yield return new HoldingItem
                {
                    Code = code,
                    Name = name,
                    Weight = weight
                };
            }
        }

        private static string SelectCode(List<string> cells, int idxCode)
        {
            if (idxCode >= 0 && idxCode < cells.Count)
            {
                var m = Regex.Match(cells[idxCode], @"(\d{5,6})");
                return m.Success ? m.Groups[1].Value : cells[idxCode];
            }

            return cells.FirstOrDefault(x => HoldingCodeRegex.IsMatch(x)) ?? string.Empty;
        }

        private static string SelectName(List<string> cells, int idxName, string code)
        {
            if (idxName >= 0 && idxName < cells.Count)
            {
                return cells[idxName];
            }

            return cells.FirstOrDefault(x => !string.IsNullOrWhiteSpace(x) && !string.Equals(x, code, StringComparison.Ordinal) && !x.EndsWith("%", StringComparison.Ordinal)) ?? string.Empty;
        }

        private static string SelectWeight(List<string> cells, int idxWeight)
        {
            string? target = null;
            if (idxWeight >= 0 && idxWeight < cells.Count)
            {
                target = cells[idxWeight];
            }
            else
            {
                target = cells.FirstOrDefault(x => PercentRegex.IsMatch(x));
            }

            if (string.IsNullOrWhiteSpace(target))
            {
                return string.Empty;
            }

            var percent = PercentRegex.Match(target);
            return percent.Success ? $"{percent.Groups[1].Value}%" : target;
        }

        private static int FindHeader(List<string> headers, params string[] options)
        {
            for (var i = 0; i < headers.Count; i++)
            {
                foreach (var option in options)
                {
                    if (headers[i].Contains(option, StringComparison.Ordinal))
                    {
                        return i;
                    }
                }
            }

            return -1;
        }

        private static string ExtractReportDate(string html)
        {
            var keywordMatch = ReportDateRegex.Match(html);
            if (keywordMatch.Success)
            {
                return keywordMatch.Groups["date"].Value;
            }

            var dateMatch = DateRegex.Match(html);
            return dateMatch.Success ? dateMatch.Groups["date"].Value : string.Empty;
        }

        private static bool IsLastQuarter(string reportDate)
        {
            if (!DateTime.TryParseExact(reportDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed))
            {
                return false;
            }

            var now = DateTime.UtcNow;
            var currentQuarter = (now.Month - 1) / 3;
            var targetYear = currentQuarter == 0 ? now.Year - 1 : now.Year;
            var targetQuarter = currentQuarter == 0 ? 4 : currentQuarter;
            var expected = targetQuarter switch
            {
                1 => new DateTime(targetYear, 3, 31),
                2 => new DateTime(targetYear, 6, 30),
                3 => new DateTime(targetYear, 9, 30),
                _ => new DateTime(targetYear, 12, 31)
            };
            return parsed.Date == expected.Date;
        }

        private static List<FundHistoryPoint> ParseTrend(string script)
        {
            var trendMatch = TrendRegex.Match(script);
            if (!trendMatch.Success)
            {
                return new List<FundHistoryPoint>();
            }

            var arrayBody = trendMatch.Groups["arr"].Value;
            var result = new List<FundHistoryPoint>();
            foreach (Match m in TrendPointRegex.Matches(arrayBody))
            {
                if (!long.TryParse(m.Groups["x"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var x))
                {
                    continue;
                }

                if (!TryParseDouble(m.Groups["y"].Value, out var y))
                {
                    continue;
                }

                var date = DateTimeOffset.FromUnixTimeMilliseconds(x).ToOffset(TimeSpan.FromHours(8)).Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                result.Add(new FundHistoryPoint { Date = date, Value = y });
            }

            return result
                .GroupBy(x => x.Date)
                .Select(g => g.Last())
                .OrderBy(x => x.Date, StringComparer.Ordinal)
                .ToList();
        }

        private static Dictionary<string, string> ParseTencentVars(string raw)
        {
            var dict = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (Match m in TencentVarRegex.Matches(raw))
            {
                dict[$"v_{m.Groups["key"].Value}"] = m.Groups["value"].Value;
            }

            return dict;
        }

        private static MarketIndexQuote? ParseIndex(string payload)
        {
            var parts = payload.Split('~');
            if (parts.Length < 33 || !TryParseDouble(parts[3], out var price))
            {
                return null;
            }

            _ = TryParseDouble(parts[31], out var change);
            _ = TryParseDouble(parts[32], out var changePercent);
            return new MarketIndexQuote
            {
                Name = parts[1],
                Code = parts[2],
                Price = price,
                Change = change,
                ChangePercent = changePercent
            };
        }

        private static bool IsFundCategory(JsonElement element)
        {
            if (element.TryGetProperty("CATEGORY", out var category))
            {
                if (category.ValueKind == JsonValueKind.Number && category.TryGetInt32(out var n) && n == 700)
                {
                    return true;
                }

                if (category.ValueKind == JsonValueKind.String && string.Equals(category.GetString(), "700", StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return element.TryGetProperty("CATEGORYDESC", out var desc) &&
                   desc.ValueKind == JsonValueKind.String &&
                   string.Equals(desc.GetString(), "基金", StringComparison.Ordinal);
        }

        private static string GetString(JsonElement element, string name)
        {
            if (!element.TryGetProperty(name, out var value))
            {
                return string.Empty;
            }

            return value.ValueKind == JsonValueKind.String ? value.GetString() ?? string.Empty : value.ToString() ?? string.Empty;
        }

        private static string ExtractJsonp(string raw)
        {
            var trimmed = (raw ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                return string.Empty;
            }

            if (trimmed.StartsWith("{", StringComparison.Ordinal))
            {
                return trimmed;
            }

            var m = JsonpRegex.Match(trimmed);
            return m.Success ? m.Groups[1].Value : string.Empty;
        }

        private static string ExtractContent(string raw)
        {
            var m = ContentRegex.Match(raw);
            if (!m.Success)
            {
                return raw;
            }

            return DecodeJsString(m.Groups["value"].Value);
        }

        private static string DecodeJsString(string value)
        {
            var sb = new StringBuilder(value.Length);
            for (var i = 0; i < value.Length; i++)
            {
                var c = value[i];
                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }

                if (i + 1 >= value.Length)
                {
                    break;
                }

                i++;
                var n = value[i];
                switch (n)
                {
                    case '\\':
                    case '"':
                    case '\'':
                    case '/':
                        sb.Append(n);
                        break;
                    case 'n':
                        sb.Append('\n');
                        break;
                    case 'r':
                        sb.Append('\r');
                        break;
                    case 't':
                        sb.Append('\t');
                        break;
                    case 'b':
                        sb.Append('\b');
                        break;
                    case 'f':
                        sb.Append('\f');
                        break;
                    case 'u':
                        if (i + 4 < value.Length)
                        {
                            var hex = value.Substring(i + 1, 4);
                            if (ushort.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                            {
                                sb.Append((char)code);
                                i += 4;
                            }
                        }

                        break;
                    default:
                        sb.Append(n);
                        break;
                }
            }

            return sb.ToString();
        }

        private static string ToText(string html)
        {
            var noTag = TagRegex.Replace(html ?? string.Empty, string.Empty);
            return WebUtility.HtmlDecode(noTag)?.Trim() ?? string.Empty;
        }

        private static double? ParseNullableDouble(string raw)
        {
            return TryParseDouble(raw, out var value) ? value : (double?)null;
        }

        private static bool TryParseDouble(string raw, out double value)
        {
            var normalized = (raw ?? string.Empty).Trim().Replace(",", string.Empty).Replace("%", string.Empty);
            return double.TryParse(normalized, NumberStyles.Float | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value) ||
                   double.TryParse(normalized, NumberStyles.Float | NumberStyles.AllowLeadingSign, CultureInfo.GetCultureInfo("zh-CN"), out value);
        }

        private static string? ToTencentSymbol(string code)
        {
            var value = code ?? string.Empty;
            if (Regex.IsMatch(value, @"^\d{6}$"))
            {
                if (value.StartsWith("6", StringComparison.Ordinal) || value.StartsWith("9", StringComparison.Ordinal))
                {
                    return $"s_sh{value}";
                }

                if (value.StartsWith("4", StringComparison.Ordinal) || value.StartsWith("8", StringComparison.Ordinal))
                {
                    return $"s_bj{value}";
                }

                return $"s_sz{value}";
            }

            if (Regex.IsMatch(value, @"^\d{5}$"))
            {
                return $"s_hk{value}";
            }

            return null;
        }

        private async Task<string> GetStringAsync(string url, CancellationToken cancellationToken)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    return string.Empty;
                }

                return await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                return string.Empty;
            }
            catch (HttpRequestException)
            {
                return string.Empty;
            }
            catch (InvalidOperationException)
            {
                return string.Empty;
            }
        }

        private static HttpClient CreateDefaultClient()
        {
            var client = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "RealTimeFund.Wpf/1.0");
            client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "*/*");
            return client;
        }

        private sealed class LatestNetValue
        {
            public string Date { get; set; } = string.Empty;
            public double? Nav { get; set; }
            public double? Growth { get; set; }
        }

        private sealed class HoldingsPayload
        {
            public List<HoldingItem> Holdings { get; set; } = new List<HoldingItem>();
            public string ReportDate { get; set; } = string.Empty;
            public bool IsLastQuarter { get; set; }
        }

        private sealed class MarketIndexMeta
        {
            public MarketIndexMeta(string code, string varKey, string defaultName)
            {
                Code = code;
                VarKey = varKey;
                DefaultName = defaultName;
            }

            public string Code { get; }
            public string VarKey { get; }
            public string DefaultName { get; }
        }
    }
}
