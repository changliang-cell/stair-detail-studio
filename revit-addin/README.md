# StairDetailStudio Revit Add-in (2024–2027)

獨立 Ribbon 頁籤：**`樓梯詳圖 QA`**

## 工具列結構
1. **法規與圖面 QA**
   - `樓梯法規與圖面 QA` (`StairAuditWindow`)：檢核實寬 `ActualRunWidth`、級高/級深、`2R+T` 舒適比、3D `+Z` 射線實測梁下淨高 (`>= 190cm`)、扶手高度與詳圖視圖標註。
   - `規則檔資料夾`：開啟部署後之 `rules\` JSON 資料夾。
   - `開啟上次 HTML 報告`：開啟最後一次匯出之離線 HTML 儀表板。
2. **詳圖建置與標註**
   - `一鍵建圖與A1排版` (`StairViewBuilderWindow`)：產生 `1:50` 樓梯平面/剖面詳圖、套用樣板、超高拆分從屬視圖並依 ①左下 → ②左上 → ③右下 → ④右上排版至 A1 圖紙。
   - `標準標註輔助生成` (`StairAnnotationWizardWindow`)：補齊平面 `StairsPath`、踏數算式、迴轉半徑 `R=`、定點高程 FL、無障礙 30cm 延伸；剖面自動建立原生線性尺寸（單階級高/級深自動去重、平台淨高、平台扶手高 85cm、右側樓層高連續尺寸鏈）與原生踏板編號 `NumberSystem`。

## 多版本編譯設定
- `Release.R24` (`net48`) -> `dist/2024/`
- `Release.R25` (`net8.0-windows`) -> `dist/2025/`
- `Release.R26` (`net8.0-windows`) -> `dist/2026/`
- `Release.R27` (`net10.0-windows`) -> `dist/2027/`
