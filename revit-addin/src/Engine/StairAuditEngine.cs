using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using StairDetailStudio.Models;

namespace StairDetailStudio.Engine
{
    public static class StairAuditEngine
    {
        public static StairAuditResult RunAudit(Document doc, StairRules rules, StairAuditRunOptions options = null)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (rules == null) rules = new StairRules();

            Stopwatch sw = Stopwatch.StartNew();
            StairModelSnapshot snap = CollectSnapshot(doc, rules);
            StairAuditResult result = StairRuleEvaluator.Evaluate(snap, rules, options);
            var resolver = new SpatialLocationResolver(doc);
            resolver.EnrichResult(result, snap);
            sw.Stop();
            result.Meta.ElapsedMs = sw.ElapsedMilliseconds;
            return result;
        }

        public static StairModelSnapshot CollectSnapshot(Document doc, StairRules rules)
        {
            var snap = new StairModelSnapshot
            {
                DocumentTitle = string.IsNullOrWhiteSpace(doc.Title) ? "Untitled.rvt" : doc.Title
            };

            View3D view3D = FindHeadroomView3D(doc);
            snap.Has3DViewForHeadroom = view3D != null;

            ReferenceIntersector intersector = null;
            if (view3D != null)
            {
                var cats = new List<BuiltInCategory>
                {
                    BuiltInCategory.OST_StructuralFraming,
                    BuiltInCategory.OST_Floors,
                    BuiltInCategory.OST_Ceilings,
                    BuiltInCategory.OST_Stairs,
                    BuiltInCategory.OST_Roofs,
                    BuiltInCategory.OST_GenericModel
                };
                var catFilter = new ElementMulticategoryFilter(cats);
                intersector = new ReferenceIntersector(catFilter, FindReferenceTarget.Face, view3D)
                {
                    FindReferencesInRevitLinks = true
                };
            }

            List<Railing> allRailings = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_StairsRailing)
                .WhereElementIsNotElementType()
                .OfType<Railing>()
                .ToList();

            List<Stairs> stairs = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Stairs)
                .WhereElementIsNotElementType()
                .OfType<Stairs>()
                .ToList();

            List<Room> roomsForSeatingCheck = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Rooms)
                .WhereElementIsNotElementType()
                .OfType<Room>()
                .Where(r => r != null && r.Location != null && r.Area > 1e-4 && IsSeatingOrBleacherText(r.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? r.Name))
                .ToList();

            foreach (Stairs stair in stairs)
            {
                if (IsMinorOrSeatingStep(doc, stair, roomsForSeatingCheck)) continue;
                var sSnap = BuildStairSnapshot(doc, stair, rules, allRailings, intersector);
                snap.Stairs.Add(sSnap);
            }

            snap.StairViews = CollectStairViewSnapshots(doc, rules);
            return snap;
        }

        private static StairElementSnapshot BuildStairSnapshot(
            Document doc,
            Stairs stair,
            StairRules rules,
            List<Railing> allRailings,
            ReferenceIntersector intersector)
        {
            string baseLvl = GetParamElementName(doc, stair, BuiltInParameter.STAIRS_BASE_LEVEL_PARAM);
            string topLvl = GetParamElementName(doc, stair, BuiltInParameter.STAIRS_TOP_LEVEL_PARAM);
            string label = BuildStairLabel(doc, stair, baseLvl, topLvl);
            bool isAccessible = DetectAccessible(doc, stair, rules, label);

            var sSnap = new StairElementSnapshot
            {
                StairId = RevitCompat.GetIdVal(stair.Id),
                Label = label,
                BaseLevel = baseLvl,
                TopLevel = topLvl,
                IsAccessible = isAccessible,
                IsMultistory = stair.MultistoryStairsId != null && stair.MultistoryStairsId != ElementId.InvalidElementId
            };

            ICollection<ElementId> runIds = stair.GetStairsRuns();
            ICollection<ElementId> landingIds = stair.GetStairsLandings();
            ICollection<ElementId> supportIds = stair.GetStairsSupports();
            var selfComponentIds = new HashSet<long> { sSnap.StairId };
            if (runIds != null) foreach (ElementId rid in runIds) selfComponentIds.Add(RevitCompat.GetIdVal(rid));
            if (landingIds != null) foreach (ElementId lid in landingIds) selfComponentIds.Add(RevitCompat.GetIdVal(lid));
            if (supportIds != null) foreach (ElementId sid in supportIds) selfComponentIds.Add(RevitCompat.GetIdVal(sid));

            BoundingBoxXYZ stairBbox = stair.get_BoundingBox(null);
            foreach (Railing rail in allRailings)
            {
                bool hosted = rail.HostId == stair.Id
                    || (runIds != null && runIds.Contains(rail.HostId))
                    || (landingIds != null && landingIds.Contains(rail.HostId));
                if (!hosted && stairBbox != null)
                {
                    BoundingBoxXYZ rBox = rail.get_BoundingBox(null);
                    hosted = BoxesOverlap(stairBbox, rBox);
                }
                if (!hosted) continue;
                selfComponentIds.Add(RevitCompat.GetIdVal(rail.Id));

                double topCm = ResolveRailingHeightCm(doc, rail);
                if (topCm > 0.1)
                {
                    sSnap.Railings.Add(new StairRailingSnapshot
                    {
                        RailingId = RevitCompat.GetIdVal(rail.Id),
                        Name = string.IsNullOrWhiteSpace(rail.Name) ? "扶手" : rail.Name,
                        TopRailHeightCm = Math.Round(topCm, 1)
                    });
                }
            }

            if (runIds != null)
            {
                foreach (ElementId rid in runIds)
                {
                    if (!(doc.GetElement(rid) is StairsRun run)) continue;
                    double treadCm = ResolveRunTreadCm(stair, run);
                    double flightHeightCm = RevitCompat.FtToCm(run.Height);
                    double riserCm = run.ActualRisersNumber > 0
                        ? flightHeightCm / run.ActualRisersNumber
                        : RevitCompat.FtToCm(stair.ActualRiserHeight);

                    var rSnap = new StairRunSnapshot
                    {
                        RunId = RevitCompat.GetIdVal(run.Id),
                        StairId = sSnap.StairId,
                        ActualRunWidthCm = Math.Round(RevitCompat.FtToCm(run.ActualRunWidth), 1),
                        RiserHeightCm = Math.Round(riserCm, 2),
                        TreadDepthCm = Math.Round(treadCm, 1),
                        ActualRisers = run.ActualRisersNumber,
                        ActualTreads = run.ActualTreadsNumber,
                        FlightHeightCm = Math.Round(flightHeightCm, 1),
                        BaseElevationM = Math.Round(RevitCompat.FtToM(run.BaseElevation), 3),
                        TopElevationM = Math.Round(RevitCompat.FtToM(run.TopElevation), 3)
                    };
                    sSnap.Runs.Add(rSnap);

                    if (intersector != null)
                    {
                        SampleRunHeadroom(doc, stair, sSnap.Label, run, selfComponentIds, intersector, sSnap.HeadroomSamples);
                    }
                }
            }

            return sSnap;
        }

        private static double ResolveRunTreadCm(Stairs stair, StairsRun run)
        {
            Parameter p = run.get_Parameter(BuiltInParameter.STAIRS_RUN_ACTUAL_TREAD_DEPTH);
            if (p != null && p.HasValue && p.AsDouble() > 1e-6)
            {
                return RevitCompat.FtToCm(p.AsDouble());
            }
            if (stair.ActualTreadDepth > 1e-6)
            {
                return RevitCompat.FtToCm(stair.ActualTreadDepth);
            }
            if (run.ActualTreadsNumber > 0)
            {
                CurveLoop path = run.GetStairsPath();
                if (path != null)
                {
                    double len = 0;
                    foreach (Curve c in path) len += c.Length;
                    if (len > 1e-6)
                    {
                        return RevitCompat.FtToCm(len / run.ActualTreadsNumber);
                    }
                }
            }
            return 26.0;
        }

        private static double ResolveRailingHeightCm(Document doc, Railing rail)
        {
            if (doc.GetElement(rail.GetTypeId()) is RailingType rt)
            {
                if (rt.TopRailHeight > 1e-6)
                    return RevitCompat.FtToCm(rt.TopRailHeight);
                if (rt.PrimaryHandrailHeight > 1e-6)
                    return RevitCompat.FtToCm(rt.PrimaryHandrailHeight);
            }
            if (rail.TopRail != null && rail.TopRail != ElementId.InvalidElementId)
            {
                Element topRailElem = doc.GetElement(rail.TopRail);
                Parameter hp = topRailElem?.get_Parameter(BuiltInParameter.HANDRAIL_HEIGHT_PARAM);
                if (hp != null && hp.HasValue && hp.AsDouble() > 1e-6)
                    return RevitCompat.FtToCm(hp.AsDouble());
            }
            return 0.0;
        }

        private static void SampleRunHeadroom(
            Document doc,
            Stairs stair,
            string stairLabel,
            StairsRun run,
            HashSet<long> selfComponentIds,
            ReferenceIntersector intersector,
            List<StairHeadroomSample> output)
        {
            CurveLoop pathLoop = run.GetStairsPath();
            if (pathLoop == null) return;

            var curves = pathLoop.ToList();
            if (curves.Count == 0) return;

            double totalLen = curves.Sum(c => c.Length);
            if (totalLen < 1e-5) return;

            var stations = new[]
            {
                (Label: "起點", Ratio: 0.15),
                (Label: "中段", Ratio: 0.50),
                (Label: "末段", Ratio: 0.85)
            };

            double minIgnoreSelfFt = RevitCompat.CmToFeet(120.0);
            double maxUsefulRayFt = RevitCompat.CmToFeet(1200.0);

            foreach (var st in stations)
            {
                XYZ pt = EvaluateAlongCurveChain(curves, totalLen * st.Ratio);
                if (pt == null) continue;

                double stepZ = run.BaseElevation + st.Ratio * run.Height;
                XYZ origin = new XYZ(pt.X, pt.Y, stepZ + RevitCompat.MmToFeet(50.0));

                IList<ReferenceWithContext> hits = intersector.Find(origin, XYZ.BasisZ);
                if (hits == null || hits.Count == 0) continue;

                ReferenceWithContext chosen = null;
                foreach (ReferenceWithContext h in hits.OrderBy(x => x.Proximity))
                {
                    if (h.Proximity <= 1e-5 || h.Proximity > maxUsefulRayFt) continue;
                    Reference rf = h.GetReference();
                    if (rf == null) continue;

                    ElementId hitId = rf.ElementId;
                    long hitIdVal = RevitCompat.GetIdVal(hitId);
                    bool isSelfNoise = selfComponentIds != null && selfComponentIds.Contains(hitIdVal) && h.Proximity < minIgnoreSelfFt;
                    if (isSelfNoise) continue;

                    Element rawHost = doc.GetElement(hitId);
                    if (rawHost is RevitLinkInstance)
                    {
                        Element linkedHit = ResolveHitElement(doc, rf);
                        long linkedCatVal = linkedHit?.Category?.Id != null ? RevitCompat.GetIdVal(linkedHit.Category.Id) : 0;
                        if (linkedCatVal == (long)BuiltInCategory.OST_Stairs
                            || linkedCatVal == (long)BuiltInCategory.OST_StairsRuns
                            || linkedCatVal == (long)BuiltInCategory.OST_StairsLandings
                            || linkedCatVal == (long)BuiltInCategory.OST_StairsRailing)
                        {
                            // Skip coarse linked structural stair duplicates; keep linked beams & floors
                            continue;
                        }
                    }

                    chosen = h;
                    break;
                }

                if (chosen == null) continue;

                Reference cref = chosen.GetReference();
                Element hitElem = ResolveHitElement(doc, cref);
                string hitCat = hitElem?.Category?.Name ?? "構造物/樓板";
                string hitName = hitElem != null ? $"{hitElem.Name}" : "Linked Element";

                // Add back 50mm offset so clear height is measured from tread top surface
                double clearCm = RevitCompat.FtToCm(chosen.Proximity) + 5.0;

                output.Add(new StairHeadroomSample
                {
                    StairId = RevitCompat.GetIdVal(stair.Id),
                    StairLabel = stairLabel,
                    RunId = RevitCompat.GetIdVal(run.Id),
                    LocationLabel = $"{st.Label} ({run.ActualRisersNumber}階梯段)",
                    SamplePointM = new[]
                    {
                        Math.Round(RevitCompat.FtToM(origin.X), 3),
                        Math.Round(RevitCompat.FtToM(origin.Y), 3),
                        Math.Round(RevitCompat.FtToM(stepZ), 3)
                    },
                    MeasuredClearCm = Math.Round(clearCm, 1),
                    HitCategoryName = hitCat,
                    HitElementName = hitName
                });
            }
        }

        private static Element ResolveHitElement(Document doc, Reference rf)
        {
            if (rf == null) return null;
            Element e = doc.GetElement(rf.ElementId);
            if (e is RevitLinkInstance linkInst && rf.LinkedElementId != ElementId.InvalidElementId)
            {
                Document linkDoc = linkInst.GetLinkDocument();
                if (linkDoc != null)
                {
                    return linkDoc.GetElement(rf.LinkedElementId) ?? e;
                }
            }
            return e;
        }

        private static XYZ EvaluateAlongCurveChain(List<Curve> curves, double targetDist)
        {
            double acc = 0;
            foreach (Curve c in curves)
            {
                double len = c.Length;
                if (acc + len >= targetDist || c == curves[curves.Count - 1])
                {
                    double local = Math.Max(0.0, Math.Min(1.0, len > 1e-6 ? (targetDist - acc) / len : 0.5));
                    return c.Evaluate(local, true);
                }
                acc += len;
            }
            return null;
        }

        private static List<StairViewAuditSnapshot> CollectStairViewSnapshots(Document doc, StairRules rules)
        {
            Dictionary<long, string> viewToSheet = BuildViewToSheetMap(doc);

            var list = new List<StairViewAuditSnapshot>();
            List<View> allViews = new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => !v.IsTemplate && (v.ViewType == ViewType.FloorPlan || v.ViewType == ViewType.Section))
                .ToList();

            foreach (View v in allViews)
            {
                string tmplName = "";
                if (v.ViewTemplateId != null && v.ViewTemplateId != ElementId.InvalidElementId)
                {
                    tmplName = doc.GetElement(v.ViewTemplateId)?.Name ?? "";
                }

                bool matchesPrefix = !string.IsNullOrWhiteSpace(rules.LayoutConfig.PlanViewNamePrefix)
                    && RevitCompat.ContainsIgnoreCase(v.Name, rules.LayoutConfig.PlanViewNamePrefix);
                bool matchesKeyword = RevitCompat.ContainsIgnoreCase(v.Name, "樓梯")
                    || RevitCompat.ContainsIgnoreCase(v.Name, "Stair");
                bool matchesTemplate = rules.PlanTemplatePatterns.Any(p => RevitCompat.ContainsIgnoreCase(tmplName, p))
                    || rules.SectionTemplatePatterns.Any(p => RevitCompat.ContainsIgnoreCase(tmplName, p));

                if (!matchesPrefix && !matchesKeyword && !matchesTemplate) continue;

                long vid = RevitCompat.GetIdVal(v.Id);
                string sheetNo = viewToSheet.TryGetValue(vid, out string sn) ? sn : "";
                // Comply with AGENTS.md rule #2: only audit views placed on issued sheets once sheets exist
                if (viewToSheet.Count > 0 && string.IsNullOrWhiteSpace(sheetNo)) continue;
                bool isDependent = v.GetPrimaryViewId() != ElementId.InvalidElementId;

                var snap = new StairViewAuditSnapshot
                {
                    ViewId = vid,
                    ViewName = v.Name,
                    ViewKind = v.ViewType == ViewType.Section ? "Section" : "FloorPlan",
                    SheetNumber = sheetNo,
                    Scale = v.Scale,
                    TemplateName = tmplName,
                    IsDependent = isDependent,
                    HasAccessibleKeyword = rules.AccessibleKeywords.Any(k => RevitCompat.ContainsIgnoreCase(v.Name, k))
                };

                InspectViewAnnotations(doc, v, snap);
                list.Add(snap);
            }

            return list;
        }

        private static void InspectViewAnnotations(Document doc, View v, StairViewAuditSnapshot snap)
        {
            var notes = new FilteredElementCollector(doc, v.Id)
                .OfClass(typeof(TextNote))
                .Cast<TextNote>()
                .ToList();

            foreach (TextNote tn in notes)
            {
                string txt = tn.Text ?? "";
                if (txt.Contains("*@") || (txt.Contains("R=") && txt.Contains("T=")) || (txt.Contains("*") && txt.Contains("=")))
                    snap.HasFormulaNote = true;
                if (RevitCompat.ContainsIgnoreCase(txt, "R=") || RevitCompat.ContainsIgnoreCase(txt, "R =") || txt.Contains("迴轉半徑"))
                    snap.HasRadiusNote = true;
                if (txt.Contains("淨高") || RevitCompat.ContainsIgnoreCase(txt, "H>=") || RevitCompat.ContainsIgnoreCase(txt, "H >="))
                    snap.HasHeadroomNote = true;
                if (txt.Contains("扶手") || txt.Contains("85") || txt.Contains("75"))
                    snap.HasHandrailNote = true;
                if (txt.Contains("接 ") || txt.Contains("接①") || txt.Contains("接②"))
                    snap.HasConnectorNote = true;
                if (RevitCompat.ContainsIgnoreCase(txt, "30cm") || RevitCompat.ContainsIgnoreCase(txt, "30 cm") || txt.Contains("延伸 30") || txt.Contains("延伸30"))
                    snap.HasAccessible30Note = true;
            }

            var dims = new FilteredElementCollector(doc, v.Id)
                .OfClass(typeof(Dimension))
                .Cast<Dimension>()
                .ToList();

            foreach (Dimension d in dims)
            {
                if (d is SpotDimension)
                {
                    snap.HasSpotElevation = true;
                    continue;
                }

                if (d.DimensionType != null && d.DimensionType.StyleType == DimensionStyleType.Radial)
                {
                    snap.HasRadiusNote = true;
                }
            }
        }

        private static Dictionary<long, string> BuildViewToSheetMap(Document doc)
        {
            var map = new Dictionary<long, string>();
            var sheets = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSheet))
                .Cast<ViewSheet>()
                .ToList();

            foreach (ViewSheet s in sheets)
            {
                foreach (ElementId vpId in s.GetAllViewports())
                {
                    if (!(doc.GetElement(vpId) is Viewport vp)) continue;
                    long vId = RevitCompat.GetIdVal(vp.ViewId);
                    if (!map.ContainsKey(vId)) map[vId] = s.SheetNumber;
                }
            }
            return map;
        }

        private static View3D FindHeadroomView3D(Document doc)
        {
            List<View3D> views = new FilteredElementCollector(doc)
                .OfClass(typeof(View3D))
                .Cast<View3D>()
                .Where(v => !v.IsTemplate)
                .ToList();

            return views.FirstOrDefault(v => !v.IsPerspective && RevitCompat.ContainsIgnoreCase(v.Name, "{3D}"))
                ?? views.FirstOrDefault(v => !v.IsPerspective)
                ?? views.FirstOrDefault();
        }

        private static bool IsSeatingOrBleacherText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            return text.IndexOf("座席", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("看台", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("觀眾席", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("舞台階梯", StringComparison.OrdinalIgnoreCase) >= 0
                || text.IndexOf("景觀階梯", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsMinorOrSeatingStep(Document doc, Stairs stair, List<Room> seatingRooms)
        {
            if (stair == null) return false;
            string typeName = doc.GetElement(stair.GetTypeId())?.Name ?? "";
            string mark = stair.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? "";
            string comments = stair.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString() ?? "";
            if (IsSeatingOrBleacherText($"{typeName} {mark} {comments}")) return true;

            if (seatingRooms != null && seatingRooms.Count > 0)
            {
                BoundingBoxXYZ bb = stair.get_BoundingBox(null);
                if (bb != null)
                {
                    XYZ center = (bb.Min + bb.Max) * 0.5;
                    foreach (Room rm in seatingRooms)
                    {
                        try
                        {
                            if (rm.IsPointInRoom(center) || rm.IsPointInRoom(new XYZ(center.X, center.Y, bb.Min.Z + 1.0)))
                                return true;
                        }
                        catch { }
                    }
                }
            }

            if (stair.ActualRisersNumber <= 6 && RevitCompat.ContainsIgnoreCase(typeName, "小樓梯"))
            {
                try
                {
                    WorksetTable wt = doc.IsWorkshared ? doc.GetWorksetTable() : null;
                    if (wt != null && stair.WorksetId != null)
                    {
                        Workset ws = wt.GetWorkset(stair.WorksetId);
                        if (ws != null && RevitCompat.ContainsIgnoreCase(ws.Name, "exterior"))
                            return true;
                    }
                }
                catch { }
            }

            return false;
        }

        private static bool DetectAccessible(Document doc, Stairs stair, StairRules rules, string label)
        {
            string typeName = doc.GetElement(stair.GetTypeId())?.Name ?? "";
            string mark = stair.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? "";
            string comments = stair.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString() ?? "";
            string combined = $"{label} {typeName} {mark} {comments}";
            return rules.AccessibleKeywords.Any(k => RevitCompat.ContainsIgnoreCase(combined, k));
        }

        private static string BuildStairLabel(Document doc, Stairs stair, string baseLvl, string topLvl)
        {
            string mark = stair.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? "";
            string typeName = doc.GetElement(stair.GetTypeId())?.Name ?? "樓梯";
            string core = !string.IsNullOrWhiteSpace(mark) ? $"樓梯 {mark}" : typeName;
            string span = (!string.IsNullOrWhiteSpace(baseLvl) || !string.IsNullOrWhiteSpace(topLvl))
                ? $" ({baseLvl}~{topLvl})"
                : "";
            return core + span;
        }

        private static string GetParamElementName(Document doc, Element elem, BuiltInParameter bip)
        {
            Parameter p = elem.get_Parameter(bip);
            if (p == null || !p.HasValue) return "";
            ElementId eid = p.AsElementId();
            if (eid == null || eid == ElementId.InvalidElementId) return "";
            return doc.GetElement(eid)?.Name ?? "";
        }

        private static bool BoxesOverlap(BoundingBoxXYZ a, BoundingBoxXYZ b)
        {
            if (a == null || b == null) return false;
            double tol = RevitCompat.CmToFeet(20.0);
            return a.Min.X - tol <= b.Max.X && a.Max.X + tol >= b.Min.X
                && a.Min.Y - tol <= b.Max.Y && a.Max.Y + tol >= b.Min.Y
                && a.Min.Z - tol <= b.Max.Z && a.Max.Z + tol >= b.Min.Z;
        }
    }
}
