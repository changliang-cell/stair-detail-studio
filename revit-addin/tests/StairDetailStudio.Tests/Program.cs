using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using StairDetailStudio.Engine;
using StairDetailStudio.Models;

namespace StairDetailStudio.Tests
{
    internal static class Program
    {
        private static int _assertions;

        private static void AssertTrue(bool cond, string message)
        {
            _assertions++;
            if (!cond) throw new Exception("ASSERTION FAILED: " + message);
        }

        private static int Main()
        {
            string repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".."));
            string rulesDir = Path.Combine(repoRoot, "skills", "stair-detail-audit", "rules");

            // 1. Load all 3 presets
            StairRules ar5 = StairRules.LoadFromFile(Path.Combine(rulesDir, "tw-stair-dd-ar5.preset.json"));
            StairRules a5 = StairRules.LoadFromFile(Path.Combine(rulesDir, "tw-stair-permit-a5.preset.json"));
            StairRules tmpl = StairRules.LoadFromFile(Path.Combine(rulesDir, "project-stair-profile.template.json"));

            AssertTrue(ar5.ExpectedScale == 50, "AR5 scale == 50");
            AssertTrue(a5.SeriesName == "A5", "A5 preset seriesName");
            AssertTrue(tmpl.CodeLimits.MaxRiserAccessibleCm <= 16.0, "Template accessible riser <= 16");
            AssertTrue(ar5.LayoutConfig.PlanViewportFractions.Count == 4, "A1 4-slot fractions count == 4");

            // 2. General stair pass + failing scenarios + accessible stricter check + headroom + views
            var snap = new StairModelSnapshot
            {
                DocumentTitle = "StairQA_<script>alert(1)</script>_Model.rvt",
                Has3DViewForHeadroom = true,
                Stairs = new List<StairElementSnapshot>
                {
                    // Compliant general stair
                    new StairElementSnapshot
                    {
                        StairId = 101,
                        Label = "樓梯 AB (1F~2F)",
                        BaseLevel = "1F",
                        TopLevel = "2F",
                        IsAccessible = false,
                        Runs = new List<StairRunSnapshot>
                        {
                            new StairRunSnapshot { RunId = 1001, StairId = 101, ActualRunWidthCm = 135, RiserHeightCm = 17.5, TreadDepthCm = 27.0, ActualRisers = 10, ActualTreads = 9, FlightHeightCm = 175 }
                        },
                        HeadroomSamples = new List<StairHeadroomSample>
                        {
                            new StairHeadroomSample { StairId = 101, StairLabel = "樓梯 AB", RunId = 1001, LocationLabel = "中段", MeasuredClearCm = 215.0, HitCategoryName = "樓板", HitElementName = "2F RC樓板" }
                        },
                        Railings = new List<StairRailingSnapshot>
                        {
                            new StairRailingSnapshot { RailingId = 1501, Name = "標準扶手", TopRailHeightCm = 85.0 }
                        }
                    },
                    // Non-compliant accessible stair (R=17.0 > 16.0, width=110 < 120, tight headroom=193, railing=70 < 75)
                    new StairElementSnapshot
                    {
                        StairId = 202,
                        Label = "無障礙樓梯 GH (1F~2F)",
                        BaseLevel = "1F",
                        TopLevel = "2F",
                        IsAccessible = true,
                        Runs = new List<StairRunSnapshot>
                        {
                            new StairRunSnapshot { RunId = 2001, StairId = 202, ActualRunWidthCm = 110, RiserHeightCm = 17.0, TreadDepthCm = 24.0, ActualRisers = 12, ActualTreads = 11, FlightHeightCm = 415 }
                        },
                        HeadroomSamples = new List<StairHeadroomSample>
                        {
                            new StairHeadroomSample { StairId = 202, StairLabel = "無障礙樓梯 GH", RunId = 2001, LocationLabel = "起點", MeasuredClearCm = 193.0, HitCategoryName = "結構構架", HitElementName = "B12 70x90" }
                        },
                        Railings = new List<StairRailingSnapshot>
                        {
                            new StairRailingSnapshot { RailingId = 2501, Name = "低矮欄杆", TopRailHeightCm = 70.0 }
                        }
                    },
                    // General stair with R=19.0 + comfort violation + no railing + <190 headroom
                    new StairElementSnapshot
                    {
                        StairId = 303,
                        Label = "一般梯 C (B1~1F)",
                        BaseLevel = "B1",
                        TopLevel = "1F",
                        IsAccessible = false,
                        Runs = new List<StairRunSnapshot>
                        {
                            new StairRunSnapshot { RunId = 3001, StairId = 303, ActualRunWidthCm = 125, RiserHeightCm = 19.5, TreadDepthCm = 28.0, ActualRisers = 10, ActualTreads = 9, FlightHeightCm = 195 }
                        },
                        HeadroomSamples = new List<StairHeadroomSample>
                        {
                            new StairHeadroomSample { StairId = 303, StairLabel = "一般梯 C", RunId = 3001, LocationLabel = "末段", MeasuredClearCm = 182.0, HitCategoryName = "樓梯", HitElementName = "上跑樓梯底板" }
                        }
                    }
                },
                StairViews = new List<StairViewAuditSnapshot>
                {
                    new StairViewAuditSnapshot
                    {
                        ViewId = 5001, ViewName = "DD 樓梯AB 1F", ViewKind = "FloorPlan", SheetNumber = "AR5-01A",
                        Scale = 50, TemplateName = "細設樓梯平面圖 1/50", IsDependent = false,
                        HasFormulaNote = true, HasRadiusNote = true, HasSpotElevation = true
                    },
                    new StairViewAuditSnapshot
                    {
                        ViewId = 5002, ViewName = "DD 樓梯GH 無障礙 1F", ViewKind = "FloorPlan", SheetNumber = "AR5-02A",
                        Scale = 100, TemplateName = "一般平面樣板", IsDependent = false,
                        HasAccessibleKeyword = true, HasFormulaNote = false, HasRadiusNote = false, HasSpotElevation = false, HasAccessible30Note = false
                    },
                    new StairViewAuditSnapshot
                    {
                        ViewId = 5003, ViewName = "DD 樓梯AB 剖面圖 - 從屬 1", ViewKind = "Section", SheetNumber = "AR5-01C",
                        Scale = 50, TemplateName = "細設樓梯剖面", IsDependent = true,
                        HasHeadroomNote = true, HasHandrailNote = true, HasConnectorNote = false
                    }
                }
            };

            StairAuditResult res = StairRuleEvaluator.Evaluate(snap, ar5);
            AssertTrue(res.Summary.StairCount == 3, "StairCount == 3");
            AssertTrue(res.Summary.RunCount == 3, "RunCount == 3");
            AssertTrue(res.Issues.Any(i => i.Code == "ST-01-RUN-WIDTH" && i.Severity == "BLOCKER"), "ST-01-RUN-WIDTH raised");
            AssertTrue(res.Issues.Any(i => i.Code == "ST-01-FLIGHT-HEIGHT" && i.Severity == "WARNING"), "ST-01-FLIGHT-HEIGHT raised");
            AssertTrue(res.Issues.Count(i => i.Code == "ST-02-RISER-TOO-HIGH") == 2, "Both accessible (17>16) and general (19.5>18) trigger ST-02-RISER-TOO-HIGH");
            AssertTrue(res.Issues.Any(i => i.Code == "ST-02-TREAD-TOO-NARROW"), "ST-02-TREAD-TOO-NARROW raised");
            AssertTrue(res.Issues.Any(i => i.Code == "ST-02-COMFORT-2R-PLUS-T"), "ST-02-COMFORT-2R-PLUS-T raised for 2*19.5+28=67 > 65");
            AssertTrue(res.Issues.Any(i => i.Code == "ST-03-HEADROOM-BLOCKER"), "ST-03-HEADROOM-BLOCKER raised for 182 < 190");
            AssertTrue(res.Issues.Any(i => i.Code == "ST-03-HEADROOM-TIGHT"), "ST-03-HEADROOM-TIGHT raised for 193 in [190,195)");
            AssertTrue(res.Issues.Any(i => i.Code == "ST-04-RAILING-LOW"), "ST-04-RAILING-LOW raised for 70 < 75");
            AssertTrue(res.Issues.Any(i => i.Code == "ST-04-NO-RAILING"), "ST-04-NO-RAILING INFO raised");
            AssertTrue(res.Issues.Any(i => i.Code == "ST-05-WRONG-SCALE"), "ST-05-WRONG-SCALE raised");
            AssertTrue(res.Issues.Any(i => i.Code == "ST-05-WRONG-TEMPLATE"), "ST-05-WRONG-TEMPLATE raised");
            AssertTrue(res.Issues.Any(i => i.Code == "ST-06-MISSING-ANNOTATIONS" && i.MeasuredValue.Contains("缺接圖標示")), "Dependent section missing connector flagged");
            AssertTrue(res.Issues.Any(i => i.Code == "ST-06-MISSING-ANNOTATIONS" && i.MeasuredValue.Contains("30cm")), "Accessible plan missing 30cm note flagged");
            AssertTrue(res.ViewRows.First(v => v.ViewId == 5001).Status == "PASS", "Compliant view 5001 is PASS");
            AssertTrue(res.Issues.All(i => !string.IsNullOrWhiteSpace(i.SpaceLocation) && !string.IsNullOrWhiteSpace(i.ElementName)), "All issues contain SpaceLocation and ElementName");

            // 3. Finish allowance & no 3D view checks
            var snapNo3d = new StairModelSnapshot
            {
                DocumentTitle = "Clean.rvt",
                Has3DViewForHeadroom = false,
                Stairs = new List<StairElementSnapshot> { snap.Stairs[1] }
            };
            StairAuditResult overrideRes = StairRuleEvaluator.Evaluate(snapNo3d, ar5, new StairAuditRunOptions { FinishAllowanceOverrideCm = 5.0 });
            AssertTrue(overrideRes.Issues.Any(i => i.Code == "ST-03-NO-3D-VIEW"), "No 3D view raises ST-03-NO-3D-VIEW");
            AssertTrue(overrideRes.Issues.Any(i => i.Code == "ST-03-HEADROOM-BLOCKER"), "193 - 5 = 188cm < 190 triggers BLOCKER");

            // 4. HTML Offline + XSS check
            string html = StairHtmlExporter.Render(res);
            AssertTrue(!html.Contains("http://") && !html.Contains("https://"), "HTML must be 100% offline with zero external URLs");
            AssertTrue(!html.Contains("<script>alert(1)</script>"), "HTML must XSS-escape raw <script> tags");
            AssertTrue(html.Contains("&lt;script&gt;alert(1)&lt;/script&gt;"), "HTML contains escaped title");

            // 5. XLSX ZIP / OOXML & live formula check
            string tempXlsx = Path.Combine(Path.GetTempPath(), $"stair_test_{Guid.NewGuid():N}.xlsx");
            try
            {
                StairXlsxExporter.Export(res, tempXlsx);
                AssertTrue(File.Exists(tempXlsx), "XLSX file written");

                bool foundComfortFormula = false;
                bool foundMinFormula = false;
                bool foundNetHeadroomFormula = false;

                using (var zip = ZipFile.OpenRead(tempXlsx))
                {
                    AssertTrue(zip.Entries.Any(e => e.FullName == "xl/workbook.xml"), "xl/workbook.xml exists");
                    foreach (ZipArchiveEntry entry in zip.Entries)
                    {
                        if (!entry.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) &&
                            !entry.FullName.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
                            continue;

                        using Stream s = entry.Open();
                        using var sr = new StreamReader(s, Encoding.UTF8);
                        string xml = sr.ReadToEnd();
                        XDocument.Parse(xml);

                        if (xml.Contains("2*E2+F2")) foundComfortFormula = true;
                        if (xml.Contains("MIN('02_梯段幾何檢核'!D2:D")) foundMinFormula = true;
                        if (xml.Contains("D2-E2")) foundNetHeadroomFormula = true;
                    }
                }

                AssertTrue(foundComfortFormula, "XLSX contains live <f>2*E2+F2</f> formula");
                AssertTrue(foundMinFormula, "XLSX contains live MIN('02_梯段幾何檢核'!...) formula");
                AssertTrue(foundNetHeadroomFormula, "XLSX contains live D2-E2 net headroom formula");
            }
            finally
            {
                if (File.Exists(tempXlsx)) File.Delete(tempXlsx);
            }

            Console.WriteLine($"ALL {_assertions} STAIR DOTNET ASSERTIONS PASSED.");
            return 0;
        }
    }
}
