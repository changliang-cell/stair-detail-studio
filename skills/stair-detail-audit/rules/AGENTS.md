# Stair Rules Directory Guidelines

本資料夾存放樓梯法規與詳圖標註規則 JSON：
- `tw-stair-dd-ar5.preset.json`：細部設計 AR5 `1:50` 標準（預設梯寬 120cm、一般 R<=18 / T>=26、無障礙 R<=16 / T>=26、3D 淨高 >=190cm、預設迴轉半徑 220cm、A1 四格排版）。
- `tw-stair-permit-a5.preset.json`：建造執照圖 A5 審照標準（含高層/公眾建築較嚴樓梯寬度設定）。
- `project-stair-profile.template.json`：專案客製覆寫模板（可調整粉刷預扣 `stairFinishAllowanceCm` 與事務所樣板關鍵字）。

任何修改皆應以 `node skills/stair-detail-audit/scripts/validate-rules.mjs <file>` 驗證，並同步複製至 `revit-addin/dist/rules/`。
