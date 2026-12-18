using System;
using System.Windows.Interop;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using StairDetailStudio.UI;

namespace StairDetailStudio.Commands
{
    [Transaction(TransactionMode.Manual)]
    public class OpenAnnotationWizardCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                if (App.AnnotationWindow != null && App.AnnotationWindow.IsLoaded)
                {
                    App.AnnotationWindow.Activate();
                    return Result.Succeeded;
                }

                var win = new StairAnnotationWizardWindow(App.SharedHandler, App.SharedEvent);
                new WindowInteropHelper(win).Owner = commandData.Application.MainWindowHandle;
                App.AnnotationWindow = win;
                win.Closed += (_, __) => { if (ReferenceEquals(App.AnnotationWindow, win)) App.AnnotationWindow = null; };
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
