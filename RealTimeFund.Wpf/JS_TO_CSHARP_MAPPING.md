# real-time-fund JS -> .NET 5 WPF Mapping

## Scope
- Source analyzed: `real-time-fund/app/api/fund.js` and `real-time-fund/app/page.jsx`.
- Target created: `RealTimeFund.Wpf` (`net5.0-windows`).
- Focus: core market-data flow and fund watchlist workflow.

## Core Mapping
- JS `searchFunds` -> C# `FundDataService.SearchFundsAsync`
  - Keeps EastMoney fund search API usage.
  - Keeps fund-category filter (`CATEGORY == 700` or `CATEGORYDESC == 基金`).
- JS `fetchFundData` -> C# `FundDataService.FetchFundDataAsync`
  - Keeps primary route (`fundgz.1234567.com.cn` JSONP).
  - Keeps fallback route (search + latest net value from F10 API).
  - Keeps latest `lsjz` merge logic for `dwjz/jzrq/zzl`.
  - Keeps holdings fetch + top 10 + quote enrich from Tencent.
- JS `fetchFundHistory` (pingzhongdata) -> C# `FundDataService.FetchFundHistoryAsync`
  - Keeps `Data_netWorthTrend` parse.
  - Keeps range selection: `1m/3m/6m/1y/3y/all`.
- JS `fetchMarketIndices` -> C# `FundDataService.FetchMarketIndicesAsync`
  - Keeps Tencent quote source and parsing.

## UI/Data-flow Mapping
- JS `page.jsx` watchlist state (`funds`, auto refresh timer) -> C# `MainViewModel.Funds` + `DispatcherTimer`.
- JS add/remove/refresh actions -> C# commands:
  - `AddCodeCommand`
  - `AddSelectedSearchCommand`
  - `RemoveFundCommand`
  - `RefreshAllCommand`
- JS history panel behavior -> C# `SelectedFundHistory` + `LoadHistoryCommand`.
- JS local storage for fund codes/refresh interval -> C# `AppStateStore` JSON file in `%AppData%/RealTimeFund.Wpf/state.json`.

## Intentional Simplifications
- Not migrated in this pass:
  - Supabase login/cloud sync.
  - OCR + LLM parsing workflow.
  - Trading/pending trades/transaction accounting.
  - DCA plan automation.
  - Full mobile/desktop dual-layout complexity from Next.js.
- Reason:
  - Those flows are mostly product-layer features around the same data core.
  - This WPF target focuses first on stable API/data conversion and desktop watchlist usability.

## Key New Files
- `Services/FundDataService.cs`
- `ViewModels/MainViewModel.cs`
- `Services/AppStateStore.cs`
- `Models/*.cs`
- `Commands/*.cs`
- `MainWindow.xaml`

