using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using Autodesk.Revit.UI;
using StairDetailStudio.Models;
using StairDetailStudio.RevitBridge;

namespace StairDetailStudio.UI
{
    public partial class StairAnnotationWizardWindow : Window
    {
        private readonly StairExternalEventHandler _handler;
        private readonly ExternalEvent _event;
        private List<StairViewChoice> _choices = new List<StairViewChoice>();

        public StairAnnotationWizardWindow(StairExternalEventHandler handler, ExternalEvent externalEvent)
        {
            InitializeComponent();
            _handler = handler;
            _event = externalEvent;
            Loaded += (_, __) => LoadPreflight();
        }

        private void ReloadViewsBtn_Click(object sender, RoutedEventArgs e) => LoadPreflight();

        private void LoadPreflight()
        {
            string rf = App.ResolveDefaultRulesFile();
            StairRules rules = !string.IsNullOrWhiteSpace(rf) && File.Exists(rf)
                ? StairRules.LoadFromFile(rf)
                : new StairRules();

            RadiusCmBox.Text = rules.CodeLimits.DefaultTurningRadiusCm.ToString("F0", CultureInfo.InvariantCulture);
            ExecuteBtn.IsEnabled = false;

            _handler.RequestAnnotationPreflight(rules, (pre, err) =>
            {
                Dispatcher.Invoke(() =>
                {
                    ExecuteBtn.IsEnabled = true;
                    if (!string.IsNullOrWhiteSpace(err) || pre == null)
                    {
                        StyleInfoText.Text = "載入失敗：" + (err ?? "");
                        return;
                    }

                    StyleInfoText.Text = $"文件：{pre.DocumentTitle} | 尺寸：{pre.ResolvedLinearDimType} | 高程：{pre.ResolvedSpotElevType}";
                    _choices = pre.CandidateViews ?? new List<StairViewChoice>();
                    ViewsListBox.ItemsSource = _choices;
                });
            });
            _event.Raise();
        }

        private void SelectAllBtn_Click(object sender, RoutedEventArgs e)
        {
            foreach (StairViewChoice c in _choices) c.IsSelected = true;
            ViewsListBox.Items.Refresh();
        }

        private void ClearAllBtn_Click(object sender, RoutedEventArgs e)
        {
            foreach (StairViewChoice c in _choices) c.IsSelected = false;
            ViewsListBox.Items.Refresh();
        }

        private void ExecuteBtn_Click(object sender, RoutedEventArgs e)
        {
            List<long> ids = _choices.Where(c => c.IsSelected).Select(c => c.ViewId).ToList();
            if (ids.Count == 0)
            {
                MessageBox.Show("請至少勾選一張樓梯詳圖視圖。", "標註輔助生成", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (!double.TryParse(RadiusCmBox.Text, NumberStyles.Any, CultureInfo.InvariantCulture, out double radiusCm) || radiusCm <= 10)
            {
                radiusCm = 220.0;
            }

            var opt = new StairAnnotationOptions
            {
                RulesFilePath = App.ResolveDefaultRulesFile(),
                SelectedViewIds = ids,
                AddStairsPath = StairsPathCheck.IsChecked == true,
                AddPlanTreadFormulaAndWidth = FormulaWidthCheck.IsChecked == true,
                AddLandingTurningRadius = TurningRadiusCheck.IsChecked == true,
                TurningRadiusCm = radiusCm,
                AddLandingSpotElevations = SpotElevCheck.IsChecked == true,
                AddAccessible30CmExtension = Accessible30Check.IsChecked == true,
                AddSectionStepNumbersAndRT = SectionStepRTCheck.IsChecked == true,
                AddSectionHeadroomRayLines = SectionHeadroomDimCheck.IsChecked == true,
                AddSectionStepRTLinearDims = SectionStepRTCheck.IsChecked == true,
                AddSectionNativeTreadNumbers = SectionTreadNumCheck.IsChecked == true,
                AddSectionHeadroomLinearDims = SectionHeadroomDimCheck.IsChecked == true,
                AddSectionHandrailLinearDims = SectionHandrailDimCheck.IsChecked == true,
                AddSectionFloorHeightChain = SectionFloorChainCheck.IsChecked == true,
                AddSectionOccludedTreadDashedLines = DashedTreadCheck.IsChecked == true
            };

            ExecuteBtn.IsEnabled = false;
            LogBox.Text = $"開始為 {ids.Count} 張樓梯詳圖視圖生成標準標註與符號...\n";

            _handler.RequestExecuteAnnotation(opt, res =>
            {
                Dispatcher.Invoke(() =>
                {
                    ExecuteBtn.IsEnabled = true;
                    if (!res.Succeeded)
                    {
                        LogBox.AppendText($"[失敗] {res.ErrorMessage}\n");
                        MessageBox.Show(res.ErrorMessage, "標註生成失敗", MessageBoxButton.OK, MessageBoxImage.Error);
                        return;
                    }

                    foreach (string line in res.Logs)
                    {
                        LogBox.AppendText($"• {line}\n");
                    }
                    LogBox.AppendText("=== 標註生成完成 ===\n");
                });
            });
            _event.Raise();
        }

        private void CloseBtn_Click(object sender, RoutedEventArgs e) => Close();
    }
}
