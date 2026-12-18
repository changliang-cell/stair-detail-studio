---
name: stair-detail-audit
description: 台灣建築樓梯平面與剖面詳圖建置、標準標註檢核與建技規 §33-§36 / 3D 淨高射線穿測 QA 技能（對應 Revit 外掛「樓梯詳圖 QA」頁籤及 AR5/A5 1:50 製圖標準）。當使用者進行樓梯法規檢討、3D 梁下淨高檢查、樓梯詳圖 1:50 視圖拆分與 A1 四格排版或檢核圖面標註時使用。
---

# Stair Detail Studio & Audit Workflow

## 適用場景
1. 檢核樓梯實測寬度（`ActualRunWidth`）、級高 $R$、級深 $T$、舒適比 $2R+T$（$55\text{–}65\text{ cm}$）與直跑最大高度（$\le 400\text{ cm}$）。
2. 以 3D `+Z` 射線穿測實測梁下與上跑樓梯底垂直淨高（扣除施工粉刷預扣後須 $\ge 190\text{ cm}$）。
3. 依據事務所細設 **AR5** / 建照 **A5** `1:50` 規範建立樓梯平面圖、剖面圖、超高從屬視圖拆分（`接 ① / 接 ②`）與 **A1 四格排版（①左下 → ②左上 → ③右下 → ④右上）**。
4. 產生零外部依賴、防 XSS 離線 HTML 儀表板與含 live Excel 公式之 `.xlsx` 簽核表。

## 檢核代號一覽 (`ST-01` ~ `ST-06`)
- `ST-01`：梯段實測寬度（§33）與直跑高度（>400cm 需設平台）
- `ST-02`：一般梯（R<=18, T>=26）vs 無障礙梯（R<=16, T>=26）及 `2R+T` 舒適比（55~65cm）
- `ST-03`：3D 射線穿測垂直淨高（§35 >=190cm，預留粉刷餘裕與 5cm 緊繃預警）
- `ST-04`：扶手高度（§36 最低 75cm，標準詳圖標註 85cm）
- `ST-05`：視圖比例 (`1:50`) 與標準視圖樣板檢核
- `ST-06`：必標詳圖項目（`N*@T=總長`、`R=` 迴轉半徑、`SpotDimension`、無障礙 `30cm` 延伸、從屬視圖 `接 ①/②`）

## 參考文件與執行腳本
- 法規矩陣：[tw-stair-code-matrix.md](references/tw-stair-code-matrix.md)
- AR5/A5 製圖與 A1 四格規範：[stair-drawing-spec-ar5-a5.md](references/stair-drawing-spec-ar5-a5.md)
- 3D 淨高穿測與扶手規定：[headroom-and-railing-rules.md](references/headroom-and-railing-rules.md)
- revit-mcp 協作流程：[revit-mcp-stair-workflow.md](references/revit-mcp-stair-workflow.md)
- CLI 檢核：
  - `node scripts/validate-rules.mjs rules/tw-stair-dd-ar5.preset.json`
  - `node scripts/stair-audit-engine.mjs --input snapshot.json --rules rules/tw-stair-dd-ar5.preset.json --html report.html --xlsx signoff.xlsx`
  - `node scripts/verify-stair-audit.mjs`
