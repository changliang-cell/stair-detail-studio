using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using StairDetailStudio.Models;

namespace StairDetailStudio.Engine
{
    public static class StairXlsxExporter
    {
        private sealed class XlsxFormulaCell
        {
            public string Formula { get; }
            public double CachedValue { get; }
            public int StyleIndex { get; }
            public XlsxFormulaCell(string formula, double cachedValue, int styleIndex = 6)
            { Formula = formula ?? ""; CachedValue = cachedValue; StyleIndex = styleIndex; }
        }
        private sealed class XlsxStyledNumber
        {
            public double Value { get; }
            public int StyleIndex { get; }
            public XlsxStyledNumber(double value, int styleIndex = 6) { Value = value; StyleIndex = styleIndex; }
        }
        private sealed class ColumnSpec
        {
            public string Header { get; }
            public int Width { get; }
            public ColumnSpec(string h, int w) { Header = h; Width = w; }
        }
        private sealed class SheetSpec
        {
            public string Name { get; set; } = "";
            public string SafeName { get; set; } = "";
            public List<ColumnSpec> Columns { get; set; } = new List<ColumnSpec>();
            public List<object[]> Rows { get; set; } = new List<object[]>();
            public int? RowSeverityColIndex { get; set; }
            public bool EnableAutoFilter { get; set; } = true;
        }

        private static string SanitizeFormulaText(string s) => string.IsNullOrEmpty(s) ? "" : s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        private static string SanitizeXmlText(object val)
        {
            if (val == null) return "";
            string s = Convert.ToString(val, CultureInfo.InvariantCulture) ?? "";
            StringBuilder sb = new StringBuilder(s.Length);
            foreach (char ch in s)
            {
                if (ch == '\r' || (ch < 0x20 && ch != '\n' && ch != '\t')) continue;
                if (ch == '&') sb.Append("&amp;"); else if (ch == '<') sb.Append("&lt;"); else if (ch == '>') sb.Append("&gt;");
                else if (ch == '"') sb.Append("&quot;"); else if (ch == '\'') sb.Append("&apos;"); else sb.Append(ch);
            }
            return sb.ToString();
        }
        private static string SanitizeSheetName(string name, HashSet<string> used)
        {
            string c = string.IsNullOrWhiteSpace(name) ? "Sheet" : name;
            StringBuilder sb = new StringBuilder();
            foreach (char ch in c) sb.Append((ch < 0x20 || ch == ':' || ch == '\\' || ch == '/' || ch == '?' || ch == '*' || ch == '[' || ch == ']') ? '_' : ch);
            string clean = sb.ToString().Trim();
            if (clean.Length == 0) clean = "Sheet";
            if (clean.Length > 31) clean = clean.Substring(0, 31);
            string cand = clean; int i = 1;
            while (used.Contains(cand)) { string suf = "_" + i++; cand = clean.Substring(0, Math.Min(clean.Length, 31 - suf.Length)) + suf; }
            used.Add(cand); return cand;
        }
        private static string ColLetter(int n0) { int n = n0 + 1; string s = ""; while (n > 0) { int r = (n - 1) % 26; s = (char)('A' + r) + s; n = (n - 1) / 26; } return s; }
        private static int ResolveSev(object v)
        {
            string s = Convert.ToString(v, CultureInfo.InvariantCulture)?.Trim().ToUpperInvariant() ?? "";
            if (s == "BLOCKER") return 2; if (s == "WARNING") return 3; if (s == "INFO") return 4; if (s == "PASS") return 5; return 0;
        }

        public static void Export(StairAuditResult result, string filePath)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            WriteWorkbook(filePath, BuildSheets(result));
        }

        private static List<SheetSpec> BuildSheets(StairAuditResult res)
        {
            StairAuditMeta m = res.Meta ?? new StairAuditMeta();
            StairAuditSummary s = res.Summary ?? new StairAuditSummary();
            List<StairRunCheckRow> runs = res.RunRows ?? new List<StairRunCheckRow>();
            List<StairHeadroomCheckRow> hrs = res.HeadroomRows ?? new List<StairHeadroomCheckRow>();

            SheetSpec s1 = new SheetSpec
            {
                Name = "01_樓梯總覽摘要",
                EnableAutoFilter = false,
                Columns = new List<ColumnSpec> { new ColumnSpec("檢核指標", 26), new ColumnSpec("數值", 22), new ColumnSpec("說明", 46) },
                Rows = new List<object[]>
                {
                    new object[] { "專案名稱", m.DocumentTitle, "目前模型" },
                    new object[] { "規則標準", m.ProfileName, "建技規 §33-36 & AR5/A5 1:50 標準" },
                    new object[] { "樓梯 / 梯段總數", $"{s.StairCount} / {s.RunCount}", "實寬依 ActualRunWidth 讀取" },
                    new object[] { "最小梯段淨寬 (cm)", runs.Count > 0 ? (object)new XlsxFormulaCell($"MIN('02_梯段幾何檢核'!D2:D{runs.Count + 1})", s.MinActualWidthCm, 6) : s.MinActualWidthCm, "建技規 §33" },
                    new object[] { "最不利 3D 淨高 (cm)", hrs.Count > 0 ? (object)new XlsxFormulaCell($"MIN('03_3D淨高穿測明細'!F2:F{hrs.Count + 1})", s.MinHeadroomCm, 6) : s.MinHeadroomCm, "建技規 §35 (>= 190 cm)" },
                    new object[] { "BLOCKER / WARNING / INFO", $"{s.BlockerCount} / {s.WarningCount} / {s.InfoCount}", "禁止發圖項 / 需複核項" }
                }
            };

            List<object[]> r2 = new List<object[]>();
            for (int i = 0; i < runs.Count; i++)
            {
                StairRunCheckRow x = runs[i];
                int r = i + 2;
                r2.Add(new object[]
                {
                    x.StairLabel, x.RunId, x.Kind,
                    new XlsxStyledNumber(x.ActualWidthCm, 6),
                    new XlsxStyledNumber(x.RiserCm, 6),
                    new XlsxStyledNumber(x.TreadCm, 6),
                    new XlsxFormulaCell($"2*E{r}+F{r}", x.Comfort2RPlusTCm, 6),
                    new XlsxStyledNumber(x.FlightHeightCm, 6),
                    x.RiserCount, x.FormulaText, x.Status, x.SpaceLocation
                });
            }
            SheetSpec s2 = new SheetSpec
            {
                Name = "02_梯段幾何檢核",
                RowSeverityColIndex = 10,
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("樓梯名稱", 18), new ColumnSpec("RunId", 12), new ColumnSpec("梯種", 12),
                    new ColumnSpec("實寬(cm)", 12), new ColumnSpec("級高R(cm)", 12), new ColumnSpec("級深T(cm)", 12),
                    new ColumnSpec("2R+T(cm)", 12), new ColumnSpec("跑高(cm)", 12), new ColumnSpec("級數", 9),
                    new ColumnSpec("平面踏步公式", 22), new ColumnSpec("判定", 11), new ColumnSpec("所在空間", 24)
                },
                Rows = r2
            };

            List<object[]> r3 = new List<object[]>();
            for (int i = 0; i < hrs.Count; i++)
            {
                StairHeadroomCheckRow h = hrs[i];
                int r = i + 2;
                r3.Add(new object[]
                {
                    h.StairLabel, h.LocationLabel, h.HitTarget,
                    new XlsxStyledNumber(h.MeasuredClearCm, 6),
                    new XlsxStyledNumber(h.FinishAllowanceCm, 6),
                    new XlsxFormulaCell($"D{r}-E{r}", h.NetClearCm, 6),
                    new XlsxStyledNumber(h.LimitCm, 6),
                    h.Status, h.SpaceLocation
                });
            }
            SheetSpec s3 = new SheetSpec
            {
                Name = "03_3D淨高穿測明細",
                RowSeverityColIndex = 7,
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("樓梯名稱", 18), new ColumnSpec("測點", 18), new ColumnSpec("撞擊上方構件", 26),
                    new ColumnSpec("射線實測(cm)", 14), new ColumnSpec("裝修餘裕(cm)", 14), new ColumnSpec("淨高(cm)", 13),
                    new ColumnSpec("法定門檻(cm)", 14), new ColumnSpec("判定", 11), new ColumnSpec("所在空間", 24)
                },
                Rows = r3
            };

            List<object[]> r4 = new List<object[]>();
            foreach (StairViewCheckRow v in (res.ViewRows ?? new List<StairViewCheckRow>()))
            {
                r4.Add(new object[] { v.ViewName, v.ViewKind, v.SheetNumber, "1:" + v.Scale, v.TemplateName, v.MissingItemsText, v.Status });
            }
            SheetSpec s4 = new SheetSpec
            {
                Name = "04_詳圖視圖與標註檢核",
                RowSeverityColIndex = 6,
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("視圖名稱", 24), new ColumnSpec("種類", 12), new ColumnSpec("圖號", 14),
                    new ColumnSpec("比例", 10), new ColumnSpec("視圖樣板", 22), new ColumnSpec("缺漏檢查項目", 36), new ColumnSpec("判定", 11)
                },
                Rows = r4
            };

            List<object[]> r5 = new List<object[]>();
            foreach (StairIssueItem iss in (res.Issues ?? new List<StairIssueItem>()))
            {
                r5.Add(new object[] { iss.Code, iss.Group, iss.Severity, iss.CodeArticle, iss.SpaceLocation, iss.ElementName, iss.ElementIdText, iss.MeasuredValue, iss.LimitValue, iss.Message, iss.Suggestion, "", "待處理" });
            }
            SheetSpec s5 = new SheetSpec
            {
                Name = "05_待修正簽核清單",
                RowSeverityColIndex = 2,
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("規則碼", 22), new ColumnSpec("群組", 8), new ColumnSpec("等級", 11),
                    new ColumnSpec("法規依據", 18), new ColumnSpec("所在空間", 24), new ColumnSpec("元件名稱", 26),
                    new ColumnSpec("ElementId", 14), new ColumnSpec("實測值", 16), new ColumnSpec("基準值", 16),
                    new ColumnSpec("異常說明", 42), new ColumnSpec("建議處置", 38), new ColumnSpec("責任人", 12), new ColumnSpec("狀態", 12)
                },
                Rows = r5
            };

            return new List<SheetSpec> { s1, s2, s3, s4, s5 };
        }

        private static void WriteWorkbook(string filePath, List<SheetSpec> sheets)
        {
            HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
            foreach (SheetSpec sh in sheets) sh.SafeName = SanitizeSheetName(sh.Name, used);

            List<string> sst = new List<string>();
            Dictionary<string, int> smap = new Dictionary<string, int>(StringComparer.Ordinal);
            int Intern(string str) { string c = SanitizeXmlText(str); if (smap.TryGetValue(c, out int ex)) return ex; int id = sst.Count; sst.Add(c); smap[c] = id; return id; }

            List<KeyValuePair<string, string>> sfiles = new List<KeyValuePair<string, string>>();
            for (int si = 0; si < sheets.Count; si++)
            {
                SheetSpec sh = sheets[si];
                int cc = Math.Max(sh.Columns.Count, 1);
                StringBuilder colsSb = new StringBuilder("<cols>");
                for (int i = 0; i < sh.Columns.Count; i++) colsSb.Append("<col min=\"").Append(i + 1).Append("\" max=\"").Append(i + 1).Append("\" width=\"").Append(sh.Columns[i].Width).Append("\" customWidth=\"1\"/>");
                colsSb.Append("</cols>");

                StringBuilder hdr = new StringBuilder("<row r=\"1\" ht=\"24\" customHeight=\"1\">");
                for (int ci = 0; ci < sh.Columns.Count; ci++) hdr.Append("<c r=\"").Append(ColLetter(ci)).Append("1\" t=\"s\" s=\"1\"><v>").Append(Intern(sh.Columns[ci].Header)).Append("</v></c>");
                hdr.Append("</row>");

                StringBuilder body = new StringBuilder();
                for (int ri = 0; ri < sh.Rows.Count; ri++)
                {
                    object[] row = sh.Rows[ri]; int er = ri + 2;
                    int sev = (sh.RowSeverityColIndex.HasValue && sh.RowSeverityColIndex.Value < row.Length) ? ResolveSev(row[sh.RowSeverityColIndex.Value]) : 0;
                    body.Append("<row r=\"").Append(er).Append("\">");
                    for (int ci = 0; ci < sh.Columns.Count; ci++)
                    {
                        string rc = ColLetter(ci) + er; object v = ci < row.Length ? row[ci] : "";
                        if (v is XlsxFormulaCell fc) body.Append("<c r=\"").Append(rc).Append("\" s=\"").Append(fc.StyleIndex).Append("\"><f>").Append(SanitizeFormulaText(fc.Formula)).Append("</f><v>").Append(fc.CachedValue.ToString(CultureInfo.InvariantCulture)).Append("</v></c>");
                        else if (v is XlsxStyledNumber sn) body.Append("<c r=\"").Append(rc).Append("\" s=\"").Append(sn.StyleIndex).Append("\"><v>").Append(sn.Value.ToString(CultureInfo.InvariantCulture)).Append("</v></c>");
                        else if (v is int ii) body.Append("<c r=\"").Append(rc).Append("\" s=\"0\"><v>").Append(ii.ToString(CultureInfo.InvariantCulture)).Append("</v></c>");
                        else if (v is long ll) body.Append("<c r=\"").Append(rc).Append("\" s=\"0\"><v>").Append(ll.ToString(CultureInfo.InvariantCulture)).Append("</v></c>");
                        else if (v is double dd && !double.IsNaN(dd) && !double.IsInfinity(dd)) body.Append("<c r=\"").Append(rc).Append("\" s=\"6\"><v>").Append(dd.ToString(CultureInfo.InvariantCulture)).Append("</v></c>");
                        else { int st = (sh.RowSeverityColIndex.HasValue && ci == sh.RowSeverityColIndex.Value && sev != 0) ? sev : 0; body.Append("<c r=\"").Append(rc).Append("\" t=\"s\" s=\"").Append(st).Append("\"><v>").Append(Intern(v?.ToString() ?? "")).Append("</v></c>"); }
                    }
                    body.Append("</row>");
                }

                string af = sh.EnableAutoFilter && sh.Columns.Count > 0 ? "<autoFilter ref=\"A1:" + ColLetter(cc - 1) + (sh.Rows.Count + 1) + "\"/>" : "";
                string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">\n  <sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews>\n  <sheetFormatPr defaultRowHeight=\"20\"/>\n  " + colsSb + "\n  <sheetData>" + hdr + body + "</sheetData>\n  " + af + "\n</worksheet>";
                sfiles.Add(new KeyValuePair<string, string>("xl/worksheets/sheet" + (si + 1) + ".xml", xml));
            }

            StringBuilder sstSb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" count=\"" + sst.Count + "\" uniqueCount=\"" + sst.Count + "\">\n");
            foreach (string x in sst) sstSb.Append("  <si><t xml:space=\"preserve\">").Append(x).Append("</t></si>\n");
            sstSb.Append("</sst>");

            const string stylesXml = @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?><styleSheet xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main""><fonts count=""6""><font><sz val=""10""/><name val=""Microsoft JhengHei""/></font><font><b/><sz val=""10""/><color rgb=""FFFFFFFF""/><name val=""Microsoft JhengHei""/></font><font><b/><sz val=""10""/><color rgb=""FF991B1B""/><name val=""Microsoft JhengHei""/></font><font><b/><sz val=""10""/><color rgb=""FF92400E""/><name val=""Microsoft JhengHei""/></font><font><b/><sz val=""10""/><color rgb=""FF1E40AF""/><name val=""Microsoft JhengHei""/></font><font><b/><sz val=""10""/><color rgb=""FF166534""/><name val=""Microsoft JhengHei""/></font></fonts><fills count=""7""><fill><patternFill patternType=""none""/></fill><fill><patternFill patternType=""gray125""/></fill><fill><patternFill patternType=""solid""><fgColor rgb=""FF312E81""/></patternFill></fill><fill><patternFill patternType=""solid""><fgColor rgb=""FFFEE2E2""/></patternFill></fill><fill><patternFill patternType=""solid""><fgColor rgb=""FFFEF3C7""/></patternFill></fill><fill><patternFill patternType=""solid""><fgColor rgb=""FFDBEAFE""/></patternFill></fill><fill><patternFill patternType=""solid""><fgColor rgb=""FFDCFCE7""/></patternFill></fill></fills><borders count=""2""><border/><border><left style=""thin""><color rgb=""FFE2E8F0""/></left><right style=""thin""><color rgb=""FFE2E8F0""/></right><top style=""thin""><color rgb=""FFE2E8F0""/></top><bottom style=""thin""><color rgb=""FFE2E8F0""/></bottom></border></borders><cellStyleXfs count=""1""><xf numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0""/></cellStyleXfs><cellXfs count=""7""><xf numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""1"" xfId=""0"" applyBorder=""1"" applyAlignment=""1""><alignment vertical=""top"" wrapText=""1""/></xf><xf numFmtId=""0"" fontId=""1"" fillId=""2"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center"" wrapText=""1""/></xf><xf numFmtId=""0"" fontId=""2"" fillId=""3"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1""><alignment horizontal=""center"" vertical=""center""/></xf><xf numFmtId=""0"" fontId=""3"" fillId=""4"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1""><alignment horizontal=""center"" vertical=""center""/></xf><xf numFmtId=""0"" fontId=""4"" fillId=""5"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1""><alignment horizontal=""center"" vertical=""center""/></xf><xf numFmtId=""0"" fontId=""5"" fillId=""6"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1""><alignment horizontal=""center"" vertical=""center""/></xf><xf numFmtId=""4"" fontId=""0"" fillId=""0"" borderId=""1"" xfId=""0"" applyNumberFormat=""1"" applyBorder=""1""><alignment horizontal=""right"" vertical=""center""/></xf></cellXfs></styleSheet>";

            StringBuilder wbSb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/relationships\"><calcPr fullCalcOnLoad=\"1\"/><sheets>");
            for (int i = 0; i < sheets.Count; i++) wbSb.Append("<sheet name=\"").Append(SanitizeXmlText(sheets[i].SafeName)).Append("\" sheetId=\"").Append(i + 1).Append("\" r:id=\"rId").Append(i + 1).Append("\"/>");
            wbSb.Append("</sheets></workbook>");

            StringBuilder wr = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
            for (int i = 0; i < sheets.Count; i++) wr.Append("<Relationship Id=\"rId").Append(i + 1).Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/relationships/worksheet\" Target=\"worksheets/sheet").Append(i + 1).Append(".xml\"/>");
            wr.Append("<Relationship Id=\"rId").Append(sheets.Count + 1).Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/relationships/styles\" Target=\"styles.xml\"/>");
            wr.Append("<Relationship Id=\"rId").Append(sheets.Count + 2).Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/relationships/sharedStrings\" Target=\"sharedStrings.xml\"/></Relationships>");

            const string rr = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/relationships/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>";
            StringBuilder ct = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/><Override PartName=\"/xl/sharedStrings.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml\"/>");
            for (int i = 0; i < sheets.Count; i++) ct.Append("<Override PartName=\"/xl/worksheets/sheet").Append(i + 1).Append(".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
            ct.Append("</Types>");

            string dir = Path.GetDirectoryName(filePath); if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if (File.Exists(filePath)) File.Delete(filePath);
            Encoding enc = new UTF8Encoding(false);
            using (FileStream fs = new FileStream(filePath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create, false, enc))
            {
                void Add(string n, string t) { var e = zip.CreateEntry(n, CompressionLevel.Optimal); using (var st = e.Open()) using (var sw = new StreamWriter(st, enc)) sw.Write(t); }
                Add("[Content_Types].xml", ct.ToString()); Add("_rels/.rels", rr); Add("xl/workbook.xml", wbSb.ToString());
                Add("xl/_rels/workbook.xml.rels", wr.ToString()); Add("xl/styles.xml", stylesXml); Add("xl/sharedStrings.xml", sstSb.ToString());
                foreach (var kv in sfiles) Add(kv.Key, kv.Value);
            }
        }
    }
}
