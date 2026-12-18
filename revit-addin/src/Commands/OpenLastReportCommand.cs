using System;
using System.Diagnostics;
using System.IO;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace StairDetailStudio.Commands
{
    [Transaction(TransactionMode.Manual)]
    public class OpenLastReportCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(App.LastHtmlReportPath) || !File.Exists(App.LastHtmlReportPath))
                {
                    TaskDialog.Show("樓梯詳圖 QA", "尚未匯出過離線 HTML 儀表板，請先執行檢核並按「匯出離線 HTML 儀表板」。");
                    return Result.Succeeded;
                }

                Process.Start(new ProcessStartInfo
                {
                    FileName = App.LastHtmlReportPath,
                    UseShellExecute = true
                });
                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return Result.Failed;
            }
        }
    }
}
