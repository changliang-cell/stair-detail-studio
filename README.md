# Stair Detail Studio & QA (`stair-detail-studio`)

跨電腦可移植 **Revit 2024–2027 獨立外掛（獨立頁籤「樓梯詳圖 QA」）＋ 跨平台 AI Skill**，依台灣《建築技術規則建築設計施工編》§33–§36、《建築物無障礙設施設計規範》第 302 條，以及事務所細設 AR5 / 建照 A5 `1:50` 樓梯詳圖標準打造。

## 核心雙軌功能

| 功能模組 | 實作工具 / 指令 | 核心能力 |
|---|---|---|
| **一、法規與 3D 淨高 QA** | Ribbon `樓梯法規與圖面 QA` (`StairAuditWindow`) / Node CLI | 讀取 `ActualRunWidth`、階數/級高/級深、`2R+T` 舒適比、扶手高度 (`§36`)，並透過 `ReferenceIntersector` 進行 **3D `+Z` 射線實測梁下／上跑底淨高 (`>=190cm`)**（含裝修粉刷預扣）。 |
| **二、一鍵建圖與 A1 四格排版** | Ribbon `一鍵建圖與A1排版` (`StairViewBuilderWindow`) | 建立 `1:50` 平面與剖面詳圖、自動套用「細設樓梯平面圖 / 剖面」樣板、超高自動拆分從屬視圖 + `接 ① / 接 ②` 標記，並依 **①左下 → ②左上 → ③右下 → ④右上** 配置至 A1 圖紙。 |
| **三、標準標註輔助生成** | Ribbon `標準標註輔助生成` (`StairAnnotationWizardWindow`) | 平面批次產生 `StairsPath`、踏數算式、迴轉半徑 `R=`、定點高程 FL 與無障礙 `30cm` 引註；剖面自動寫入主視圖並建立 **Revit 原生線性尺寸**（單階級高/級深自動去重、平台對上層平台底淨高、扶手高度 `85cm`、右側樓層高連續尺寸鏈以實體平台面補齊隱藏樓層）與 **原生踏板編號 `NumberSystem`**（被遮擋踏階虛線改為選配）。 |
| **四、雙報告匯出** | HTML / `.xlsx` Exporter | 100% 離線防 XSS HTML 儀表板 + 原生 5 分頁動態公式 Excel 簽核表 (`2*E2+F2`, `MIN(...)`, `D2-E2`)。 |

## 快速安裝

### 1. Windows 安裝 Revit 外掛 (2024–2027)
直接點擊執行預編譯安裝包（不需於目標電腦重新安裝 .NET SDK）：
```bat
revit-addin\dist\install-revit-addin.cmd
```
卸載：
```bat
revit-addin\dist\uninstall-revit-addin.cmd
```

### 2. 安裝跨平台 AI Skill (Antigravity / Claude Code / Codex)
```bash
node install/install.mjs --target antigravity-plugin
# 或 --target claude / --target codex / --target project --project-path <dir>
```

## 開發建置與測試
```powershell
dotnet test / dotnet run --project revit-addin/tests/StairDetailStudio.Tests/StairDetailStudio.Tests.csproj
node skills/stair-detail-audit/scripts/validate-rules.mjs skills/stair-detail-audit/rules/tw-stair-dd-ar5.preset.json
node skills/stair-detail-audit/scripts/verify-stair-audit.mjs
```
