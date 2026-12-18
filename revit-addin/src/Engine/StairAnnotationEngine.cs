using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using StairDetailStudio.Models;

namespace StairDetailStudio.Engine
{
    public static class StairAnnotationEngine
    {
        public static StairAnnotationPreflight GetPreflight(Document doc, StairRules rules)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (rules == null) rules = new StairRules();

            var preflight = new StairAnnotationPreflight
            {
                DocumentTitle = string.IsNullOrWhiteSpace(doc.Title) ? "Untitled.rvt" : doc.Title
            };

            List<View> views = new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => !v.IsTemplate && (v.ViewType == ViewType.FloorPlan || v.ViewType == ViewType.Section))
                .ToList();

            foreach (View v in views)
            {
                string tmplName = (v.ViewTemplateId != null && v.ViewTemplateId != ElementId.InvalidElementId)
                    ? (doc.GetElement(v.ViewTemplateId)?.Name ?? "")
                    : "";

                bool match = RevitCompat.ContainsIgnoreCase(v.Name, "樓梯")
                    || RevitCompat.ContainsIgnoreCase(v.Name, "Stair")
                    || (!string.IsNullOrWhiteSpace(rules.LayoutConfig.PlanViewNamePrefix) && RevitCompat.ContainsIgnoreCase(v.Name, rules.LayoutConfig.PlanViewNamePrefix))
                    || rules.PlanTemplatePatterns.Any(p => RevitCompat.ContainsIgnoreCase(tmplName, p))
                    || rules.SectionTemplatePatterns.Any(p => RevitCompat.ContainsIgnoreCase(tmplName, p));

                if (!match) continue;

                preflight.CandidateViews.Add(new StairViewChoice
                {
                    ViewId = RevitCompat.GetIdVal(v.Id),
                    ViewName = v.Name,
                    ViewKind = v.ViewType == ViewType.Section ? "Section" : "FloorPlan",
                    IsSelected = true
                });
            }

            DimensionType linDim = ResolveDimType(doc, DimensionStyleType.Linear, rules.LinearDimTypePreferred);
            DimensionType spotDim = ResolveDimType(doc, DimensionStyleType.SpotElevation, rules.SpotElevTypePreferred);

            preflight.ResolvedLinearDimType = linDim?.Name ?? "(預設線性標註)";
            preflight.ResolvedSpotElevType = spotDim?.Name ?? "(文字替代 ⊕ FL)";

            return preflight;
        }

        public static StairExecutionResult Execute(Document doc, StairAnnotationOptions opt)
        {
            var res = new StairExecutionResult();
            if (doc == null)
            {
                res.ErrorMessage = "找不到作用中的 Revit 文件。";
                return res;
            }
            if (opt == null) opt = new StairAnnotationOptions();
            if (opt.SelectedViewIds == null || opt.SelectedViewIds.Count == 0)
            {
                res.ErrorMessage = "請至少勾選一張樓梯詳圖視圖。";
                return res;
            }

            StairRules rules = !string.IsNullOrWhiteSpace(opt.RulesFilePath) && System.IO.File.Exists(opt.RulesFilePath)
                ? StairRules.LoadFromFile(opt.RulesFilePath)
                : new StairRules();

            using (var tx = new Transaction(doc, "生成樓梯標準標註與符號"))
            {
                try
                {
                    tx.Start();

                    ElementId textTypeId = ResolvePreferredTextTypeId(doc);
                    if (textTypeId == ElementId.InvalidElementId)
                    {
                        tx.RollBack();
                        res.ErrorMessage = "專案內找不到 TextNoteType。";
                        return res;
                    }

                    ElementId stairsPathTypeId = new FilteredElementCollector(doc)
                        .OfClass(typeof(StairsPathType))
                        .FirstElementId();

                    DimensionType spotType = ResolveDimType(doc, DimensionStyleType.SpotElevation, rules.SpotElevTypePreferred);
                    GraphicsStyle dashedLineStyle = FindDashedLineStyle(doc);

                    List<Stairs> allStairs = new FilteredElementCollector(doc)
                        .OfCategory(BuiltInCategory.OST_Stairs)
                        .WhereElementIsNotElementType()
                        .OfType<Stairs>()
                        .ToList();

                    foreach (long vid in opt.SelectedViewIds.Distinct())
                    {
                        if (!(doc.GetElement(RevitCompat.ToElementId(vid)) is View view)) continue;

                        List<Stairs> targetStairs = FindStairsInView(doc, view, allStairs);
                        if (targetStairs.Count == 0) targetStairs = allStairs.Take(1).ToList();
                        if (targetStairs.Count == 0)
                        {
                            res.Logs.Add($"視圖「{view.Name}」找不到任何樓梯，已略過。");
                            continue;
                        }

                        if (view.ViewType == ViewType.FloorPlan)
                        {
                            AnnotatePlanView(doc, view, targetStairs, opt, rules, textTypeId, stairsPathTypeId, spotType, dashedLineStyle, res.Logs);
                        }
                        else if (view.ViewType == ViewType.Section)
                        {
                            AnnotateSectionView(doc, view, targetStairs, opt, rules, textTypeId, dashedLineStyle, res.Logs);
                        }
                    }

                    tx.Commit();
                    res.Succeeded = true;
                }
                catch (Exception ex)
                {
                    if (tx.HasStarted()) tx.RollBack();
                    res.Succeeded = false;
                    res.ErrorMessage = ex.Message;
                }
            }

            return res;
        }

        private static void AnnotatePlanView(
            Document doc,
            View view,
            List<Stairs> targetStairs,
            StairAnnotationOptions opt,
            StairRules rules,
            ElementId textTypeId,
            ElementId stairsPathTypeId,
            DimensionType spotType,
            GraphicsStyle dashedLineStyle,
            List<string> logs)
        {
            bool hasExistingStairsPath = new FilteredElementCollector(doc, view.Id)
                .OfClass(typeof(StairsPath))
                .Any();

            double viewZ = (view.GenLevel != null) ? view.GenLevel.Elevation : 0.0;
            double levelBandFt = RevitCompat.CmToFeet(420.0);

            foreach (Stairs stair in targetStairs)
            {
                if (opt.AddStairsPath && !hasExistingStairsPath && stairsPathTypeId != null && stairsPathTypeId != ElementId.InvalidElementId)
                {
                    try
                    {
                        StairsPath.Create(doc, new LinkElementId(stair.Id), stairsPathTypeId, view.Id);
                        logs.Add($"[{view.Name}] 已放置 StairsPath 上下方向箭頭。");
                    }
                    catch { }
                }

                if (opt.AddPlanTreadFormulaAndWidth)
                {
                    int runCount = 0;
                    foreach (ElementId rid in stair.GetStairsRuns())
                    {
                        if (!(doc.GetElement(rid) is StairsRun run)) continue;
                        if (run.TopElevation < viewZ - RevitCompat.CmToFeet(50) || run.BaseElevation > viewZ + levelBandFt)
                            continue;

                        double treadCm = ResolveRunTreadCm(stair, run);
                        double totalCm = run.ActualTreadsNumber * treadCm;
                        double widthCm = RevitCompat.FtToCm(run.ActualRunWidth);
                        string formula = $"{run.ActualTreadsNumber}*@{treadCm:F0}= {totalCm:F0} cm\n淨寬 {widthCm:F0} cm";

                        XYZ mid = GetRunMidPoint(run, viewZ);
                        if (mid != null)
                        {
                            TextNote.Create(doc, view.Id, mid + new XYZ(0, RevitCompat.CmToFeet(20), 0), formula, textTypeId);
                            runCount++;
                        }
                    }
                    if (runCount > 0) logs.Add($"[{view.Name}] 已標註 {runCount} 梯段算式與淨寬。");
                }

                if (opt.AddLandingTurningRadius || opt.AddLandingSpotElevations)
                {
                    double radiusFt = RevitCompat.CmToFeet(opt.TurningRadiusCm > 20 ? opt.TurningRadiusCm : rules.CodeLimits.DefaultTurningRadiusCm);
                    int rCount = 0;
                    int sCount = 0;

                    foreach (ElementId lid in stair.GetStairsLandings())
                    {
                        if (!(doc.GetElement(lid) is StairsLanding landing)) continue;
                        BoundingBoxXYZ lBox = landing.get_BoundingBox(null);
                        if (lBox == null) continue;
                        if (Math.Abs(lBox.Max.Z - viewZ) > levelBandFt && (lBox.Max.Z < viewZ - levelBandFt || lBox.Min.Z > viewZ + levelBandFt))
                            continue;

                        XYZ center = new XYZ((lBox.Min.X + lBox.Max.X) * 0.5, (lBox.Min.Y + lBox.Max.Y) * 0.5, viewZ);

                        if (opt.AddLandingTurningRadius)
                        {
                            double safeR = Math.Min(radiusFt, Math.Max(RevitCompat.CmToFeet(60), Math.Min(lBox.Max.X - lBox.Min.X, lBox.Max.Y - lBox.Min.Y) * 0.45));
                            Arc arc = Arc.Create(center, safeR, 0.0, Math.PI * 0.5, XYZ.BasisX, XYZ.BasisY);
                            DetailCurve dc = doc.Create.NewDetailCurve(view, arc);
                            if (dashedLineStyle != null && dc != null)
                            {
                                try { dc.LineStyle = dashedLineStyle; } catch { }
                            }
                            TextNote.Create(doc, view.Id, center + new XYZ(safeR * 0.55, safeR * 0.55, 0), $"R= {opt.TurningRadiusCm:F0} cm", textTypeId);
                            rCount++;
                        }

                        if (opt.AddLandingSpotElevations)
                        {
                            double elevM = RevitCompat.FtToM(lBox.Max.Z);
                            bool placedSpot = TryCreateSpotElevationOnLanding(doc, view, landing, center, spotType);
                            if (!placedSpot)
                            {
                                TextNote.Create(doc, view.Id, center - new XYZ(0, RevitCompat.CmToFeet(25), 0), $"⊕ FL {elevM:+0.000;-0.000;0.000} m", textTypeId);
                            }
                            sCount++;
                        }
                    }

                    if (rCount > 0) logs.Add($"[{view.Name}] 已建立 {rCount} 處平台迴轉半徑弧線 R={opt.TurningRadiusCm:F0} cm。");
                    if (sCount > 0) logs.Add($"[{view.Name}] 已標註 {sCount} 處平台定點高程。");
                }

                if (opt.AddAccessible30CmExtension)
                {
                    BoundingBoxXYZ sBox = stair.get_BoundingBox(null);
                    if (sBox != null)
                    {
                        XYZ pt = new XYZ(sBox.Min.X + RevitCompat.CmToFeet(20), sBox.Min.Y - RevitCompat.CmToFeet(30), viewZ);
                        TextNote.Create(doc, view.Id, pt, $"無障礙扶手水平延伸 {rules.CodeLimits.AccessibleHandrailExtensionCm:F0}cm (規範 302)", textTypeId);
                        logs.Add($"[{view.Name}] 已加入無障礙扶手延伸 30cm 引註。");
                    }
                }
            }
        }

        private static void AnnotateSectionView(
            Document doc,
            View view,
            List<Stairs> targetStairs,
            StairAnnotationOptions opt,
            StairRules rules,
            ElementId textTypeId,
            GraphicsStyle dashedLineStyle,
            List<string> logs)
        {
            foreach (Stairs stair in targetStairs)
            {
                int stepNotes = 0;
                int hrLines = 0;
                int dashedSegs = 0;

                foreach (ElementId rid in stair.GetStairsRuns())
                {
                    if (!(doc.GetElement(rid) is StairsRun run)) continue;
                    CurveLoop path = run.GetStairsPath();
                    if (path == null) continue;
                    List<Curve> curves = path.ToList();
                    if (curves.Count == 0) continue;

                    XYZ pStart3D = curves.First().GetEndPoint(0);
                    XYZ pEnd3D = curves.Last().GetEndPoint(1);
                    pStart3D = new XYZ(pStart3D.X, pStart3D.Y, run.BaseElevation);
                    pEnd3D = new XYZ(pEnd3D.X, pEnd3D.Y, run.TopElevation);

                    XYZ pStart = ProjectToSectionPlane(view, pStart3D);
                    XYZ pEnd = ProjectToSectionPlane(view, pEnd3D);
                    XYZ pMid = (pStart + pEnd) * 0.5;

                    double treadCm = ResolveRunTreadCm(stair, run);
                    double riserCm = run.ActualRisersNumber > 0 ? RevitCompat.FtToCm(run.Height) / run.ActualRisersNumber : RevitCompat.FtToCm(stair.ActualRiserHeight);

                    if (opt.AddSectionStepNumbersAndRT)
                    {
                        string note = $"1~{run.ActualRisersNumber}階 R={riserCm:F1}cm T={treadCm:F0}cm\n扶手標準高度 H={rules.CodeLimits.StandardRailingHeightCm:F0}cm";
                        TextNote.Create(doc, view.Id, pMid + view.UpDirection * RevitCompat.CmToFeet(110), note, textTypeId);
                        stepNotes++;
                    }

                    if (opt.AddSectionHeadroomRayLines)
                    {
                        double clearFt = RevitCompat.CmToFeet(rules.CodeLimits.MinHeadroomCm);
                        XYZ rayTop = pMid + view.UpDirection * clearFt;
                        if (pMid.DistanceTo(rayTop) > 1e-3)
                        {
                            DetailCurve dc = doc.Create.NewDetailCurve(view, Line.CreateBound(pMid, rayTop));
                            if (dashedLineStyle != null && dc != null)
                            {
                                try { dc.LineStyle = dashedLineStyle; } catch { }
                            }
                        }
                        TextNote.Create(doc, view.Id, pMid + view.UpDirection * (clearFt * 0.6) + view.RightDirection * RevitCompat.CmToFeet(15),
                            $"淨高 H >= {rules.CodeLimits.MinHeadroomCm:F0}cm", textTypeId);
                        hrLines++;
                    }

                    if (opt.AddSectionOccludedTreadDashedLines && run.ActualRisersNumber >= 2 && run.ActualRisersNumber <= 40)
                    {
                        int n = run.ActualRisersNumber;
                        XYZ horizDelta = (pEnd - pStart) - ((pEnd - pStart).DotProduct(view.UpDirection) * view.UpDirection);
                        if (horizDelta.GetLength() > 0.05)
                        {
                            XYZ stepH = horizDelta / Math.Max(1, n);
                            XYZ stepV = view.UpDirection * ((run.TopElevation - run.BaseElevation) / n);
                            XYZ cur = pStart;

                            for (int k = 0; k < n; k++)
                            {
                                XYZ riserTop = cur + stepV;
                                if (cur.DistanceTo(riserTop) > 1e-4)
                                {
                                    DetailCurve dR = doc.Create.NewDetailCurve(view, Line.CreateBound(cur, riserTop));
                                    if (dashedLineStyle != null && dR != null) { try { dR.LineStyle = dashedLineStyle; } catch { } }
                                    dashedSegs++;
                                }
                                XYZ treadEnd = riserTop + stepH;
                                if (k < n - 1 && riserTop.DistanceTo(treadEnd) > 1e-4)
                                {
                                    DetailCurve dT = doc.Create.NewDetailCurve(view, Line.CreateBound(riserTop, treadEnd));
                                    if (dashedLineStyle != null && dT != null) { try { dT.LineStyle = dashedLineStyle; } catch { } }
                                    dashedSegs++;
                                }
                                cur = treadEnd;
                            }
                        }
                    }
                }

                if (stepNotes > 0) logs.Add($"[{view.Name}] 已標註 {stepNotes} 梯段階數 / RxT / 扶手高度。");
                if (hrLines > 0) logs.Add($"[{view.Name}] 已繪製 {hrLines} 處淨高檢核基準線 (>= {rules.CodeLimits.MinHeadroomCm:F0}cm)。");
                if (dashedSegs > 0) logs.Add($"[{view.Name}] 已補繪 {dashedSegs} 段被遮擋級高／級深虛線。");
            }
        }

        private static bool TryCreateSpotElevationOnLanding(Document doc, View view, StairsLanding landing, XYZ center, DimensionType spotType)
        {
            try
            {
                var geomOpts = new Options
                {
                    ComputeReferences = true,
                    DetailLevel = ViewDetailLevel.Fine
                };
                GeometryElement ge = landing.get_Geometry(geomOpts);
                if (ge == null) return false;

                PlanarFace topFace = null;
                double maxZ = double.MinValue;
                InspectGeometryForTopPlanarFace(ge, ref topFace, ref maxZ);
                if (topFace == null || topFace.Reference == null) return false;

                XYZ origin = new XYZ(center.X, center.Y, topFace.Origin.Z);
                XYZ bend = origin + new XYZ(RevitCompat.CmToFeet(30), RevitCompat.CmToFeet(30), 0);
                XYZ end = bend + new XYZ(RevitCompat.CmToFeet(50), 0, 0);

                SpotDimension spot = doc.Create.NewSpotElevation(view, topFace.Reference, origin, bend, end, origin, true);
                if (spot != null && spotType != null)
                {
                    try { spot.ChangeTypeId(spotType.Id); } catch { }
                }
                return spot != null;
            }
            catch
            {
                return false;
            }
        }

        private static void InspectGeometryForTopPlanarFace(GeometryElement ge, ref PlanarFace best, ref double maxZ)
        {
            foreach (GeometryObject obj in ge)
            {
                if (obj is Solid solid && solid.Faces != null)
                {
                    foreach (Face f in solid.Faces)
                    {
                        if (f is PlanarFace pf && pf.FaceNormal.Z > 0.9 && pf.Origin.Z > maxZ)
                        {
                            maxZ = pf.Origin.Z;
                            best = pf;
                        }
                    }
                }
                else if (obj is GeometryInstance gi)
                {
                    InspectGeometryForTopPlanarFace(gi.GetInstanceGeometry(), ref best, ref maxZ);
                }
            }
        }

        private static XYZ ProjectToSectionPlane(View sec, XYZ p)
        {
            XYZ v = p - sec.Origin;
            double u = v.DotProduct(sec.RightDirection);
            double w = v.DotProduct(sec.UpDirection);
            return sec.Origin + u * sec.RightDirection + w * sec.UpDirection;
        }

        private static List<Stairs> FindStairsInView(Document doc, View view, List<Stairs> allStairs)
        {
            if (view.CropBoxActive && view.CropBox != null)
            {
                BoundingBoxXYZ cb = view.CropBox;
                Transform inv = cb.Transform.Inverse;
                var matched = new List<Stairs>();
                foreach (Stairs st in allStairs)
                {
                    BoundingBoxXYZ sb = st.get_BoundingBox(null);
                    if (sb == null) continue;
                    XYZ c = (sb.Min + sb.Max) * 0.5;
                    XYZ lc = inv.OfPoint(c);
                    if (lc.X >= cb.Min.X - 3.0 && lc.X <= cb.Max.X + 3.0
                        && lc.Y >= cb.Min.Y - 3.0 && lc.Y <= cb.Max.Y + 3.0)
                    {
                        matched.Add(st);
                    }
                }
                if (matched.Count > 0) return matched;
            }
            return allStairs;
        }

        private static double ResolveRunTreadCm(Stairs stair, StairsRun run)
        {
            Parameter p = run.get_Parameter(BuiltInParameter.STAIRS_RUN_ACTUAL_TREAD_DEPTH);
            if (p != null && p.HasValue && p.AsDouble() > 1e-6) return RevitCompat.FtToCm(p.AsDouble());
            if (stair.ActualTreadDepth > 1e-6) return RevitCompat.FtToCm(stair.ActualTreadDepth);
            return 26.0;
        }

        private static XYZ GetRunMidPoint(StairsRun run, double z)
        {
            CurveLoop loop = run.GetStairsPath();
            if (loop == null) return null;
            List<Curve> cs = loop.ToList();
            if (cs.Count == 0) return null;
            XYZ p = cs[cs.Count / 2].Evaluate(0.5, true);
            return new XYZ(p.X, p.Y, z);
        }

        private static DimensionType ResolveDimType(Document doc, DimensionStyleType styleType, string preferredName)
        {
            List<DimensionType> types = new FilteredElementCollector(doc)
                .OfClass(typeof(DimensionType))
                .Cast<DimensionType>()
                .Where(dt => dt.StyleType == styleType)
                .ToList();

            if (!string.IsNullOrWhiteSpace(preferredName))
            {
                DimensionType exact = types.FirstOrDefault(dt => dt.Name.Equals(preferredName, StringComparison.OrdinalIgnoreCase))
                    ?? types.FirstOrDefault(dt => RevitCompat.ContainsIgnoreCase(dt.Name, preferredName));
                if (exact != null) return exact;
            }
            return types.FirstOrDefault();
        }

        private static ElementId ResolvePreferredTextTypeId(Document doc)
        {
            List<TextNoteType> list = new FilteredElementCollector(doc)
                .OfClass(typeof(TextNoteType))
                .Cast<TextNoteType>()
                .ToList();

            TextNoteType pref = list.FirstOrDefault(t => RevitCompat.ContainsIgnoreCase(t.Name, "2mm") || RevitCompat.ContainsIgnoreCase(t.Name, "2.5mm"))
                ?? list.FirstOrDefault();
            return pref != null ? pref.Id : ElementId.InvalidElementId;
        }

        private static GraphicsStyle FindDashedLineStyle(Document doc)
        {
            Category linesCat = doc.Settings.Categories.get_Item(BuiltInCategory.OST_Lines);
            if (linesCat == null) return null;

            GraphicsStyle fallback = null;
            foreach (Category sub in linesCat.SubCategories)
            {
                GraphicsStyle gs = sub.GetGraphicsStyle(GraphicsStyleType.Projection);
                if (gs == null) continue;
                if (RevitCompat.ContainsIgnoreCase(sub.Name, "隱藏")
                    || RevitCompat.ContainsIgnoreCase(sub.Name, "虛")
                    || RevitCompat.ContainsIgnoreCase(sub.Name, "Hidden")
                    || RevitCompat.ContainsIgnoreCase(sub.Name, "Dash"))
                {
                    return gs;
                }
                if (fallback == null && RevitCompat.ContainsIgnoreCase(sub.Name, "細"))
                {
                    fallback = gs;
                }
            }
            return fallback;
        }
    }
}
