using System;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using StairDetailStudio.UI;

namespace StairDetailStudio.Commands
{
    [Transaction(TransactionMode.Manual)]
    public class OpenAuditWindowCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                if (App.AuditWindow != null && App.AuditWindow.IsLoaded)
                {
                    App.AuditWindow.Activate();
                    return Result.Succeeded;
                }

                var win = new StairAuditWindow(App.SharedHandler, App.SharedEvent);
                new WindowInteropHelper(win).Owner = commandData.Application.MainWindowHandle;
                App.AuditWindow = win;
                win.Closed += (_, __) => { if (ReferenceEquals(App.AuditWindow, win)) App.AuditWindow = null; };
                win.Show();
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
