using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Autodesk.Revit.UI;
using StairDetailStudio.Models;
using StairDetailStudio.RevitBridge;

namespace StairDetailStudio.UI
{
    public partial class StairViewBuilderWindow : Window
    {
        private readonly StairExternalEventHandler _handler;
        private readonly ExternalEvent _event;

        public StairViewBuilderWindow(StairExternalEventHandler handler, ExternalEvent externalEvent)
        {
            InitializeComponent();
            _handler = handler;
            _event = externalEvent;
            RulesPathText.Text = App.ResolveDefaultRulesFile();
            Loaded += (_, __) => LoadPreflight();
        }

        private void RefreshBtn_Click(object sender, RoutedEventArgs e) => LoadPreflight();

        private void LoadPreflight()
        {
            string rf = RulesPathText.Text;
            StairRules rules = !string.IsNullOrWhiteSpace(rf) && File.Exists(rf)
                ? StairRules.LoadFromFile(rf)
                : new StairRules();

            ExecuteBtn.IsEnabled = false;
            _handler.RequestViewBuilderPreflight(rules, (pre, err) =>
            {
                Dispatcher.Invoke(() =>
                {
                    ExecuteBtn.IsEnabled = true;
                    if (!string.IsNullOrWhiteSpace(err) || pre == null)
                    {
                        DocInfoText.Text = "讀取模型前置失敗：" + (err ?? "");
                        return;
                    }

                    DocInfoText.Text = $"文件：{pre.DocumentTitle} | 偵測 {pre.Stairs.Count} 座樓梯、{pre.PlanTemplates.Count} 平面樣板、{pre.SectionTemplates.Count} 剖面樣板、{pre.TitleBlocks.Count} 圖框";
                    StairsCombo.ItemsSource = pre.Stairs;
                    if (pre.Stairs.Count > 0) StairsCombo.SelectedIndex = 0;

                    PlanTemplateCombo.ItemsSource = pre.PlanTemplates;
                    if (pre.PlanTemplates.Count > 0) PlanTemplateCombo.SelectedIndex = 0;

                    SectionTemplateCombo.ItemsSource = pre.SectionTemplates;
                    if (pre.SectionTemplates.Count > 0) SectionTemplateCombo.SelectedIndex = 0;

                    TitleBlockCombo.ItemsSource = pre.TitleBlocks;
                    if (pre.TitleBlocks.Count > 0) TitleBlockCombo.SelectedIndex = 0;
                });
            });
            _event.Raise();
        }

        private void StairsCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (StairsCombo.SelectedItem is StairSelectionItem item)
            {
                IsAccessibleCheck.IsChecked = item.IsAccessible;
            }
        }

        private void ExecuteBtn_Click(object sender, RoutedEventArgs e)
        {
            var selectedStair = StairsCombo.SelectedItem as StairSelectionItem;
            if (selectedStair == null)
            {
                MessageBox.Show("模型中未選取任何樓梯元件。", "樓梯建圖精靈", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var opt = new StairViewBuilderOptions
            {
                RulesFilePath = RulesPathText.Text,
                SelectedStairId = selectedStair.StairId,
                StairCode = StairCodeBox.Text,
                IsAccessibleStair = IsAccessibleCheck.IsChecked == true,
                PlanTemplateId = (PlanTemplateCombo.SelectedItem as NamedIdChoice)?.Id ?? -1,
                SectionTemplateId = (SectionTemplateCombo.SelectedItem as NamedIdChoice)?.Id ?? -1,
                CreateFloorPlans = CreatePlansCheck.IsChecked == true,
                CreateSectionView = CreateSectionCheck.IsChecked == true,
                SplitSectionIntoDependentViews = SplitDependentCheck.IsChecked == true,
                CreateA1Sheets = CreateSheetsCheck.IsChecked == true,
                TitleBlockId = (TitleBlockCombo.SelectedItem as NamedIdChoice)?.Id ?? -1,
                PlanSheetNumber = PlanSheetNoBox.Text,
                SectionSheetNumber = SectionSheetNoBox.Text
            };

            ExecuteBtn.IsEnabled = false;
            LogBox.Text = "正在執行 Revit Transaction 建立 1:50 詳圖視圖與 A1 圖紙排版...\n";

            _handler.RequestExecuteViewBuilder(opt, res =>
            {
                Dispatcher.Invoke(() =>
                {
                    ExecuteBtn.IsEnabled = true;
                    if (!res.Succeeded)
                    {
                        LogBox.AppendText($"[失敗] {res.ErrorMessage}\n");
                        MessageBox.Show(res.ErrorMessage, "建圖失敗", MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }

                    foreach (string line in res.Logs)
                    {
                        LogBox.AppendText($"• {line}\n");
                    }
                    LogBox.AppendText("=== 建立完成 ===\n");
                });
            });
            _event.Raise();
        }

        private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();
    }
}
