using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using StairDetailStudio.Engine;
using StairDetailStudio.Models;

namespace StairDetailStudio.RevitBridge
{
    public enum StairEventRequestKind
    {
        None,
        RunAudit,
        ZoomToIssue,
        LoadViewBuilderPreflight,
        ExecuteViewBuilder,
        LoadAnnotationPreflight,
        ExecuteAnnotation
    }

    public class StairExternalEventHandler : IExternalEventHandler
    {
        private readonly object _sync = new object();
        private StairEventRequestKind _kind = StairEventRequestKind.None;

        private StairAuditRunOptions _auditOptions;
        private Action<StairAuditResult, string> _auditCallback;

        private StairIssueItem _zoomIssue;
        private Action<string> _statusCallback;

        private StairRules _preflightRules;
        private Action<StairViewBuilderPreflight, string> _vbPreflightCb;
        private StairViewBuilderOptions _vbOptions;
        private Action<StairExecutionResult> _vbExecCb;

        private Action<StairAnnotationPreflight, string> _annoPreflightCb;
        private StairAnnotationOptions _annoOptions;
        private Action<StairExecutionResult> _annoExecCb;

        public void RequestAudit(StairAuditRunOptions options, Action<StairAuditResult, string> callback)
        {
            lock (_sync)
            {
                _kind = StairEventRequestKind.RunAudit;
                _auditOptions = options ?? new StairAuditRunOptions();
                _auditCallback = callback;
            }
        }

        public void RequestZoomToIssue(StairIssueItem issue, Action<string> statusCallback)
        {
            lock (_sync)
            {
                _kind = StairEventRequestKind.ZoomToIssue;
                _zoomIssue = issue;
                _statusCallback = statusCallback;
            }
        }

        public void RequestViewBuilderPreflight(StairRules rules, Action<StairViewBuilderPreflight, string> callback)
        {
            lock (_sync)
            {
                _kind = StairEventRequestKind.LoadViewBuilderPreflight;
                _preflightRules = rules ?? new StairRules();
                _vbPreflightCb = callback;
            }
        }

        public void RequestExecuteViewBuilder(StairViewBuilderOptions options, Action<StairExecutionResult> callback)
        {
            lock (_sync)
            {
                _kind = StairEventRequestKind.ExecuteViewBuilder;
                _vbOptions = options ?? new StairViewBuilderOptions();
                _vbExecCb = callback;
            }
        }

        public void RequestAnnotationPreflight(StairRules rules, Action<StairAnnotationPreflight, string> callback)
        {
            lock (_sync)
            {
                _kind = StairEventRequestKind.LoadAnnotationPreflight;
                _preflightRules = rules ?? new StairRules();
                _annoPreflightCb = callback;
            }
        }

        public void RequestExecuteAnnotation(StairAnnotationOptions options, Action<StairExecutionResult> callback)
        {
            lock (_sync)
            {
                _kind = StairEventRequestKind.ExecuteAnnotation;
                _annoOptions = options ?? new StairAnnotationOptions();
                _annoExecCb = callback;
            }
        }

        public void Execute(UIApplication app)
        {
            StairEventRequestKind kind;
            StairAuditRunOptions auditOpt;
            Action<StairAuditResult, string> auditCb;
            StairIssueItem zoomItem;
            Action<string> statusCb;
            StairRules preRules;
            Action<StairViewBuilderPreflight, string> vbPreCb;
            StairViewBuilderOptions vbOpt;
            Action<StairExecutionResult> vbExecCb;
            Action<StairAnnotationPreflight, string> anPreCb;
            StairAnnotationOptions anOpt;
            Action<StairExecutionResult> anExecCb;

            lock (_sync)
            {
                kind = _kind;
                auditOpt = _auditOptions;
                auditCb = _auditCallback;
                zoomItem = _zoomIssue;
                statusCb = _statusCallback;
                preRules = _preflightRules;
                vbPreCb = _vbPreflightCb;
                vbOpt = _vbOptions;
                vbExecCb = _vbExecCb;
                anPreCb = _annoPreflightCb;
                anOpt = _annoOptions;
                anExecCb = _annoExecCb;
                _kind = StairEventRequestKind.None;
            }

            UIDocument uiDoc = app?.ActiveUIDocument;
            Document doc = uiDoc?.Document;

            if (doc == null)
            {
                string noDoc = "目前沒有開啟的 Revit 專案文件。";
                if (kind == StairEventRequestKind.RunAudit) auditCb?.Invoke(null, noDoc);
                else if (kind == StairEventRequestKind.LoadViewBuilderPreflight) vbPreCb?.Invoke(null, noDoc);
                else if (kind == StairEventRequestKind.ExecuteViewBuilder) vbExecCb?.Invoke(new StairExecutionResult { ErrorMessage = noDoc });
                else if (kind == StairEventRequestKind.LoadAnnotationPreflight) anPreCb?.Invoke(null, noDoc);
                else if (kind == StairEventRequestKind.ExecuteAnnotation) anExecCb?.Invoke(new StairExecutionResult { ErrorMessage = noDoc });
                else statusCb?.Invoke(noDoc);
                return;
            }

            try
            {
                switch (kind)
                {
                    case StairEventRequestKind.RunAudit:
                        StairRules rules = !string.IsNullOrWhiteSpace(auditOpt.RulesFilePath) && System.IO.File.Exists(auditOpt.RulesFilePath)
                            ? StairRules.LoadFromFile(auditOpt.RulesFilePath)
                            : new StairRules();
                        StairAuditResult res = StairAuditEngine.RunAudit(doc, rules, auditOpt);
                        auditCb?.Invoke(res, null);
                        break;

                    case StairEventRequestKind.ZoomToIssue:
                        HandleZoom(uiDoc, doc, zoomItem, statusCb);
                        break;

                    case StairEventRequestKind.LoadViewBuilderPreflight:
                        StairViewBuilderPreflight vbPre = StairViewBuilderEngine.GetPreflight(doc, preRules);
                        vbPreCb?.Invoke(vbPre, null);
                        break;

                    case StairEventRequestKind.ExecuteViewBuilder:
                        StairExecutionResult vbRes = StairViewBuilderEngine.Execute(doc, vbOpt);
                        vbExecCb?.Invoke(vbRes);
                        break;

                    case StairEventRequestKind.LoadAnnotationPreflight:
                        StairAnnotationPreflight anPre = StairAnnotationEngine.GetPreflight(doc, preRules);
                        anPreCb?.Invoke(anPre, null);
                        break;

                    case StairEventRequestKind.ExecuteAnnotation:
                        StairExecutionResult anRes = StairAnnotationEngine.Execute(doc, anOpt);
                        anExecCb?.Invoke(anRes);
                        break;
                }
            }
            catch (Exception ex)
            {
                if (kind == StairEventRequestKind.RunAudit) auditCb?.Invoke(null, ex.Message);
                else if (kind == StairEventRequestKind.LoadViewBuilderPreflight) vbPreCb?.Invoke(null, ex.Message);
                else if (kind == StairEventRequestKind.ExecuteViewBuilder) vbExecCb?.Invoke(new StairExecutionResult { ErrorMessage = ex.Message });
                else if (kind == StairEventRequestKind.LoadAnnotationPreflight) anPreCb?.Invoke(null, ex.Message);
                else if (kind == StairEventRequestKind.ExecuteAnnotation) anExecCb?.Invoke(new StairExecutionResult { ErrorMessage = ex.Message });
                else statusCb?.Invoke($"執行發生錯誤：{ex.Message}");
            }
        }

        private static void HandleZoom(UIDocument uiDoc, Document doc, StairIssueItem item, Action<string> statusCb)
        {
            if (item == null)
            {
                statusCb?.Invoke("未選取任何問題列。");
                return;
            }

            if (item.ViewId > 0)
            {
                Element vElem = doc.GetElement(RevitCompat.ToElementId(item.ViewId));
                if (vElem is View v && !v.IsTemplate)
                {
                    uiDoc.RequestViewChange(v);
                }
            }

            List<ElementId> ids = (item.ElementIds ?? new List<long>())
                .Where(x => x > 0)
                .Select(RevitCompat.ToElementId)
                .Where(id => doc.GetElement(id) != null)
                .ToList();

            if (ids.Count > 0)
            {
                uiDoc.Selection.SetElementIds(ids);
                uiDoc.ShowElements(ids);
                statusCb?.Invoke($"已定位 {ids.Count} 個問題元件。");
            }
            else if (item.ViewId > 0)
            {
                statusCb?.Invoke("已切換至目標樓梯詳圖視圖。");
            }
            else
            {
                statusCb?.Invoke("此問題無關聯的幾何元件 ID。");
            }
        }

        public string GetName() => "StairDetailStudio.ExternalEventHandler";
    }
}
