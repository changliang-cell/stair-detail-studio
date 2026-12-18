# AI Agent Working Instructions — Stair Detail Studio (`stair-detail-studio`)

1. **Skill 優先原則**：進行台灣樓梯詳圖平面/剖面建置、A1 四格排版、標準標註或建技規 §33–§36 檢核時，先閱讀 `skills/stair-detail-audit/SKILL.md` 及對應參考文件。
2. **規則檔外部化（嚴禁寫死常數）**：所有樓梯幾何門檻（梯寬、級高 R、級深 T、2R+T、淨高 190cm、粉刷預扣、扶手 75/85cm、無障礙 R<=16cm、A1 四格百分比）皆以 `skills/stair-detail-audit/rules/*.json`（同步至 `revit-addin/dist/rules/*.json`）為單一事實來源。
3. **跨環境雙軌一致**：
   - `revit-addin/src/Engine/StairRuleEvaluator.cs` 與 `skills/stair-detail-audit/scripts/stair-audit-engine.mjs` 必須保持完全一致的 `ST-01` ~ `ST-06` 規則代碼與嚴重度（`BLOCKER` / `WARNING` / `INFO`）。
   - `StairAuditEngine.cs` 保持 **100% 唯讀**（不得開啟 Revit `Transaction`）。
   - `StairViewBuilderEngine.cs` 與 `StairAnnotationEngine.cs` 的模型修改必須置於單一可復原 `Transaction` 內。
4. **輸出品質基準**：HTML 報告必須 100% 離線（不可含 `http://` / `https://`）並進行完整 XSS 跳脫；`.xlsx` 必須能被標準 `ZipArchive` / `XDocument.Parse` 通過且包含 live `<f>` 公式。
