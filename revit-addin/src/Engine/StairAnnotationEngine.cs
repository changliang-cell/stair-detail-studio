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

                    DimensionType linearType = ResolveDimType(doc, DimensionStyleType.Linear, rules.LinearDimTypePreferred);
                    DimensionType spotType = ResolveDimType(doc, DimensionStyleType.SpotElevation, rules.SpotElevTypePreferred);
                    GraphicsStyle dashedLineStyle = FindDashedLineStyle(doc);

                    List<Stairs> allStairs = new FilteredElementCollector(doc)
                        .OfCategory(BuiltInCategory.OST_Stairs)
                        .WhereElementIsNotElementType()
                        .OfType<Stairs>()
                        .ToList();

                    var processedViewIds = new HashSet<long>();
                    foreach (long vid in opt.SelectedViewIds.Distinct())
                    {
                        if (!(doc.GetElement(RevitCompat.ToElementId(vid)) is View view)) continue;

                        if (view.ViewType == ViewType.Section)
                        {
                            ElementId primaryId = view.GetPrimaryViewId();
                            if (primaryId != null && primaryId != ElementId.InvalidElementId)
                            {
                                if (doc.GetElement(primaryId) is View primaryView)
                                {
                                    res.Logs.Add($"[{view.Name}] 偵測為從屬剖面視圖，改寫入主視圖「{primaryView.Name}」以避免重複。");
                                    view = primaryView;
                                }
                            }
                        }

                        long resolvedVid = RevitCompat.GetIdVal(view.Id);
                        if (!processedViewIds.Add(resolvedVid)) continue;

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
                            AnnotateSectionView(doc, view, targetStairs, opt, rules, linearType, dashedLineStyle, res.Logs);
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
            DimensionType linearType,
            GraphicsStyle dashedLineStyle,
            List<string> logs)
        {
            const double ftToMm = 304.8;
            List<ExistingSectionDimInfo> existingDims = CollectExistingLinearDims(doc, view);

            var allRefs = new List<Reference>();
            var allFaces = new List<SectionPlanarFaceInfo>();
            var runSpans = new List<SectionRunSpan>();
            var runLookup = new Dictionary<long, Tuple<Stairs, StairsRun>>();
            var floorElevsMm = new List<double>();

            double stairwellMinU = double.MaxValue;
            double stairwellMaxU = double.MinValue;

            foreach (Stairs stair in targetStairs)
            {
                ExtractStairPlanarFacesInView(stair, view, allRefs, allFaces);

                double stairBaseVMm = ProjectToViewMm(view, new XYZ(view.Origin.X, view.Origin.Y, stair.BaseElevation)).Item2;
                double stairTopVMm = ProjectToViewMm(view, new XYZ(view.Origin.X, view.Origin.Y, stair.TopElevation)).Item2;
                floorElevsMm.Add(stairBaseVMm);
                floorElevsMm.Add(stairTopVMm);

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

                    Tuple<double, double> uvStart = ProjectToViewMm(view, pStart3D);
                    Tuple<double, double> uvEnd = ProjectToViewMm(view, pEnd3D);

                    double minU = Math.Min(uvStart.Item1, uvEnd.Item1);
                    double maxU = Math.Max(uvStart.Item1, uvEnd.Item1);
                    double baseV = Math.Min(uvStart.Item2, uvEnd.Item2);
                    double topV = Math.Max(uvStart.Item2, uvEnd.Item2);
                    bool goesRight = uvEnd.Item1 >= uvStart.Item1;

                    double treadCm = ResolveRunTreadCm(stair, run);
                    double riserCm = run.ActualRisersNumber > 0
                        ? RevitCompat.FtToCm(run.Height) / run.ActualRisersNumber
                        : RevitCompat.FtToCm(stair.ActualRiserHeight);

                    long runIdVal = RevitCompat.GetIdVal(run.Id);
                    runSpans.Add(new SectionRunSpan
                    {
                        RunId = runIdVal,
                        StairId = RevitCompat.GetIdVal(stair.Id),
                        BaseVMm = baseV,
                        TopVMm = topV,
                        MinUMm = minU,
                        MaxUMm = maxU,
                        GoesRight = goesRight,
                        Risers = run.ActualRisersNumber,
                        RiserHeightMm = riserCm * 10.0,
                        TreadDepthMm = treadCm * 10.0
                    });
                    runLookup[runIdVal] = Tuple.Create(stair, run);

                    if (minU < stairwellMinU) stairwellMinU = minU;
                    if (maxU > stairwellMaxU) stairwellMaxU = maxU;
                }
            }

            foreach (SectionPlanarFaceInfo f in allFaces)
            {
                if (f.IsAxisV)
                {
                    if (f.MinOrthMm < stairwellMinU) stairwellMinU = f.MinOrthMm;
                    if (f.MaxOrthMm > stairwellMaxU) stairwellMaxU = f.MaxOrthMm;
                }
            }

            if (stairwellMinU > stairwellMaxU)
            {
                stairwellMinU = -2000.0;
                stairwellMaxU = 2000.0;
            }
            double stairwellCenterU = (stairwellMinU + stairwellMaxU) * 0.5;

            int rtCreated = 0;
            int headroomCreated = 0;
            int handrailCreated = 0;
            int handrailSkipped = 0;
            int floorChainSegs = 0;
            int treadNumsCreated = 0;
            int dashedSegs = 0;

            // A. Single-step Riser (R) & Tread (T) linear dimensions
            if (opt.AddSectionStepRTLinearDims && runSpans.Count > 0 && allFaces.Count > 0)
            {
                List<PlannedPairDim> rtPlans = StairSectionAnnotationPlanner.PlanRunRiserAndTreadDims(runSpans, allFaces, existingDims);
                foreach (PlannedPairDim p in rtPlans)
                {
                    SectionPlanarFaceInfo fA = allFaces[p.RefIndexA];
                    SectionPlanarFaceInfo fB = allFaces[p.RefIndexB];
                    double midAlong = (fA.PosMm + fB.PosMm) * 0.5;
                    if (TryCreateSectionLinearDimension(
                        doc,
                        view,
                        linearType,
                        new[] { allRefs[p.RefIndexA], allRefs[p.RefIndexB] },
                        p.IsAlongV,
                        p.LinePosMm,
                        midAlong))
                    {
                        rtCreated++;
                        existingDims.Add(new ExistingSectionDimInfo
                        {
                            IsAlongV = p.IsAlongV,
                            PosMm = p.LinePosMm,
                            SpanMinMm = Math.Min(fA.PosMm, fB.PosMm),
                            SpanMaxMm = Math.Max(fA.PosMm, fB.PosMm),
                            ValueMm = p.ExpectedMm,
                            SegmentCount = 1
                        });
                    }
                }
            }

            // B. Landing-to-upper-soffit Headroom linear dimensions
            if (opt.AddSectionHeadroomLinearDims && allFaces.Count > 0)
            {
                List<PlannedPairDim> hrPlans = StairSectionAnnotationPlanner.PlanLandingHeadroomDims(allFaces, existingDims, stairwellCenterU);
                foreach (PlannedPairDim p in hrPlans)
                {
                    SectionPlanarFaceInfo fA = allFaces[p.RefIndexA];
                    SectionPlanarFaceInfo fB = allFaces[p.RefIndexB];
                    double midV = (fA.PosMm + fB.PosMm) * 0.5;
                    if (TryCreateSectionLinearDimension(
                        doc,
                        view,
                        linearType,
                        new[] { allRefs[p.RefIndexA], allRefs[p.RefIndexB] },
                        true,
                        p.LinePosMm,
                        midV))
                    {
                        headroomCreated++;
                        existingDims.Add(new ExistingSectionDimInfo
                        {
                            IsAlongV = true,
                            PosMm = p.LinePosMm,
                            SpanMinMm = Math.Min(fA.PosMm, fB.PosMm),
                            SpanMaxMm = Math.Max(fA.PosMm, fB.PosMm),
                            ValueMm = p.ExpectedMm,
                            SegmentCount = 1
                        });
                    }
                }
            }

            // C. Handrail height linear dimensions (85cm default)
            if (opt.AddSectionHandrailLinearDims && allFaces.Count > 0)
            {
                List<SectionRailingTopRef> railTops = CollectSectionRailingTopRefs(doc, view);
                List<SectionPlanarFaceInfo> landingTops = allFaces
                    .Where(f => f.IsAxisV && f.NormalSign > 0 && (f.MaxOrthMm - f.MinOrthMm) >= 800.0)
                    .OrderBy(f => f.PosMm)
                    .ToList();

                var handledLandings = new List<Tuple<bool, double>>();
                foreach (SectionPlanarFaceInfo lt in landingTops)
                {
                    bool isLeft = (lt.MinOrthMm + lt.MaxOrthMm) * 0.5 < stairwellCenterU;
                    if (handledLandings.Any(h => h.Item1 == isLeft && Math.Abs(h.Item2 - lt.PosMm) <= 25.0))
                        continue;
                    handledLandings.Add(Tuple.Create(isLeft, lt.PosMm));

                    bool hasRailDim = existingDims.Any(d =>
                        d.IsAlongV
                        && d.ValueMm >= 650.0 && d.ValueMm <= 1300.0
                        && Math.Abs(d.SpanMinMm - lt.PosMm) <= 80.0);
                    if (hasRailDim) continue;

                    SectionRailingTopRef matchRail = railTops
                        .Where(r =>
                            r.PosVMm >= lt.PosMm + 650.0
                            && r.PosVMm <= lt.PosMm + 1300.0
                            && r.MaxUMm >= lt.MinOrthMm - 100.0
                            && r.MinUMm <= lt.MaxOrthMm + 100.0)
                        .OrderBy(r => Math.Abs((r.PosVMm - lt.PosMm) - (rules.CodeLimits.StandardRailingHeightCm * 10.0)))
                        .FirstOrDefault();

                    if (matchRail == null)
                    {
                        handrailSkipped++;
                        continue;
                    }

                    double lineU = isLeft ? lt.MinOrthMm - 350.0 : lt.MaxOrthMm + 350.0;
                    double midV = (lt.PosMm + matchRail.PosVMm) * 0.5;
                    if (TryCreateSectionLinearDimension(
                        doc,
                        view,
                        linearType,
                        new[] { allRefs[lt.RefIndex], matchRail.Ref },
                        true,
                        lineU,
                        midV))
                    {
                        handrailCreated++;
                        existingDims.Add(new ExistingSectionDimInfo
                        {
                            IsAlongV = true,
                            PosMm = lineU,
                            SpanMinMm = lt.PosMm,
                            SpanMaxMm = matchRail.PosVMm,
                            ValueMm = matchRail.PosVMm - lt.PosMm,
                            SegmentCount = 1
                        });
                    }
                    else
                    {
                        handrailSkipped++;
                    }
                }
            }

            // D. Right-side Floor-to-Floor Height Chain
            if (opt.AddSectionFloorHeightChain && floorElevsMm.Count >= 2 && allFaces.Count > 0)
            {
                List<PlannedChainDim> chains = StairSectionAnnotationPlanner.PlanFloorHeightChains(
                    floorElevsMm, allFaces, existingDims, stairwellMaxU);

                foreach (PlannedChainDim chain in chains)
                {
                    if (chain.RefIndices.Count < 2) continue;
                    var refs = chain.RefIndices.Select(idx => allRefs[idx]).ToList();
                    double vMin = allFaces[chain.RefIndices.First()].PosMm;
                    double vMax = allFaces[chain.RefIndices.Last()].PosMm;
                    if (TryCreateSectionLinearDimension(doc, view, linearType, refs, true, chain.LinePosMm, (vMin + vMax) * 0.5))
                    {
                        floorChainSegs += chain.ExpectedSegmentsMm.Count;
                    }
                }
            }

            // E. Native Tread Numbers (NumberSystem)
            if (opt.AddSectionNativeTreadNumbers && runSpans.Count > 0)
            {
                List<NumberSystem> existingNs = new FilteredElementCollector(doc, view.Id)
                    .OfClass(typeof(NumberSystem))
                    .Cast<NumberSystem>()
                    .ToList();

                var numberedRunIds = new HashSet<long>();
                foreach (NumberSystem ns in existingNs)
                {
                    try
                    {
                        if (ns.NumberedElementId != null && ns.NumberedElementId.HostElementId != ElementId.InvalidElementId)
                        {
                            numberedRunIds.Add(RevitCompat.GetIdVal(ns.NumberedElementId.HostElementId));
                        }
                    }
                    catch { }
                }

                NumberSystem templateNs = existingNs.FirstOrDefault();
                foreach (SectionRunSpan span in runSpans)
                {
                    if (numberedRunIds.Contains(span.RunId)) continue;
                    Tuple<Stairs, StairsRun> pair;
                    if (!runLookup.TryGetValue(span.RunId, out pair)) continue;

                    Stairs stair = pair.Item1;
                    StairsRun run = pair.Item2;
                    bool isRight = StairSectionAnnotationPlanner.ResolveRunNumberSideIsRight(span.GoesRight);
                    StairsNumberSystemReferenceOption refOpt = isRight
                        ? StairsNumberSystemReferenceOption.Right
                        : StairsNumberSystemReferenceOption.Left;

                    NumberSystem created = null;
                    try
                    {
                        Parameter baseLvlParam = stair.get_Parameter(BuiltInParameter.STAIRS_BASE_LEVEL_PARAM);
                        ElementId baseLvlId = (baseLvlParam != null && baseLvlParam.HasValue)
                            ? baseLvlParam.AsElementId()
                            : ElementId.InvalidElementId;

                        if (baseLvlId != null && baseLvlId != ElementId.InvalidElementId)
                        {
                            created = NumberSystem.Create(doc, view.Id, new LinkElementId(run.Id), refOpt, new LinkElementId(baseLvlId));
                        }
                    }
                    catch { }

                    if (created == null)
                    {
                        try
                        {
                            Reference runRef = run.GetNumberSystemReference(refOpt);
                            if (runRef != null)
                            {
                                created = NumberSystem.Create(doc, view.Id, new LinkElementId(run.Id), runRef);
                            }
                        }
                        catch { }
                    }

                    if (created != null)
                    {
                        if (templateNs != null)
                        {
                            try { created.NumberDisplayRule = templateNs.NumberDisplayRule; } catch { }
                            try { created.JustifyOption = templateNs.JustifyOption; } catch { }
                            try { created.NumberOrientation = templateNs.NumberOrientation; } catch { }
                            try { created.JustifyOffset = templateNs.JustifyOffset; } catch { }
                            try { created.ReferenceOffset = templateNs.ReferenceOffset; } catch { }
                        }
                        numberedRunIds.Add(span.RunId);
                        treadNumsCreated++;
                    }
                }
            }

            // F. Optional occluded tread dashed lines
            if (opt.AddSectionOccludedTreadDashedLines)
            {
                foreach (Stairs stair in targetStairs)
                {
                    foreach (ElementId rid in stair.GetStairsRuns())
                    {
                        if (!(doc.GetElement(rid) is StairsRun run)) continue;
                        if (run.ActualRisersNumber < 2 || run.ActualRisersNumber > 40) continue;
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
            }

            string skipNote = handrailSkipped > 0 ? $"（略過 {handrailSkipped} 處曲面/無平面參考扶手）" : "";
            logs.Add($"[{view.Name}] 剖面原生標註：級高/級深 {rtCreated} 筆、淨高 {headroomCreated} 筆、扶手 {handrailCreated} 筆{skipNote}、樓層高鏈 {floorChainSegs} 段、踏板編號 {treadNumsCreated} 跑。");
            if (dashedSegs > 0) logs.Add($"[{view.Name}] 已補繪 {dashedSegs} 段被遮擋級高／級深虛線。");
            _ = ftToMm;
        }

        private class SectionRailingTopRef
        {
            public Reference Ref { get; set; }
            public double PosVMm { get; set; }
            public double MinUMm { get; set; }
            public double MaxUMm { get; set; }
        }

        private static List<ExistingSectionDimInfo> CollectExistingLinearDims(Document doc, View view)
        {
            var list = new List<ExistingSectionDimInfo>();
            IEnumerable<Dimension> dims = new FilteredElementCollector(doc, view.Id)
                .OfClass(typeof(Dimension))
                .Cast<Dimension>();

            foreach (Dimension dim in dims)
            {
                try
                {
                    if (dim.DimensionType == null || dim.DimensionType.StyleType != DimensionStyleType.Linear) continue;
                    if (!(dim.Curve is Line line)) continue;
                    XYZ dir = line.Direction.Normalize();
                    double dotV = Math.Abs(dir.DotProduct(view.UpDirection));
                    double dotU = Math.Abs(dir.DotProduct(view.RightDirection));
                    if (dotV < 0.99 && dotU < 0.99) continue;

                    bool isAlongV = dotV >= 0.99;
                    Tuple<double, double> origUV = ProjectToViewMm(view, line.Origin);
                    double posMm = isAlongV ? origUV.Item1 : origUV.Item2;

                    if (dim.NumberOfSegments > 1 && dim.Segments != null)
                    {
                        int segCount = dim.NumberOfSegments;
                        foreach (DimensionSegment seg in dim.Segments)
                        {
                            if (!seg.Value.HasValue) continue;
                            double valMm = seg.Value.Value * 304.8;
                            Tuple<double, double> sUV = ProjectToViewMm(view, seg.Origin);
                            double mid = isAlongV ? sUV.Item2 : sUV.Item1;
                            list.Add(new ExistingSectionDimInfo
                            {
                                IsAlongV = isAlongV,
                                PosMm = posMm,
                                SpanMinMm = mid - valMm * 0.5,
                                SpanMaxMm = mid + valMm * 0.5,
                                ValueMm = valMm,
                                SegmentCount = segCount
                            });
                        }
                    }
                    else if (dim.Value.HasValue)
                    {
                        double valMm = dim.Value.Value * 304.8;
                        Tuple<double, double> sUV = ProjectToViewMm(view, dim.Origin);
                        double mid = isAlongV ? sUV.Item2 : sUV.Item1;
                        list.Add(new ExistingSectionDimInfo
                        {
                            IsAlongV = isAlongV,
                            PosMm = posMm,
                            SpanMinMm = mid - valMm * 0.5,
                            SpanMaxMm = mid + valMm * 0.5,
                            ValueMm = valMm,
                            SegmentCount = 1
                        });
                    }
                }
                catch { }
            }
            return list;
        }

        private static void ExtractStairPlanarFacesInView(
            Stairs stair,
            View view,
            List<Reference> refsOut,
            List<SectionPlanarFaceInfo> facesOut)
        {
            var opts = new Options
            {
                ComputeReferences = true,
                View = view
            };
            GeometryElement ge;
            try { ge = stair.get_Geometry(opts); }
            catch { return; }
            if (ge == null) return;

            CollectPlanarFacesRecursive(ge, Transform.Identity, view, refsOut, facesOut);
        }

        private static void CollectPlanarFacesRecursive(
            GeometryElement ge,
            Transform xform,
            View view,
            List<Reference> refsOut,
            List<SectionPlanarFaceInfo> facesOut)
        {
            foreach (GeometryObject obj in ge)
            {
                if (obj is Solid solid && solid.Volume > 1e-9 && solid.Faces != null)
                {
                    foreach (Face f in solid.Faces)
                    {
                        if (!(f is PlanarFace pf) || pf.Reference == null) continue;
                        XYZ n = xform.OfVector(pf.FaceNormal).Normalize();
                        if (Math.Abs(n.DotProduct(view.ViewDirection)) > 0.02) continue;

                        double dotV = n.DotProduct(view.UpDirection);
                        double dotU = n.DotProduct(view.RightDirection);
                        bool isAxisV = Math.Abs(dotV) > 0.99;
                        bool isAxisU = Math.Abs(dotU) > 0.99;
                        if (!isAxisV && !isAxisU) continue;

                        Tuple<double, double> oUV = ProjectToViewMm(view, xform.OfPoint(pf.Origin));
                        double minOrth = double.MaxValue;
                        double maxOrth = double.MinValue;
                        Mesh mesh = null;
                        try { mesh = pf.Triangulate(); } catch { }
                        if (mesh != null && mesh.Vertices.Count > 0)
                        {
                            foreach (XYZ v in mesh.Vertices)
                            {
                                Tuple<double, double> pUV = ProjectToViewMm(view, xform.OfPoint(v));
                                double orth = isAxisV ? pUV.Item1 : pUV.Item2;
                                if (orth < minOrth) minOrth = orth;
                                if (orth > maxOrth) maxOrth = orth;
                            }
                        }
                        if (minOrth > maxOrth) continue;

                        int idx = refsOut.Count;
                        refsOut.Add(pf.Reference);
                        facesOut.Add(new SectionPlanarFaceInfo
                        {
                            RefIndex = idx,
                            PosMm = isAxisV ? oUV.Item2 : oUV.Item1,
                            NormalSign = isAxisV ? Math.Sign(dotV) : Math.Sign(dotU),
                            MinOrthMm = minOrth,
                            MaxOrthMm = maxOrth,
                            IsAxisV = isAxisV
                        });
                    }
                }
                else if (obj is GeometryInstance gi)
                {
                    GeometryElement symGe = null;
                    try { symGe = gi.GetSymbolGeometry(); } catch { }
                    if (symGe != null)
                    {
                        CollectPlanarFacesRecursive(symGe, xform.Multiply(gi.Transform), view, refsOut, facesOut);
                    }
                }
            }
        }

        private static List<SectionRailingTopRef> CollectSectionRailingTopRefs(Document doc, View view)
        {
            var result = new List<SectionRailingTopRef>();
            var catFilter = new ElementMulticategoryFilter(new[]
            {
                BuiltInCategory.OST_StairsRailing,
                BuiltInCategory.OST_RailingTopRail,
                BuiltInCategory.OST_RailingHandRail
            });

            List<Element> elems = new FilteredElementCollector(doc, view.Id)
                .WherePasses(catFilter)
                .WhereElementIsNotElementType()
                .ToList();

            var opts = new Options
            {
                ComputeReferences = true,
                View = view
            };

            foreach (Element el in elems)
            {
                GeometryElement ge = null;
                try { ge = el.get_Geometry(opts); } catch { }
                if (ge == null) continue;
                CollectRailingRefsRecursive(ge, Transform.Identity, view, result);
            }
            return result;
        }

        private static void CollectRailingRefsRecursive(
            GeometryElement ge,
            Transform xform,
            View view,
            List<SectionRailingTopRef> result)
        {
            foreach (GeometryObject obj in ge)
            {
                if (obj is Solid solid && solid.Volume > 1e-9)
                {
                    if (solid.Faces != null)
                    {
                        foreach (Face f in solid.Faces)
                        {
                            if (!(f is PlanarFace pf) || pf.Reference == null) continue;
                            XYZ n = xform.OfVector(pf.FaceNormal).Normalize();
                            if (n.DotProduct(view.UpDirection) < 0.99) continue;
                            Mesh m = null;
                            try { m = pf.Triangulate(); } catch { }
                            if (m == null || m.Vertices.Count == 0) continue;
                            double minU = double.MaxValue, maxU = double.MinValue;
                            foreach (XYZ v in m.Vertices)
                            {
                                double u = ProjectToViewMm(view, xform.OfPoint(v)).Item1;
                                if (u < minU) minU = u;
                                if (u > maxU) maxU = u;
                            }
                            if (maxU - minU < 50.0) continue;
                            double posV = ProjectToViewMm(view, xform.OfPoint(pf.Origin)).Item2;
                            result.Add(new SectionRailingTopRef { Ref = pf.Reference, PosVMm = posV, MinUMm = minU, MaxUMm = maxU });
                        }
                    }

                    if (solid.Edges != null)
                    {
                        foreach (Edge e in solid.Edges)
                        {
                            if (e == null || e.Reference == null) continue;
                            Curve c = e.AsCurve();
                            if (!(c is Line ln)) continue;
                            XYZ p0 = xform.OfPoint(ln.GetEndPoint(0));
                            XYZ p1 = xform.OfPoint(ln.GetEndPoint(1));
                            Tuple<double, double> uv0 = ProjectToViewMm(view, p0);
                            Tuple<double, double> uv1 = ProjectToViewMm(view, p1);
                            if (Math.Abs(uv1.Item2 - uv0.Item2) > 2.0) continue;
                            double spanU = Math.Abs(uv1.Item1 - uv0.Item1);
                            if (spanU < 80.0) continue;
                            result.Add(new SectionRailingTopRef
                            {
                                Ref = e.Reference,
                                PosVMm = (uv0.Item2 + uv1.Item2) * 0.5,
                                MinUMm = Math.Min(uv0.Item1, uv1.Item1),
                                MaxUMm = Math.Max(uv0.Item1, uv1.Item1)
                            });
                        }
                    }
                }
                else if (obj is GeometryInstance gi)
                {
                    GeometryElement symGe = null;
                    try { symGe = gi.GetSymbolGeometry(); } catch { }
                    if (symGe != null)
                    {
                        CollectRailingRefsRecursive(symGe, xform.Multiply(gi.Transform), view, result);
                    }
                }
            }
        }

        private static bool TryCreateSectionLinearDimension(
            Document doc,
            View view,
            DimensionType linearType,
            IList<Reference> refs,
            bool isAlongV,
            double linePosMm,
            double midAlongMm)
        {
            if (refs == null || refs.Count < 2) return false;
            try
            {
                var refArr = new ReferenceArray();
                foreach (Reference r in refs)
                {
                    if (r == null) return false;
                    refArr.Append(r);
                }

                double linePosFt = RevitCompat.MmToFeet(linePosMm);
                double midFt = RevitCompat.MmToFeet(midAlongMm);
                XYZ p0;
                XYZ p1;
                if (isAlongV)
                {
                    XYZ center = view.Origin + linePosFt * view.RightDirection + midFt * view.UpDirection;
                    p0 = center - view.UpDirection * 5.0;
                    p1 = center + view.UpDirection * 5.0;
                }
                else
                {
                    XYZ center = view.Origin + midFt * view.RightDirection + linePosFt * view.UpDirection;
                    p0 = center - view.RightDirection * 5.0;
                    p1 = center + view.RightDirection * 5.0;
                }

                Line dimLine = Line.CreateBound(p0, p1);
                Dimension dim = linearType != null
                    ? doc.Create.NewDimension(view, dimLine, refArr, linearType)
                    : doc.Create.NewDimension(view, dimLine, refArr);
                return dim != null;
            }
            catch
            {
                return false;
            }
        }

        private static Tuple<double, double> ProjectToViewMm(View view, XYZ p)
        {
            XYZ v = p - view.Origin;
            return Tuple.Create(v.DotProduct(view.RightDirection) * 304.8, v.DotProduct(view.UpDirection) * 304.8);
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
            try
            {
                List<Stairs> visibleInView = new FilteredElementCollector(doc, view.Id)
                    .OfCategory(BuiltInCategory.OST_Stairs)
                    .WhereElementIsNotElementType()
                    .OfType<Stairs>()
                    .ToList();
                if (visibleInView.Count > 0) return visibleInView;
            }
            catch { }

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
