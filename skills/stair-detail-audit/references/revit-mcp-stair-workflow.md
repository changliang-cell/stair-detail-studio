# revit-mcp 樓梯詳圖協作工作流程

透過 `revit-mcp` 與本專案外掛／Skill 互補作業的建議流程：
1. **模型前置盤點**：使用 `get_all_levels`、`get_view_templates`、`get_titleblocks` 確認 `細設樓梯平面圖 1/50`、`細設樓梯剖面` 與 A1 圖框存在。
2. **階段一：幾何與 3D 淨高先檢核**
   - 呼叫 `audit_stair_model` / `check_stair_headroom` 或直接於 Revit 點選 **「樓梯法規與圖面 QA」** 執行 `ST-01`~`ST-04` 確認級高、級深、淨寬與 3D 梁下淨高無紅色阻塞錯誤。
3. **階段二：建圖與 A1 四格自動排版**
   - 點選 **「一鍵建圖與A1排版」** 或搭配 `create_stair_section_view` / `arrange_viewports_on_sheet`，依 ①左下 → ②左上 → ③右下 → ④右上自動配置平面視埠並拆分從屬剖面。
4. **階段三：批次補齊標準標註**
   - 點選 **「標準標註輔助生成」** 一次補齊 `StairsPath`、踏數算式、迴轉半徑 `R=`、定點高程 FL 與剖面淨高／扶手／被遮擋踏階虛線，再重跑 `ST-05`~`ST-06` 檢核至 `PASS` 後匯出離線 HTML 與 `.xlsx` 簽核表存檔。
