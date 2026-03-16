# Leeks · 实时基金估值与追踪（WPF 桌面版）

一个面向 Windows 的基金实时看盘工具。  
目标很直接：把“基金估值 + 持仓 + 历史净值 + 市场指数”集中到一个桌面面板里，少切页面，快决策。

![Leeks WPF 截图](./RealTimeFund.Wpf/png/1.png)

## 项目亮点

- 实时查看基金估值、单位净值、涨跌幅。
- 批量添加基金代码（英文逗号分隔）。
- 自动抓取前 10 大持仓并补充持仓股涨跌。
- 支持 1m/3m/6m/1y/3y/all 历史净值区间。
- 自带 A 股/港股/美股核心指数行情看板。
- 支持自动刷新（5 - 300 秒）与本地持久化。

## 快速开始

### 运行 WPF 桌面版（推荐）

环境要求：

- Windows 10/11
- .NET 5 SDK（或 Visual Studio 2019/2022 + .NET Desktop Development）

```bash
cd RealTimeFund.Wpf
dotnet restore
dotnet run
```

### 运行原 Web 版本（可选）

环境要求：

- Node.js >= 20.9.0

```bash
cd real-time-fund
npm install
cp env.example .env.local
npm run dev
```

## 使用说明

1. 顶部输入基金代码（如 `018490`），或多个代码（如 `018490,021823`）后点击“批量添加”。
2. 左侧基金列表可查看估值、净值、涨跌、更新时间与持仓摘要。
3. 选中基金后，右侧查看持仓详情与历史净值曲线数据点。
4. 底部可设置自动刷新间隔，支持手动刷新全部与刷新指数。
5. 基金列表和刷新间隔会自动保存到本地，重启应用后自动恢复。

## 技术实现（核心）

### 架构

- `MainWindow.xaml`：桌面 UI 布局与交互绑定。
- `ViewModels/MainViewModel.cs`：状态管理、命令分发、定时刷新。
- `Services/FundDataService.cs`：行情接口访问、JSONP/HTML 解析、回退逻辑。
- `Services/AppStateStore.cs`：本地状态持久化。

### 数据链路

- 基金搜索：`fundsuggest.eastmoney.com`。
- 基金估值主通道：`fundgz.1234567.com.cn`（JSONP）。
- 净值回退通道：`fundf10.eastmoney.com/F10DataApi.aspx`。
- 持仓来源：`FundArchivesDatas.aspx?type=jjcc`（取前 10）。
- 指数与持仓股涨跌：`qt.gtimg.cn`。
- 历史净值：`fund.eastmoney.com/pingzhongdata/{code}.js`。

### 本地存储

- 路径：`%AppData%/RealTimeFund.Wpf/state.json`
- 内容：基金代码列表、刷新间隔。

## 原项目关系与致谢

- 本项目为二次开发版本，**修改自**：<https://github.com/hzm0321/real-time-fund>
- 原仓库 README 参考：<https://github.com/hzm0321/real-time-fund?tab=readme-ov-file>
- 代码映射说明见：[`RealTimeFund.Wpf/JS_TO_CSHARP_MAPPING.md`](./RealTimeFund.Wpf/JS_TO_CSHARP_MAPPING.md)

## License（AGPL-3.0）

本项目遵循 **GNU Affero General Public License v3.0 (AGPL-3.0)**。

- 你可以使用、修改、分发本项目。
- 若你将修改版本以网络服务方式提供给用户，需向用户提供对应源代码。
- 需保留版权声明与协议说明。

参考：

- AGPL 官方说明：<https://www.gnu.org/licenses/agpl-3.0.html>
- 协议文本：[`real-time-fund/LICENSE`](./real-time-fund/LICENSE)

## 免责声明

本项目数据来自公开接口，仅供学习与研究使用。行情和估值可能存在延迟，不构成任何投资建议。
