# 3D 垂直淨高射線穿測與扶手檢核技術細節

## 1. `ReferenceIntersector` 3D 淨高穿測演算法 (§35)
- **前置條件**：於模型尋找第一個非樣板且優先非透視的 `View3D` (`{3D}`)。若無可用 `View3D`，發回 `ST-03-NO-3D-VIEW` (`INFO`)。
- **掃描對象**：包含連結模型 (`FindReferencesInRevitLinks = true`) 內之 `OST_StructuralFraming` (結構梁)、`OST_Floors` (樓板)、`OST_Ceilings` (天花板)、`OST_Stairs` (上跑梯段底面)、`OST_Roofs`、`OST_GenericModel`。
- **取樣點與濾除自體雜訊**：沿每一梯段 `GetStairsPath()` 取 `0.15` (起點)、`0.50` (中段)、`0.85` (末段) 三測站，將起射 Z 提高 `+50 mm` 避免射中踏面自身，並略過距原踏段 `< 35 cm` 之同構件微雜訊。
- **裝修預扣與預警緩衝**：
  $$\text{NetClearCm} = \text{MeasuredClearCm} - \text{StairFinishAllowanceCm}$$
  - `< 190.0 cm`：`ST-03-HEADROOM-BLOCKER` (`BLOCKER`)
  - `190.0 ~ 195.0 cm`：`ST-03-HEADROOM-TIGHT` (`WARNING`)

## 2. 扶手檢核 (§36)
- 檢查主機綁定或包圍盒重疊之 `OST_StairsRailing`，依序讀取 `RailingType.TopRailHeight`、`PrimaryHandrailHeight`、`HANDRAIL_HEIGHT_PARAM`。
- 實測高度 `< 75 cm` 觸發 `ST-04-RAILING-LOW` (`BLOCKER`)；無任何掛載扶手觸發 `ST-04-NO-RAILING` (`INFO`)。
