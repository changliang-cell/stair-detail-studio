using System;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using StairDetailStudio.UI;

namespace StairDetailStudio.Commands
{
    [Transaction(TransactionMode.Manual)]
    public class OpenViewBuilderCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                if (App.ViewBuilderWindow != null && App.ViewBuilderWindow.IsLoaded)
                {
                    App.ViewBuilderWindow.Activate();
                    return Result.Succeeded;
                }

                var win = new StairViewBuilderWindow(App.SharedHandler, App.SharedEvent);
                new WindowInteropHelper(win).Owner = commandData.Application.MainWindowHandle;
                App.ViewBuilderWindow = win;
                win.Closed += (_, __) => { if (ReferenceEquals(App.ViewBuilderWindow, win)) App.ViewBuilderWindow = null; };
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
