using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Autodesk.Revit.UI;
using Microsoft.Win32;
using StairDetailStudio.Engine;
using StairDetailStudio.Models;
using StairDetailStudio.RevitBridge;

namespace StairDetailStudio.UI
{
    public partial class StairAuditWindow : Window
    {
        private readonly StairExternalEventHandler _handler;
        private readonly ExternalEvent _event;
        private StairAuditResult _lastResult;

        private class RulePresetChoice
        {
            public string DisplayName { get; set; }
            public string FullPath { get; set; }
        }

        public StairAuditWindow(StairExternalEventHandler handler, ExternalEvent externalEvent)
        {
            InitializeComponent();
            _handler = handler;
            _event = externalEvent;
            LoadRulesCombo();
        }

        private void LoadRulesCombo()
        {
            string dir = App.ResolveRulesDirectory();
            var items = new List<RulePresetChoice>();
            if (Directory.Exists(dir))
            {
                foreach (string file in Directory.GetFiles(dir, "*.json")
                    .OrderBy(f => f.EndsWith(".template.json", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                    .ThenBy(f => f))
                {
                    string display = Path.GetFileName(file);
                    try
                    {
                        StairRules parsed = StairRules.LoadFromFile(file);
                        if (!string.IsNullOrWhiteSpace(parsed.ProfileName))
                            display = $"{parsed.ProfileName} ({Path.GetFileName(file)})";
                    }
                    catch { }
                    items.Add(new RulePresetChoice
                    {
                        DisplayName = display,
                        FullPath = file
                    });
                }
            }
            RulesCombo.ItemsSource = items;
            if (items.Count > 0)
            {
                RulePresetChoice preferred = items.FirstOrDefault(x => x.FullPath.IndexOf("tw-stair-dd-ar5", StringComparison.OrdinalIgnoreCase) >= 0)
                    ?? items.FirstOrDefault(x => !x.FullPath.EndsWith(".template.json", StringComparison.OrdinalIgnoreCase))
                    ?? items[0];
                RulesCombo.SelectedItem = preferred;
            }
        }

        private void BrowseRulesBtn_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Filter = "Stair Rules JSON (*.json)|*.json",
                InitialDirectory = App.ResolveRulesDirectory()
            };
            if (dlg.ShowDialog() == true)
            {
                var items = (RulesCombo.ItemsSource as List<RulePresetChoice>) ?? new List<RulePresetChoice>();
                RulePresetChoice existing = items.FirstOrDefault(x => string.Equals(x.FullPath, dlg.FileName, StringComparison.OrdinalIgnoreCase));
                if (existing == null)
                {
                    existing = new RulePresetChoice { DisplayName = Path.GetFileName(dlg.FileName), FullPath = dlg.FileName };
                    items.Insert(0, existing);
                    RulesCombo.ItemsSource = null;
                    RulesCombo.ItemsSource = items;
                }
                RulesCombo.SelectedItem = existing;
            }
        }

        private void RunAuditBtn_Click(object sender, RoutedEventArgs e)
        {
            string path = (RulesCombo.SelectedItem as RulePresetChoice)?.FullPath ?? App.ResolveDefaultRulesFile();
            double? finishOverride = TryParseNullableDouble(FinishAllowanceBox.Text);
            double? widthOverride = TryParseNullableDouble(MinWidthBox.Text);

            RunAuditBtn.IsEnabled = false;
            StatusText.Text = "正在掃描樓梯梯段、扶手與 3D 梁下／上跑淨高射線...";

            var opts = new StairAuditRunOptions
            {
                RulesFilePath = path,
                FinishAllowanceOverrideCm = finishOverride,
                MinWidthOverrideCm = widthOverride
            };

            _handler.RequestAudit(opts, (res, err) =>
            {
                Dispatcher.Invoke(() =>
                {
                    RunAuditBtn.IsEnabled = true;
                    if (!string.IsNullOrWhiteSpace(err) || res == null)
                    {
                        StatusText.Text = "檢核失敗：" + (err ?? "未知錯誤");
                        MessageBox.Show(StatusText.Text, "樓梯詳圖 QA", MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }

                    _lastResult = res;
                    BindResult(res);
                });
            });

            _event.Raise();
        }

        private void BindResult(StairAuditResult res)
        {
            SubtitleText.Text = $"文件：{res.Meta.DocumentTitle}  |  規則：{res.Meta.ProfileName}  |  耗時 {res.Meta.ElapsedMs} ms";
            KpiStairRun.Text = $"{res.Summary.StairCount} / {res.Summary.RunCount}";
            KpiMinWidth.Text = res.Summary.MinActualWidthCm > 0 ? $"{res.Summary.MinActualWidthCm:F1} cm" : "-";
            KpiMaxRiser.Text = res.Summary.MaxRiserCm > 0 ? $"{res.Summary.MaxRiserCm:F2} cm" : "-";
            KpiMinHeadroom.Text = res.Summary.MinHeadroomCm > 0 ? $"{res.Summary.MinHeadroomCm:F1} cm" : "-";
            KpiIssues.Text = $"{res.Summary.BlockerCount} / {res.Summary.WarningCount}";

            IssuesGrid.ItemsSource = res.Issues;
            RunsGrid.ItemsSource = res.RunRows;
            HeadroomGrid.ItemsSource = res.HeadroomRows;
            ViewsGrid.ItemsSource = res.ViewRows;

            bool hasData = res.Meta != null;
            ExportHtmlBtn.IsEnabled = hasData;
            ExportXlsxBtn.IsEnabled = hasData;
            ZoomBtn.IsEnabled = res.Issues.Count > 0;
            PublishToSuiteBus(res);

            StatusText.Text = $"完成檢核：共 {res.Summary.StairCount} 座樓梯、{res.Summary.RunCount} 梯段、{res.Summary.StairViewCount} 張詳圖；BLOCKER {res.Summary.BlockerCount} / WARNING {res.Summary.WarningCount}。";
        }

        private static void PublishToSuiteBus(StairAuditResult res)
        {
            if (res == null) return;
            try
            {
                string proj = res.Meta?.DocumentTitle ?? "Untitled";
                string safe = System.Text.RegularExpressions.Regex.Replace(proj, @"[\\/:*?""<>|]+", "_");
                if (safe.Length > 60) safe = safe.Substring(0, 60);
                string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ArchQASuite", "runs", safe);
                System.IO.Directory.CreateDirectory(dir);
                var payload = new
                {
                    moduleId = "stair-detail",
                    moduleTitle = "樓梯法規與淨高 QA",
                    projectName = proj,
                    generatedAt = res.Meta?.GeneratedAt ?? DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"),
                    blockerCount = res.Summary?.BlockerCount ?? 0,
                    warningCount = res.Summary?.WarningCount ?? 0,
                    passSummary = string.Format("{0} 座梯／{1} 梯段｜最小淨高 {2:F1} cm｜詳圖 {3} 張",
                        res.Summary?.StairCount ?? 0,
                        res.Summary?.RunCount ?? 0,
                        res.Summary?.MinHeadroomCm ?? 0,
                        res.Summary?.StairViewCount ?? 0),
                    issues = (res.Issues ?? new System.Collections.Generic.List<StairIssueItem>())
                        .Where(i => string.Equals(i.Severity, "BLOCKER", StringComparison.OrdinalIgnoreCase) || string.Equals(i.Severity, "WARNING", StringComparison.OrdinalIgnoreCase))
                        .Select(i => new
                        {
                            severity = (i.Severity ?? "WARNING").ToUpperInvariant(),
                            location = string.IsNullOrWhiteSpace(i.SpaceLocation) ? (i.TargetName ?? "") : i.SpaceLocation,
                            target = i.ElementName ?? i.TargetName ?? "",
                            summary = i.Message ?? "",
                            action = i.Suggestion ?? ""
                        }).ToList()
                };
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "stair-detail.summary.json"), Newtonsoft.Json.JsonConvert.SerializeObject(payload, Newtonsoft.Json.Formatting.Indented), System.Text.Encoding.UTF8);
            }
            catch { }
        }

        private void ZoomBtn_Click(object sender, RoutedEventArgs e) => ZoomSelected();

        private void IssuesGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e) => ZoomSelected();

        private void ZoomSelected()
        {
            if (!(IssuesGrid.SelectedItem is StairIssueItem item))
            {
                StatusText.Text = "請先於「待修正問題清單」選取一列。";
                return;
            }
            _handler.RequestZoomToIssue(item, msg => Dispatcher.Invoke(() => StatusText.Text = msg));
            _event.Raise();
        }

        private void ExportHtmlBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_lastResult == null) return;
            var dlg = new SaveFileDialog
            {
                Filter = "HTML Dashboard (*.html)|*.html",
                FileName = $"StairDetailQA_{DateTime.Now:yyyyMMdd_HHmm}.html"
            };
            if (dlg.ShowDialog() == true)
            {
                StairHtmlExporter.Export(_lastResult, dlg.FileName);
                App.LastHtmlReportPath = dlg.FileName;
                StatusText.Text = $"已匯出離線 HTML 儀表板：{dlg.FileName}";
                Process.Start(new ProcessStartInfo { FileName = dlg.FileName, UseShellExecute = true });
            }
        }

        private void ExportXlsxBtn_Click(object sender, RoutedEventArgs e)
        {
            if (_lastResult == null) return;
            var dlg = new SaveFileDialog
            {
                Filter = "Excel Workbook (*.xlsx)|*.xlsx",
                FileName = $"StairDetailQA_SignOff_{DateTime.Now:yyyyMMdd_HHmm}.xlsx"
            };
            if (dlg.ShowDialog() == true)
            {
                StairXlsxExporter.Export(_lastResult, dlg.FileName);
                StatusText.Text = $"已匯出 Excel 簽核追蹤表：{dlg.FileName}";
                Process.Start(new ProcessStartInfo { FileName = dlg.FileName, UseShellExecute = true });
            }
        }

        private static double? TryParseNullableDouble(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            if (double.TryParse(s.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out double v))
                return v;
            return null;
        }
    }
}
