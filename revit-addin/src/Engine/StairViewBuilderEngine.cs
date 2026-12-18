using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;
using StairDetailStudio.Models;

namespace StairDetailStudio.Engine
{
    public static class StairViewBuilderEngine
    {
        public static StairViewBuilderPreflight GetPreflight(Document doc, StairRules rules)
        {
            if (doc == null) throw new ArgumentNullException(nameof(doc));
            if (rules == null) rules = new StairRules();

            var preflight = new StairViewBuilderPreflight
            {
                DocumentTitle = string.IsNullOrWhiteSpace(doc.Title) ? "Untitled.rvt" : doc.Title
            };

            List<Stairs> stairs = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Stairs)
                .WhereElementIsNotElementType()
                .OfType<Stairs>()
                .ToList();

            foreach (Stairs st in stairs)
            {
                string baseLvl = GetParamElementName(doc, st, BuiltInParameter.STAIRS_BASE_LEVEL_PARAM);
                string topLvl = GetParamElementName(doc, st, BuiltInParameter.STAIRS_TOP_LEVEL_PARAM);
                string mark = st.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? "";
                string typeName = doc.GetElement(st.GetTypeId())?.Name ?? "樓梯";
                string label = !string.IsNullOrWhiteSpace(mark) ? $"樓梯 {mark}" : typeName;
                string comments = st.get_Parameter(BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS)?.AsString() ?? "";
                string combined = $"{label} {typeName} {mark} {comments}";
                bool acc = rules.AccessibleKeywords.Any(k => RevitCompat.ContainsIgnoreCase(combined, k));

                double hFt = st.Height;
                if (hFt <= 1e-6)
                {
                    BoundingBoxXYZ box = st.get_BoundingBox(null);
                    if (box != null) hFt = Math.Max(0.0, box.Max.Z - box.Min.Z);
                }

                preflight.Stairs.Add(new StairSelectionItem
                {
                    StairId = RevitCompat.GetIdVal(st.Id),
                    Label = label,
                    LevelSpanText = $"{baseLvl}~{topLvl}",
                    HeightM = Math.Round(RevitCompat.FtToM(hFt), 2),
                    IsAccessible = acc,
                    IsSelected = true
                });
            }

            List<View> templates = new FilteredElementCollector(doc)
                .OfClass(typeof(View))
                .Cast<View>()
                .Where(v => v.IsTemplate)
                .ToList();

            preflight.PlanTemplates = templates
                .Where(v => v.ViewType == ViewType.FloorPlan)
                .OrderByDescending(v => rules.PlanTemplatePatterns.Any(p => RevitCompat.ContainsIgnoreCase(v.Name, p)))
                .ThenBy(v => v.Name)
                .Select(v => new NamedIdChoice { Id = RevitCompat.GetIdVal(v.Id), Name = v.Name })
                .ToList();

            preflight.SectionTemplates = templates
                .Where(v => v.ViewType == ViewType.Section)
                .OrderByDescending(v => rules.SectionTemplatePatterns.Any(p => RevitCompat.ContainsIgnoreCase(v.Name, p)))
                .ThenBy(v => v.Name)
                .Select(v => new NamedIdChoice { Id = RevitCompat.GetIdVal(v.Id), Name = v.Name })
                .ToList();

            preflight.TitleBlocks = new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_TitleBlocks)
                .WhereElementIsElementType()
                .OfType<FamilySymbol>()
                .OrderByDescending(s => RevitCompat.ContainsIgnoreCase(s.Name, "A1") || RevitCompat.ContainsIgnoreCase(s.FamilyName, "A1"))
                .ThenBy(s => $"{s.FamilyName} : {s.Name}")
                .Select(s => new NamedIdChoice
                {
                    Id = RevitCompat.GetIdVal(s.Id),
                    Name = $"{s.FamilyName} : {s.Name}"
                })
                .ToList();

            return preflight;
        }

        public static StairExecutionResult Execute(Document doc, StairViewBuilderOptions opt)
        {
            var res = new StairExecutionResult();
            if (doc == null)
            {
                res.ErrorMessage = "找不到作用中的 Revit 文件。";
                return res;
            }
            if (opt == null) opt = new StairViewBuilderOptions();

            StairRules rules = !string.IsNullOrWhiteSpace(opt.RulesFilePath) && System.IO.File.Exists(opt.RulesFilePath)
                ? StairRules.LoadFromFile(opt.RulesFilePath)
                : new StairRules();

            using (var tx = new Transaction(doc, "一鍵建立樓梯詳圖與A1排版"))
            {
                try
                {
                    tx.Start();

                    Stairs stair = ResolveTargetStair(doc, opt.SelectedStairId);
                    if (stair == null)
                    {
                        tx.RollBack();
                        res.ErrorMessage = "模型中找不到指定的樓梯元件。";
                        return res;
                    }

                    BoundingBoxXYZ stairBox = stair.get_BoundingBox(null);
                    if (stairBox == null)
                    {
                        tx.RollBack();
                        res.ErrorMessage = "無法取得樓梯 3D BoundingBox 範圍。";
                        return res;
                    }

                    string code = string.IsNullOrWhiteSpace(opt.StairCode) ? "A" : opt.StairCode.Trim();
                    double marginFt = RevitCompat.MmToFeet(rules.LayoutConfig.CropMarginMm);
                    int targetScale = rules.ExpectedScale > 0 ? rules.ExpectedScale : 50;

                    List<Level> spannedLevels = ResolveSpannedLevels(doc, stair, stairBox);
                    var createdPlanViews = new List<ViewPlan>();

                    if (opt.CreateFloorPlans)
                    {
                        ViewFamilyType planVft = FindViewFamilyType(doc, ViewFamily.FloorPlan);
                        if (planVft == null)
                        {
                            tx.RollBack();
                            res.ErrorMessage = "專案內找不到樓板平面圖（FloorPlan）ViewFamilyType。";
                            return res;
                        }

                        foreach (Level lvl in spannedLevels)
                        {
                            ViewPlan vp = ViewPlan.Create(doc, planVft.Id, lvl.Id);
                            string baseName = $"{rules.LayoutConfig.PlanViewNamePrefix}{code} {lvl.Name}{(opt.IsAccessibleStair ? " (無障礙)" : "")}";
                            vp.Name = EnsureUniqueViewName(doc, baseName);

                            if (opt.PlanTemplateId > 0)
                            {
                                Element tmpl = doc.GetElement(RevitCompat.ToElementId(opt.PlanTemplateId));
                                if (tmpl is View tv && tv.IsTemplate)
                                {
                                    vp.ViewTemplateId = tv.Id;
                                }
                            }

                            TrySetScale(vp, targetScale);
                            TrySetViewCrop(vp, stairBox, marginFt, cropActive: true, cropVisible: false, annoCrop: false);
                            TrySetStringParam(vp, BuiltInParameter.VIEW_DESCRIPTION, $"樓梯 {code} {lvl.Name} 平面詳圖");

                            createdPlanViews.Add(vp);
                            res.Logs.Add($"已建立平面詳圖：{vp.Name} (1:{vp.Scale})");
                        }
                    }

                    ViewSection masterSection = null;
                    var sheetSections = new List<View>();

                    if (opt.CreateSectionView)
                    {
                        ViewFamilyType secVft = FindViewFamilyType(doc, ViewFamily.Section);
                        if (secVft == null)
                        {
                            tx.RollBack();
                            res.ErrorMessage = "專案內找不到剖面圖（Section）ViewFamilyType。";
                            return res;
                        }

                        BoundingBoxXYZ secBox = BuildSectionBoundingBox(stairBox, marginFt);
                        masterSection = ViewSection.CreateSection(doc, secVft.Id, secBox);
                        string secBaseName = $"{rules.LayoutConfig.PlanViewNamePrefix}{code} 剖面圖";
                        masterSection.Name = EnsureUniqueViewName(doc, secBaseName);

                        if (opt.SectionTemplateId > 0)
                        {
                            Element tmpl = doc.GetElement(RevitCompat.ToElementId(opt.SectionTemplateId));
                            if (tmpl is View tv && tv.IsTemplate)
                            {
                                masterSection.ViewTemplateId = tv.Id;
                            }
                        }

                        TrySetScale(masterSection, targetScale);
                        TrySetParamBool(masterSection, (v) => v.CropBoxActive = true);
                        TrySetIntParam(masterSection, BuiltInParameter.VIEWER_ANNOTATION_CROP_ACTIVE, 1);
                        TrySetStringParam(masterSection, BuiltInParameter.VIEW_DESCRIPTION, $"樓梯 {code} 剖面詳圖");

                        res.Logs.Add($"已建立主剖面視圖：{masterSection.Name} (1:{masterSection.Scale})");

                        double totalHeightM = RevitCompat.FtToM(Math.Max(0.0, stairBox.Max.Z - stairBox.Min.Z));
                        if (opt.SplitSectionIntoDependentViews && (totalHeightM >= rules.LayoutConfig.SectionSplitHeightThresholdM || spannedLevels.Count >= 3))
                        {
                            ElementId d1Id = masterSection.Duplicate(ViewDuplicateOption.AsDependent);
                            ElementId d2Id = masterSection.Duplicate(ViewDuplicateOption.AsDependent);

                            var dep1 = doc.GetElement(d1Id) as ViewSection;
                            var dep2 = doc.GetElement(d2Id) as ViewSection;

                            if (dep1 != null && dep2 != null)
                            {
                                dep1.Name = EnsureUniqueViewName(doc, $"{masterSection.Name} - 從屬 1");
                                dep2.Name = EnsureUniqueViewName(doc, $"{masterSection.Name} - 從屬 2");

                                SplitDependentSectionCrops(masterSection, dep1, dep2);

                                PlaceConnectorTextNote(doc, dep1, $"接 ② @ {opt.SectionSheetNumber}", isUpperEnd: true);
                                PlaceConnectorTextNote(doc, dep2, $"接 ① @ {opt.SectionSheetNumber}", isUpperEnd: false);

                                sheetSections.Add(dep1);
                                sheetSections.Add(dep2);
                                res.Logs.Add($"已依總高 {totalHeightM:F1}m 拆分為從屬視圖：{dep1.Name}、{dep2.Name}，並附接續標記。");
                            }
                            else
                            {
                                sheetSections.Add(masterSection);
                            }
                        }
                        else
                        {
                            sheetSections.Add(masterSection);
                        }
                    }

                    if (opt.CreateA1Sheets)
                    {
                        ElementId tbId = ResolveTitleBlockId(doc, opt.TitleBlockId);
                        if (tbId == ElementId.InvalidElementId)
                        {
                            res.Logs.Add("提醒：模型內無可用圖框（OST_TitleBlocks），已略過圖紙建立，詳圖視圖仍已保留。");
                        }
                        else
                        {
                            if (createdPlanViews.Count > 0)
                            {
                                PlacePlanViewsOnA1Sheets(doc, tbId, code, opt.PlanSheetNumber, createdPlanViews, rules.LayoutConfig.PlanViewportFractions, res.Logs);
                            }
                            if (sheetSections.Count > 0)
                            {
                                PlaceSectionViewsOnA1Sheet(doc, tbId, code, opt.SectionSheetNumber, sheetSections, res.Logs);
                            }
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

        private static void PlacePlanViewsOnA1Sheets(
            Document doc,
            ElementId tbId,
            string code,
            string baseSheetNo,
            List<ViewPlan> plans,
            List<double[]> fractions,
            List<string> logs)
        {
            if (fractions == null || fractions.Count == 0)
            {
                fractions = new List<double[]>
                {
                    new[] { 0.21, 0.24 },
                    new[] { 0.21, 0.71 },
                    new[] { 0.56, 0.25 },
                    new[] { 0.65, 0.67 }
                };
            }

            int sheetIdx = 0;
            for (int i = 0; i < plans.Count; i += 4)
            {
                string rawNo = sheetIdx == 0 ? baseSheetNo : $"{baseSheetNo}-{sheetIdx + 1}";
                string sheetNo = EnsureUniqueSheetNumber(doc, rawNo);
                ViewSheet sheet = ViewSheet.Create(doc, tbId);
                sheet.SheetNumber = sheetNo;
                sheet.Name = $"樓梯 {code} 平面詳圖" + (sheetIdx > 0 ? $" ({sheetIdx + 1})" : "");

                var (minX, minY, width, height) = MeasureSheetPaperBox(doc, sheet);

                int countOnSheet = Math.Min(4, plans.Count - i);
                for (int slot = 0; slot < countOnSheet; slot++)
                {
                    ViewPlan vp = plans[i + slot];
                    double[] frac = fractions[slot % fractions.Count];
                    XYZ pos = new XYZ(minX + frac[0] * width, minY + frac[1] * height, 0);
                    if (Viewport.CanAddViewToSheet(doc, sheet.Id, vp.Id))
                    {
                        Viewport.Create(doc, sheet.Id, vp.Id, pos);
                    }
                }

                logs.Add($"已建立平面圖紙 {sheet.SheetNumber} ({sheet.Name})，依 ①左下→②左上→③右下→④右上配置 {countOnSheet} 張視埠。");
                sheetIdx++;
            }
        }

        private static void PlaceSectionViewsOnA1Sheet(
            Document doc,
            ElementId tbId,
            string code,
            string baseSheetNo,
            List<View> sections,
            List<string> logs)
        {
            string sheetNo = EnsureUniqueSheetNumber(doc, baseSheetNo);
            ViewSheet sheet = ViewSheet.Create(doc, tbId);
            sheet.SheetNumber = sheetNo;
            sheet.Name = $"樓梯 {code} 剖面詳圖";

            var (minX, minY, width, height) = MeasureSheetPaperBox(doc, sheet);
            int n = sections.Count;
            for (int i = 0; i < n; i++)
            {
                View sv = sections[i];
                double fx = n == 1 ? 0.48 : (0.28 + i * (0.42 / Math.Max(1, n - 1)));
                XYZ pos = new XYZ(minX + fx * width, minY + 0.50 * height, 0);
                if (Viewport.CanAddViewToSheet(doc, sheet.Id, sv.Id))
                {
                    Viewport.Create(doc, sheet.Id, sv.Id, pos);
                }
            }

            logs.Add($"已建立剖面圖紙 {sheet.SheetNumber} ({sheet.Name})，置入 {n} 張剖面視埠。");
        }

        private static (double minX, double minY, double width, double height) MeasureSheetPaperBox(Document doc, ViewSheet sheet)
        {
            var tbInstances = new FilteredElementCollector(doc, sheet.Id)
                .OfCategory(BuiltInCategory.OST_TitleBlocks)
                .WhereElementIsNotElementType()
                .ToList();

            foreach (Element e in tbInstances)
            {
                BoundingBoxXYZ b = e.get_BoundingBox(sheet);
                if (b != null && (b.Max.X - b.Min.X) > 0.5 && (b.Max.Y - b.Min.Y) > 0.5)
                {
                    return (b.Min.X, b.Min.Y, b.Max.X - b.Min.X, b.Max.Y - b.Min.Y);
                }
            }

            // Standard ISO A1 paper (841mm x 594mm) fallback
            return (0.0, 0.0, RevitCompat.MmToFeet(841.0), RevitCompat.MmToFeet(594.0));
        }

        private static void SplitDependentSectionCrops(ViewSection master, ViewSection dep1, ViewSection dep2)
        {
            BoundingBoxXYZ mBox = master.CropBox;
            if (mBox == null) return;

            double minY = mBox.Min.Y;
            double maxY = mBox.Max.Y;
            double midY = (minY + maxY) * 0.5;
            double overlapFt = RevitCompat.CmToFeet(150.0);

            var box1 = new BoundingBoxXYZ
            {
                Transform = mBox.Transform,
                Min = mBox.Min,
                Max = new XYZ(mBox.Max.X, Math.Min(maxY, midY + overlapFt), mBox.Max.Z)
            };
            var box2 = new BoundingBoxXYZ
            {
                Transform = mBox.Transform,
                Min = new XYZ(mBox.Min.X, Math.Max(minY, midY - overlapFt), mBox.Min.Z),
                Max = mBox.Max
            };

            dep1.CropBoxActive = true;
            dep1.CropBox = box1;
            dep2.CropBoxActive = true;
            dep2.CropBox = box2;
        }

        private static void PlaceConnectorTextNote(Document doc, ViewSection view, string text, bool isUpperEnd)
        {
            ElementId textTypeId = new FilteredElementCollector(doc).OfClass(typeof(TextNoteType)).FirstElementId();
            if (textTypeId == null || textTypeId == ElementId.InvalidElementId) return;

            BoundingBoxXYZ cbox = view.CropBox;
            if (cbox == null) return;

            double localX = (cbox.Min.X + cbox.Max.X) * 0.5;
            double localY = isUpperEnd ? (cbox.Max.Y - RevitCompat.CmToFeet(30)) : (cbox.Min.Y + RevitCompat.CmToFeet(30));
            XYZ worldPt = cbox.Transform.OfPoint(new XYZ(localX, localY, 0));

            // Project strictly onto section plane
            XYZ delta = worldPt - view.Origin;
            XYZ onPlane = view.Origin + delta.DotProduct(view.RightDirection) * view.RightDirection + delta.DotProduct(view.UpDirection) * view.UpDirection;
            TextNote.Create(doc, view.Id, onPlane, text, textTypeId);
        }

        private static BoundingBoxXYZ BuildSectionBoundingBox(BoundingBoxXYZ stairBox, double marginFt)
        {
            XYZ min = stairBox.Min;
            XYZ max = stairBox.Max;
            double cx = (min.X + max.X) * 0.5;
            double cy = (min.Y + max.Y) * 0.5;
            double dx = Math.Max(0.5, max.X - min.X);
            double dy = Math.Max(0.5, max.Y - min.Y);
            double dz = Math.Max(3.0, max.Z - min.Z);

            bool alongX = dx >= dy;
            XYZ right = alongX ? XYZ.BasisX : XYZ.BasisY;
            XYZ up = XYZ.BasisZ;
            XYZ viewDir = right.CrossProduct(up).Normalize();

            var tr = Transform.Identity;
            tr.Origin = new XYZ(cx, cy, min.Z);
            tr.BasisX = right;
            tr.BasisY = up;
            tr.BasisZ = viewDir;

            double halfFlight = (alongX ? dx : dy) * 0.5 + marginFt;
            double halfWidth = (alongX ? dy : dx) * 0.5 + marginFt;

            return new BoundingBoxXYZ
            {
                Transform = tr,
                Min = new XYZ(-halfFlight, -RevitCompat.CmToFeet(150), -halfWidth),
                Max = new XYZ(halfFlight, dz + RevitCompat.CmToFeet(320), halfWidth)
            };
        }

        private static Stairs ResolveTargetStair(Document doc, long selectedStairId)
        {
            if (selectedStairId > 0)
            {
                Element e = doc.GetElement(RevitCompat.ToElementId(selectedStairId));
                if (e is Stairs s) return s;
            }
            return new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_Stairs)
                .WhereElementIsNotElementType()
                .OfType<Stairs>()
                .FirstOrDefault();
        }

        private static List<Level> ResolveSpannedLevels(Document doc, Stairs stair, BoundingBoxXYZ stairBox)
        {
            List<Level> allLevels = new FilteredElementCollector(doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .OrderBy(l => l.Elevation)
                .ToList();

            double zMin = stairBox.Min.Z - RevitCompat.CmToFeet(50);
            double zMax = stairBox.Max.Z + RevitCompat.CmToFeet(50);

            List<Level> matched = allLevels
                .Where(l => l.Elevation >= zMin && l.Elevation <= zMax)
                .ToList();

            if (matched.Count == 0)
            {
                ElementId baseId = stair.get_Parameter(BuiltInParameter.STAIRS_BASE_LEVEL_PARAM)?.AsElementId();
                if (baseId != null && doc.GetElement(baseId) is Level bl) matched.Add(bl);
            }
            if (matched.Count == 0 && allLevels.Count > 0)
            {
                matched.Add(allLevels[0]);
            }
            return matched;
        }

        private static ViewFamilyType FindViewFamilyType(Document doc, ViewFamily family)
        {
            return new FilteredElementCollector(doc)
                .OfClass(typeof(ViewFamilyType))
                .Cast<ViewFamilyType>()
                .FirstOrDefault(vft => vft.ViewFamily == family);
        }

        private static ElementId ResolveTitleBlockId(Document doc, long preferredId)
        {
            if (preferredId > 0)
            {
                Element e = doc.GetElement(RevitCompat.ToElementId(preferredId));
                if (e is FamilySymbol) return e.Id;
            }
            return new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_TitleBlocks)
                .WhereElementIsElementType()
                .FirstElementId() ?? ElementId.InvalidElementId;
        }

        private static void TrySetViewCrop(View vp, BoundingBoxXYZ stairBox, double marginFt, bool cropActive, bool cropVisible, bool annoCrop)
        {
            TrySetParamBool(vp, v =>
            {
                v.CropBoxActive = cropActive;
                v.CropBoxVisible = cropVisible;
            });

            TrySetIntParam(vp, BuiltInParameter.VIEWER_ANNOTATION_CROP_ACTIVE, annoCrop ? 1 : 0);

            BoundingBoxXYZ current = vp.CropBox;
            if (current != null)
            {
                var updated = new BoundingBoxXYZ
                {
                    Transform = current.Transform,
                    Min = new XYZ(stairBox.Min.X - marginFt, stairBox.Min.Y - marginFt, current.Min.Z),
                    Max = new XYZ(stairBox.Max.X + marginFt, stairBox.Max.Y + marginFt, current.Max.Z)
                };
                if (updated.Min.X < updated.Max.X && updated.Min.Y < updated.Max.Y && updated.Min.Z < updated.Max.Z)
                {
                    TrySetParamBool(vp, v => v.CropBox = updated);
                }
            }
        }

        private static void TrySetScale(View v, int scale)
        {
            try
            {
                Parameter p = v.get_Parameter(BuiltInParameter.VIEW_SCALE);
                if (p != null && !p.IsReadOnly)
                {
                    v.Scale = scale;
                }
            }
            catch { }
        }

        private static void TrySetParamBool(View v, Action<View> action)
        {
            try { action(v); } catch { }
        }

        private static void TrySetIntParam(Element e, BuiltInParameter bip, int val)
        {
            try
            {
                Parameter p = e.get_Parameter(bip);
                if (p != null && !p.IsReadOnly) p.Set(val);
            }
            catch { }
        }

        private static void TrySetStringParam(Element e, BuiltInParameter bip, string val)
        {
            try
            {
                Parameter p = e.get_Parameter(bip);
                if (p != null && !p.IsReadOnly) p.Set(val);
            }
            catch { }
        }

        private static string EnsureUniqueViewName(Document doc, string baseName)
        {
            var existing = new HashSet<string>(
                new FilteredElementCollector(doc).OfClass(typeof(View)).Cast<View>().Select(v => v.Name),
                StringComparer.OrdinalIgnoreCase);

            string candidate = baseName;
            int idx = 2;
            while (existing.Contains(candidate))
            {
                candidate = $"{baseName} ({idx++})";
            }
            return candidate;
        }

        private static string EnsureUniqueSheetNumber(Document doc, string baseNo)
        {
            var existing = new HashSet<string>(
                new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>().Select(s => s.SheetNumber),
                StringComparer.OrdinalIgnoreCase);

            string candidate = string.IsNullOrWhiteSpace(baseNo) ? "AR5-01A" : baseNo.Trim();
            int idx = 2;
            while (existing.Contains(candidate))
            {
                candidate = $"{baseNo}-{idx++}";
            }
            return candidate;
        }

        private static string GetParamElementName(Document doc, Element elem, BuiltInParameter bip)
        {
            Parameter p = elem.get_Parameter(bip);
            if (p == null || !p.HasValue) return "";
            ElementId eid = p.AsElementId();
            if (eid == null || eid == ElementId.InvalidElementId) return "";
            return doc.GetElement(eid)?.Name ?? "";
        }
    }
}
