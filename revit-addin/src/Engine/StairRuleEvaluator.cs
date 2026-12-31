using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using StairDetailStudio.Models;

namespace StairDetailStudio.Engine
{
    public static class StairRuleEvaluator
    {
        public static StairAuditResult Evaluate(
            StairModelSnapshot snap,
            StairRules rules,
            StairAuditRunOptions options = null)
        {
            if (snap == null) throw new ArgumentNullException(nameof(snap));
            if (rules == null) rules = new StairRules();

            StairRules eff = rules.Clone();
            if (options != null)
            {
                if (options.FinishAllowanceOverrideCm.HasValue) eff.CodeLimits.StairFinishAllowanceCm = options.FinishAllowanceOverrideCm.Value;
                if (options.MinWidthOverrideCm.HasValue) eff.CodeLimits.MinWidthCm = options.MinWidthOverrideCm.Value;
            }

            StairCodeLimitsConfig lim = eff.CodeLimits ?? new StairCodeLimitsConfig();
            StairAuditResult res = new StairAuditResult
            {
                Meta = new StairAuditMeta
                {
                    DocumentTitle = snap.DocumentTitle ?? "RevitProject",
                    ProfileName = eff.ProfileName ?? "樓梯詳圖標準",
                    GeneratedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
                }
            };

            void AddIssue(string code, string grp, string sev, string art, string target, string measured, string limit, string msg, string sug, long vid = -1, IEnumerable<long> ids = null, string spaceLocation = "", string elementName = "")
            {
                List<long> idList = ids != null ? ids.Where(x => x > 0).Distinct().ToList() : new List<long>();
                string track = code == "ST-03-NO-3D-VIEW" ? "模型整潔"
                    : (grp == "ST-05" || grp == "ST-06" ? "製圖標註" : "法規檢討");
                res.Issues.Add(new StairIssueItem
                {
                    Code = code, Group = grp, Severity = sev, Track = track, CodeArticle = art,
                    TargetName = target ?? "",
                    SpaceLocation = !string.IsNullOrWhiteSpace(spaceLocation) ? spaceLocation : "全棟 / 專案模型",
                    ElementName = !string.IsNullOrWhiteSpace(elementName) ? elementName : (target ?? ""),
                    ElementIdText = idList.Count > 0 ? string.Join(", ", idList.Take(4)) : "-",
                    MeasuredValue = measured ?? "", LimitValue = limit ?? "",
                    Message = msg, Suggestion = sug, ViewId = vid, ElementIds = idList
                });
            }

            if (!snap.Has3DViewForHeadroom)
            {
                AddIssue("ST-03-NO-3D-VIEW", "ST-03", "INFO", "3D 淨高穿測前置",
                    "3D 視圖", "無可用 3D 視圖", "須有非樣板 View3D",
                    "模型中未找到可供射線穿測之 3D 視圖，本次未實測梁下／上跑淨高。",
                    "請先開啟或建立一張預設 3D 視圖後重跑檢核。");
            }

            foreach (StairElementSnapshot st in (snap.Stairs ?? new List<StairElementSnapshot>()))
            {
                bool acc = st.IsAccessible || (eff.AccessibleKeywords ?? new List<string>()).Any(kw => !string.IsNullOrWhiteSpace(kw) && (st.Label ?? "").IndexOf(kw, StringComparison.OrdinalIgnoreCase) >= 0);
                double reqW = acc ? Math.Max(lim.MinWidthCm, lim.MinAccessibleWidthCm) : lim.MinWidthCm;
                double maxR = acc ? lim.MaxRiserAccessibleCm : lim.MaxRiserGeneralCm;
                double minT = acc ? lim.MinTreadAccessibleCm : lim.MinTreadGeneralCm;
                string stSpace = !string.IsNullOrWhiteSpace(st.SpaceLocation) ? st.SpaceLocation : (!string.IsNullOrWhiteSpace(st.BaseLevel) ? $"{st.BaseLevel}～{st.TopLevel}".Trim('～') : "全棟 / 專案模型");

                foreach (StairRunSnapshot run in (st.Runs ?? new List<StairRunSnapshot>()))
                {
                    double wCm = Math.Round(run.ActualRunWidthCm, 1);
                    double rCm = Math.Round(run.RiserHeightCm, 2);
                    double tCm = Math.Round(run.TreadDepthCm, 2);
                    double c2rt = Math.Round(2.0 * rCm + tCm, 1);
                    double hCm = Math.Round(run.FlightHeightCm, 1);
                    string rTarget = $"{st.Label} (Run#{run.RunId})";

                    bool widthBad = wCm > 0.1 && wCm < reqW - 0.1;
                    bool riserBad = rCm > maxR + 0.05;
                    bool treadBad = tCm > 0.1 && tCm < minT - 0.05;
                    bool comfortBad = c2rt > 1.0 && (c2rt < lim.ComfortMinCm - 0.1 || c2rt > lim.ComfortMaxCm + 0.1);
                    bool heightBad = hCm > lim.MaxFlightHeightCm + 0.5;

                    if (widthBad)
                    {
                        AddIssue("ST-01-RUN-WIDTH", "ST-01", "BLOCKER", "建技規 §33",
                            rTarget, wCm.ToString("F1", CultureInfo.InvariantCulture) + " cm", ">= " + reqW.ToString("F0", CultureInfo.InvariantCulture) + " cm",
                            "梯段實測淨寬（ActualRunWidth）低於 §33 規定寬度。",
                            "請調寬梯段實際寬度（勿僅修改類型最小梯段寬度）。", -1, new[] { st.StairId, run.RunId }, stSpace, $"{st.Label} 梯段 ({run.ActualRisers}階)");
                    }
                    if (heightBad)
                    {
                        AddIssue("ST-01-FLIGHT-HEIGHT", "ST-01", "WARNING", "建技規 §33 平台高差",
                            rTarget, hCm.ToString("F1", CultureInfo.InvariantCulture) + " cm", "<= " + lim.MaxFlightHeightCm.ToString("F0", CultureInfo.InvariantCulture) + " cm",
                            "單跑直行高度超過法定平台設置門檻。",
                            "請於中間增設樓梯平台。", -1, new[] { st.StairId, run.RunId }, stSpace, $"{st.Label} 梯段 ({run.ActualRisers}階)");
                    }
                    if (riserBad)
                    {
                        AddIssue("ST-02-RISER-TOO-HIGH", "ST-02", "BLOCKER", acc ? "無障礙規範 302" : "建技規 §33·§34",
                            rTarget, rCm.ToString("F2", CultureInfo.InvariantCulture) + " cm", "<= " + maxR.ToString("F1", CultureInfo.InvariantCulture) + " cm",
                            (acc ? "無障礙" : "一般") + "梯段實際級高 R 超標！",
                            "請增加總階數以降低單階級高。", -1, new[] { st.StairId, run.RunId }, stSpace, $"{st.Label} 梯段 ({run.ActualRisers}階)");
                    }
                    if (treadBad)
                    {
                        AddIssue("ST-02-TREAD-TOO-NARROW", "ST-02", "BLOCKER", acc ? "無障礙規範 302" : "建技規 §33·§34",
                            rTarget, tCm.ToString("F2", CultureInfo.InvariantCulture) + " cm", ">= " + minT.ToString("F1", CultureInfo.InvariantCulture) + " cm",
                            "梯段實際級深 T 不足法定最小深度！",
                            "請加大實際級深。", -1, new[] { st.StairId, run.RunId }, stSpace, $"{st.Label} 梯段 ({run.ActualRisers}階)");
                    }
                    if (comfortBad)
                    {
                        AddIssue("ST-02-COMFORT-2R-PLUS-T", "ST-02", "WARNING", "建技規 §34 / 無障礙 302",
                            rTarget, c2rt.ToString("F1", CultureInfo.InvariantCulture) + " cm", $"{lim.ComfortMinCm:F0}~{lim.ComfortMaxCm:F0} cm",
                            $"梯階舒適比 2R+T = {c2rt:F1} cm 超出標準建議區間。",
                            "建議調整級高 R 與級深 T 配比使 2R+T 落於 55~65 cm。", -1, new[] { st.StairId, run.RunId }, stSpace, $"{st.Label} 梯段 ({run.ActualRisers}階)");
                    }

                    string rowSt = (widthBad || riserBad || treadBad) ? "BLOCKER" : ((comfortBad || heightBad) ? "WARNING" : "PASS");
                    res.RunRows.Add(new StairRunCheckRow
                    {
                        StairId = st.StairId, RunId = run.RunId, StairLabel = st.Label,
                        Kind = acc ? "無障礙樓梯" : "一般/安全梯",
                        ActualWidthCm = wCm, RiserCm = rCm, TreadCm = tCm, Comfort2RPlusTCm = c2rt,
                        FlightHeightCm = hCm, RiserCount = run.ActualRisers,
                        FormulaText = $"{run.ActualTreads}*@{tCm:F1}= {run.ActualTreads * tCm:F1}",
                        SpaceLocation = stSpace,
                        Status = rowSt
                    });
                }

                // Headroom (§35)
                foreach (StairHeadroomSample hs in (st.HeadroomSamples ?? new List<StairHeadroomSample>()))
                {
                    double netCm = Math.Round(hs.MeasuredClearCm - lim.StairFinishAllowanceCm, 1);
                    string hitDesc = (hs.HitCategoryName + " " + hs.HitElementName).Trim();
                    string hElemName = !string.IsNullOrWhiteSpace(hitDesc) ? $"{st.Label} ↔ {hitDesc}" : st.Label;
                    string hSt = "PASS";
                    if (netCm < lim.MinHeadroomCm - 0.1)
                    {
                        hSt = "BLOCKER";
                        AddIssue("ST-03-HEADROOM-BLOCKER", "ST-03", "BLOCKER", "建技規 §35",
                            $"{st.Label} {hs.LocationLabel}",
                            netCm.ToString("F1", CultureInfo.InvariantCulture) + " cm",
                            ">= " + lim.MinHeadroomCm.ToString("F0", CultureInfo.InvariantCulture) + " cm",
                            $"3D +Z 射線實測垂直淨高僅 {netCm:F1} cm（撞擊：{hs.HitCategoryName} {hs.HitElementName}），低於 §35 法定 190 cm！",
                            "請調高上方大梁／樓板或調整梯段起跑位置。", -1, new[] { st.StairId }, $"{stSpace} ({hs.LocationLabel})", hElemName);
                    }
                    else if (netCm < lim.MinHeadroomCm + lim.HeadroomWarningBufferCm)
                    {
                        hSt = "WARNING";
                        AddIssue("ST-03-HEADROOM-TIGHT", "ST-03", "WARNING", "建技規 §35 淨高預警",
                            $"{st.Label} {hs.LocationLabel}",
                            netCm.ToString("F1", CultureInfo.InvariantCulture) + " cm",
                            ">= " + (lim.MinHeadroomCm + lim.HeadroomWarningBufferCm).ToString("F0", CultureInfo.InvariantCulture) + " cm",
                            $"垂直淨高（{netCm:F1} cm）接近 190 cm 紅線，施工粉刷／天花恐不足。",
                            "請保留足夠裝修餘裕並於剖面詳圖明確標註。", -1, new[] { st.StairId }, $"{stSpace} ({hs.LocationLabel})", hElemName);
                    }

                    res.HeadroomRows.Add(new StairHeadroomCheckRow
                    {
                        StairId = st.StairId, StairLabel = st.Label, LocationLabel = hs.LocationLabel,
                        MeasuredClearCm = Math.Round(hs.MeasuredClearCm, 1),
                        FinishAllowanceCm = lim.StairFinishAllowanceCm,
                        NetClearCm = netCm, LimitCm = lim.MinHeadroomCm,
                        HitTarget = hitDesc,
                        SpaceLocation = stSpace,
                        Status = hSt
                    });
                }

                // Railings (§36)
                if (st.Railings == null || st.Railings.Count == 0)
                {
                    AddIssue("ST-04-NO-RAILING", "ST-04", "INFO", "建技規 §36", st.Label, "未掛載扶手", ">= 75 cm (標配 85 cm)",
                        $"樓梯「{st.Label}」尚未偵測到附掛 Railing 元件。", "請補繪扶手或於詳圖人工標註 85 cm。", -1, new[] { st.StairId }, stSpace, st.Label);
                }
                else
                {
                    foreach (StairRailingSnapshot rl in st.Railings)
                    {
                        if (rl.TopRailHeightCm > 0.1 && rl.TopRailHeightCm < lim.MinRailingHeightCm - 0.1)
                        {
                            AddIssue("ST-04-RAILING-LOW", "ST-04", "BLOCKER", "建技規 §36",
                                $"{st.Label} {rl.Name}", rl.TopRailHeightCm.ToString("F1", CultureInfo.InvariantCulture) + " cm",
                                ">= " + lim.MinRailingHeightCm.ToString("F0", CultureInfo.InvariantCulture) + " cm",
                                "扶手高度低於 §36 法定最低 75 cm。", "請調高 TopRailHeight 至 85 cm。", -1, new[] { rl.RailingId }, stSpace, $"扶手「{rl.Name}」({st.Label})");
                        }
                    }
                }
            }

            // Drawing & Annotation checks (ST-05, ST-06)
            foreach (StairViewAuditSnapshot sv in (snap.StairViews ?? new List<StairViewAuditSnapshot>()))
            {
                string viewSpace = !string.IsNullOrWhiteSpace(sv.SheetNumber) ? $"視圖「{sv.ViewName}」/ 圖紙 {sv.SheetNumber}" : $"視圖「{sv.ViewName}」";
                string viewElem = $"視圖「{sv.ViewName}」({sv.ViewKind})";
                List<string> missing = new List<string>();
                if (sv.Scale != eff.ExpectedScale)
                {
                    missing.Add($"比例 1:{sv.Scale} (應 1:{eff.ExpectedScale})");
                    AddIssue("ST-05-WRONG-SCALE", "ST-05", "WARNING", "事務所製圖標準", sv.ViewName, $"1:{sv.Scale}", $"1:{eff.ExpectedScale}",
                        $"樓梯詳圖視圖「{sv.ViewName}」比例為 1:{sv.Scale}，不符 1:{eff.ExpectedScale} 標準。", "請套用標準樓梯詳圖樣板。", sv.ViewId, null, viewSpace, viewElem);
                }
                List<string> expTmpls = sv.ViewKind == "Section" ? eff.SectionTemplatePatterns : eff.PlanTemplatePatterns;
                bool tmplOk = !string.IsNullOrWhiteSpace(sv.TemplateName) && expTmpls.Any(p => sv.TemplateName.IndexOf(p, StringComparison.OrdinalIgnoreCase) >= 0);
                if (!tmplOk)
                {
                    missing.Add("未套用標準樣板");
                    AddIssue("ST-05-WRONG-TEMPLATE", "ST-05", "WARNING", "事務所製圖標準", sv.ViewName,
                        string.IsNullOrEmpty(sv.TemplateName) ? "無樣板" : sv.TemplateName, string.Join("/", expTmpls),
                        $"視圖「{sv.ViewName}」未套用標準樓梯詳圖樣板。", "請套用標準視圖樣板。", sv.ViewId, null, viewSpace, viewElem);
                }

                if (sv.ViewKind == "FloorPlan")
                {
                    if (!sv.HasFormulaNote) missing.Add("缺踏數公式(N*@T)");
                    if (!sv.HasRadiusNote) missing.Add("缺平台迴轉半徑(R=)");
                    if (!sv.HasSpotElevation) missing.Add("缺定點高程");
                    if (sv.HasAccessibleKeyword && !sv.HasAccessible30Note) missing.Add("缺無障礙扶手30cm延伸");
                }
                else if (sv.ViewKind == "Section")
                {
                    if (!sv.HasHeadroomNote) missing.Add("缺垂直淨高標註");
                    if (!sv.HasHandrailNote) missing.Add("缺扶手高度(85)");
                    if (sv.IsDependent && !sv.HasConnectorNote) missing.Add("缺接圖標示(接①/②)");
                }

                if (missing.Count > 0 && (sv.ViewKind == "FloorPlan" || sv.ViewKind == "Section"))
                {
                    AddIssue("ST-06-MISSING-ANNOTATIONS", "ST-06", "WARNING", "AR5/A5 詳圖必標",
                        sv.ViewName, string.Join("、", missing), "應完整標註",
                        $"樓梯詳圖「{sv.ViewName}」缺漏標準標註：{string.Join("、", missing)}。",
                        "請使用「標準標註 輔助生成」精靈一鍵補齊。", sv.ViewId, null, viewSpace, viewElem);
                }

                res.ViewRows.Add(new StairViewCheckRow
                {
                    ViewId = sv.ViewId, ViewName = sv.ViewName, ViewKind = sv.ViewKind,
                    SheetNumber = sv.SheetNumber, Scale = sv.Scale, TemplateName = string.IsNullOrEmpty(sv.TemplateName) ? "(無)" : sv.TemplateName,
                    MissingItemsText = missing.Count == 0 ? "全部齊備" : string.Join("、", missing),
                    Status = missing.Count > 0 ? "WARNING" : "PASS"
                });
            }

            res.Summary = new StairAuditSummary
            {
                StairCount = snap.Stairs?.Count ?? 0,
                RunCount = res.RunRows.Count,
                MinActualWidthCm = res.RunRows.Count > 0 ? res.RunRows.Min(r => r.ActualWidthCm) : 0.0,
                MaxRiserCm = res.RunRows.Count > 0 ? res.RunRows.Max(r => r.RiserCm) : 0.0,
                MinHeadroomCm = res.HeadroomRows.Count > 0 ? res.HeadroomRows.Min(h => h.NetClearCm) : 0.0,
                StairViewCount = res.ViewRows.Count,
                BlockerCount = res.Issues.Count(i => i.Severity == "BLOCKER"),
                WarningCount = res.Issues.Count(i => i.Severity == "WARNING"),
                InfoCount = res.Issues.Count(i => i.Severity == "INFO")
            };

            return res;
        }
    }
}
