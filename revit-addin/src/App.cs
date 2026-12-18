using System;
using System.IO;
using System.Reflection;
using Autodesk.Revit.DB.Events;
using Autodesk.Revit.UI;
using StairDetailStudio.RevitBridge;
using StairDetailStudio.UI;

namespace StairDetailStudio
{
    public class App : IExternalApplication
    {
        public const string TabName = "樓梯詳圖 QA";

        public static StairExternalEventHandler SharedHandler { get; private set; }
        public static ExternalEvent SharedEvent { get; private set; }
        public static string LastHtmlReportPath { get; set; } = "";

        public static StairAuditWindow AuditWindow { get; set; }
        public static StairViewBuilderWindow ViewBuilderWindow { get; set; }
        public static StairAnnotationWizardWindow AnnotationWindow { get; set; }

        public Result OnStartup(UIControlledApplication application)
        {
            SharedHandler = new StairExternalEventHandler();
            SharedEvent = ExternalEvent.Create(SharedHandler);

            try
            {
                application.CreateRibbonTab(TabName);
            }
            catch
            {
                // Tab may already exist
            }

            RibbonPanel qaPanel = application.CreateRibbonPanel(TabName, "法規與圖面 QA");
            RibbonPanel buildPanel = application.CreateRibbonPanel(TabName, "詳圖建置與標註");
            string asmPath = Assembly.GetExecutingAssembly().Location;

            var btnAudit = new PushButtonData(
                "StairAuditBtn",
                "樓梯法規與\n圖面 QA",
                asmPath,
                "StairDetailStudio.Commands.OpenAuditWindowCommand")
            {
                ToolTip = "檢核建築技術規則 §33-§36、無障礙坡梯階規範、3D 淨高射線穿測 (>=190cm)、扶手高度與詳圖視圖標註。",
                Image = IconFactory.CreateAuditIcon(16),
                LargeImage = IconFactory.CreateAuditIcon(32)
            };
            qaPanel.AddItem(btnAudit);

            var btnRules = new PushButtonData(
                "StairRulesBtn",
                "規則檔\n資料夾",
                asmPath,
                "StairDetailStudio.Commands.OpenRulesFolderCommand")
            {
                ToolTip = "開啟專案規則 preset JSON 資料夾（AR5 細設樓梯 / A5 執照樓梯 / 專案覆寫模板）。",
                Image = IconFactory.CreateFolderIcon(16),
                LargeImage = IconFactory.CreateFolderIcon(32)
            };
            qaPanel.AddItem(btnRules);

            var btnReport = new PushButtonData(
                "StairLastReportBtn",
                "開啟上次\nHTML報告",
                asmPath,
                "StairDetailStudio.Commands.OpenLastReportCommand")
            {
                ToolTip = "於瀏覽器開啟最近一次匯出的離線樓梯檢核 HTML 儀表板。",
                Image = IconFactory.CreateReportIcon(16),
                LargeImage = IconFactory.CreateReportIcon(32)
            };
            qaPanel.AddItem(btnReport);

            var btnViewBuilder = new PushButtonData(
                "StairViewBuilderBtn",
                "一鍵建圖\n與A1排版",
                asmPath,
                "StairDetailStudio.Commands.OpenViewBuilderCommand")
            {
                ToolTip = "建立 1:50 平面/剖面詳圖、套用視圖樣板、超高拆分為從屬視圖與接 ①/②，並依四格順序排版至 A1 圖紙。",
                Image = IconFactory.CreateViewBuilderIcon(16),
                LargeImage = IconFactory.CreateViewBuilderIcon(32)
            };
            buildPanel.AddItem(btnViewBuilder);

            var btnAnno = new PushButtonData(
                "StairAnnoWizardBtn",
                "標準標註\n輔助生成",
                asmPath,
                "StairDetailStudio.Commands.OpenAnnotationWizardCommand")
            {
                ToolTip = "批次建立 StairsPath 上下方向箭頭、踏數算式、平台迴轉半徑 R=、定點高程、扶手 85cm 與剖面淨高/虛線標註。",
                Image = IconFactory.CreateAnnotationIcon(16),
                LargeImage = IconFactory.CreateAnnotationIcon(32)
            };
            buildPanel.AddItem(btnAnno);

            application.ControlledApplication.DocumentClosing += OnDocumentClosing;
            return Result.Succeeded;
        }

        public Result OnShutdown(UIControlledApplication application)
        {
            try
            {
                application.ControlledApplication.DocumentClosing -= OnDocumentClosing;
            }
            catch { }

            CloseAllWindows();
            return Result.Succeeded;
        }

        private static void OnDocumentClosing(object sender, DocumentClosingEventArgs e)
        {
            CloseAllWindows();
        }

        private static void CloseAllWindows()
        {
            try { AuditWindow?.Close(); AuditWindow = null; } catch { }
            try { ViewBuilderWindow?.Close(); ViewBuilderWindow = null; } catch { }
            try { AnnotationWindow?.Close(); AnnotationWindow = null; } catch { }
        }

        public static string ResolveRulesDirectory()
        {
            string asmDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "";
            string parentRules = Path.Combine(Directory.GetParent(asmDir)?.FullName ?? asmDir, "rules");
            if (Directory.Exists(parentRules)) return parentRules;

            string localRules = Path.Combine(asmDir, "rules");
            if (Directory.Exists(localRules)) return localRules;

            Directory.CreateDirectory(parentRules);
            return parentRules;
        }

        public static string ResolveDefaultRulesFile()
        {
            string dir = ResolveRulesDirectory();
            string ar5 = Path.Combine(dir, "tw-stair-dd-ar5.preset.json");
            if (File.Exists(ar5)) return ar5;

            string[] jsons = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.json") : Array.Empty<string>();
            return jsons.Length > 0 ? jsons[0] : "";
        }
    }
}
