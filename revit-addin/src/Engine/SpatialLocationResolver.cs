using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;

namespace StairDetailStudio.Engine
{
    public sealed class SpatialLocationResolver
    {
        private sealed class CachedRoom
        {
            public Room Room;
            public long LevelId;
            public string LevelName;
            public double ElevationFt;
            public string Label;
            public XYZ Center;
        }

        private sealed class CachedArea
        {
            public Area Area;
            public long LevelId;
            public string LevelName;
            public string Label;
            public List<double[]> LoopFt;
            public XYZ Center;
        }

        private readonly Document _doc;
        private readonly List<Phase> _phases;
        private readonly List<CachedRoom> _rooms = new List<CachedRoom>();
        private readonly List<CachedArea> _areas = new List<CachedArea>();
        private readonly List<Level> _levels;
        private readonly Dictionary<long, string> _viewToSheet = new Dictionary<long, string>();
        private readonly Dictionary<long, string> _levelNames = new Dictionary<long, string>();

        public SpatialLocationResolver(Document doc)
        {
            _doc = doc ?? throw new ArgumentNullException(nameof(doc));
            _phases = new List<Phase>();
            if (doc.Phases != null)
            {
                foreach (Phase p in doc.Phases) _phases.Add(p);
                _phases.Reverse();
            }

            _levels = new FilteredElementCollector(doc)
                .OfClass(typeof(Level))
                .Cast<Level>()
                .OrderBy(l => l.Elevation)
                .ToList();
            foreach (Level lv in _levels)
            {
                _levelNames[RevitCompat.GetIdVal(lv.Id)] = lv.Name ?? "";
            }

            foreach (ViewSheet sh in new FilteredElementCollector(doc).OfClass(typeof(ViewSheet)).Cast<ViewSheet>())
            {
                string shText = $"圖紙 {sh.SheetNumber} {sh.Name}".Trim();
                foreach (ElementId vpId in sh.GetAllViewports())
                {
                    if (doc.GetElement(vpId) is Viewport vp)
                    {
                        long vid = RevitCompat.GetIdVal(vp.ViewId);
                        if (vid > 0 && !_viewToSheet.ContainsKey(vid)) _viewToSheet[vid] = shText;
                    }
                }
            }

            foreach (Room r in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Rooms).WhereElementIsNotElementType().OfType<Room>())
            {
                if (r.Location == null || r.Area <= 1e-4) continue;
                long lid = RevitCompat.GetIdVal(r.LevelId);
                Level lv = r.Level;
                string lvName = lv != null ? (lv.Name ?? "") : GetLevelName(lid);
                XYZ pt = (r.Location as LocationPoint)?.Point ?? GetCenter(r);
                _rooms.Add(new CachedRoom
                {
                    Room = r,
                    LevelId = lid,
                    LevelName = lvName,
                    ElevationFt = lv != null ? lv.Elevation : (pt != null ? pt.Z : 0),
                    Label = FormatRoomLabel(r, lvName),
                    Center = pt
                });
            }

            var bOpts = new SpatialElementBoundaryOptions();
            foreach (Area a in new FilteredElementCollector(doc).OfCategory(BuiltInCategory.OST_Areas).WhereElementIsNotElementType().OfType<Area>())
            {
                if (a.Location == null || a.Area <= 1e-4) continue;
                long lid = RevitCompat.GetIdVal(a.LevelId);
                string lvName = GetLevelName(lid);
                List<double[]> loop = null;
                try
                {
                    IList<IList<BoundarySegment>> segs = a.GetBoundarySegments(bOpts);
                    if (segs != null && segs.Count > 0 && segs[0].Count >= 3)
                    {
                        loop = segs[0].Select(s => { XYZ ep = s.GetCurve()?.GetEndPoint(0); return ep == null ? null : new[] { ep.X, ep.Y }; }).Where(x => x != null).ToList();
                    }
                }
                catch { }
                _areas.Add(new CachedArea
                {
                    Area = a,
                    LevelId = lid,
                    LevelName = lvName,
                    Label = FormatAreaLabel(a, lvName),
                    LoopFt = loop,
                    Center = (a.Location as LocationPoint)?.Point ?? GetCenter(a)
                });
            }
        }

        public string ResolveElementName(Element el)
        {
            if (el == null) return "";
            if (el is Room r) return $"房間「{CleanRoomName(r)}」";
            if (el is Area a) return $"面積「{CleanAreaName(a)}」";
            if (el is ViewSheet vs) return $"圖紙 {vs.SheetNumber} {vs.Name}".Trim();
            if (el is View v) return $"視圖「{v.Name}」";
            if (el is Stairs st)
            {
                string mk = st.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? "";
                string tn = _doc.GetElement(st.GetTypeId())?.Name ?? st.Name ?? "樓梯";
                return !string.IsNullOrWhiteSpace(mk) ? $"樓梯 {mk} ({tn})" : $"樓梯 ({tn})";
            }
            if (el is StairsRun run)
            {
                Stairs parent = run.GetStairs();
                string pName = parent != null ? ResolveElementName(parent) : "樓梯";
                return $"{pName} 梯段 ({run.ActualRisersNumber}階)";
            }

            string cat = el.Category?.Name ?? el.GetType().Name;
            string mark = el.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? "";
            if (el is FamilyInstance fi)
            {
                string fam = fi.Symbol?.FamilyName ?? "";
                string typ = fi.Symbol?.Name ?? fi.Name ?? "";
                string ft = string.IsNullOrWhiteSpace(fam) ? typ : $"{fam} : {typ}";
                return string.IsNullOrWhiteSpace(mark) ? $"{cat} ({ft})" : $"{cat} {mark} ({ft})";
            }

            Element typeEl = _doc.GetElement(el.GetTypeId());
            string typeName = typeEl?.Name ?? el.Name ?? "";
            if (!string.IsNullOrWhiteSpace(mark)) return $"{cat} {mark} ({typeName})";
            return !string.IsNullOrWhiteSpace(typeName) ? $"{cat} ({typeName})" : cat;
        }

        public string ResolveSpaceLocation(Element el, XYZ fallbackPoint = null, string fallbackLevel = "")
        {
            if (el == null)
            {
                if (fallbackPoint != null) return ProbePointSpace(fallbackPoint, -1, fallbackLevel, false);
                return !string.IsNullOrWhiteSpace(fallbackLevel) ? fallbackLevel : "全棟 / 專案模型";
            }

            if (el is Room r) return FormatRoomLabel(r, r.Level?.Name ?? GetLevelName(RevitCompat.GetIdVal(r.LevelId)));
            if (el is Area a)
            {
                string baseLbl = FormatAreaLabel(a, GetLevelName(RevitCompat.GetIdVal(a.LevelId)));
                XYZ apt = (a.Location as LocationPoint)?.Point ?? GetCenter(a);
                if (apt != null)
                {
                    string rm = ProbePointRoomOnly(apt, RevitCompat.GetIdVal(a.LevelId));
                    if (!string.IsNullOrWhiteSpace(rm) && !baseLbl.Contains(rm)) return $"{baseLbl}｜{rm}";
                }
                return baseLbl;
            }
            if (el is ViewSheet vs) return $"圖紙 {vs.SheetNumber} {vs.Name}".Trim();
            if (el is View v)
            {
                long vid = RevitCompat.GetIdVal(v.Id);
                string sh = _viewToSheet.TryGetValue(vid, out string sn) ? $" / {sn}" : "";
                string lv = v.GenLevel != null ? $"{v.GenLevel.Name} " : "";
                return $"{lv}（視圖：{v.Name}{sh}）".Trim();
            }

            if (el is FamilyInstance fi)
            {
                string lvName = GetLevelName(RevitCompat.GetIdVal(fi.LevelId));
                string pair = ResolveFamilyInstanceRooms(fi, lvName);
                if (!string.IsNullOrWhiteSpace(pair)) return pair;
            }

            if (el.OwnerViewId != null && el.OwnerViewId != ElementId.InvalidElementId && _doc.GetElement(el.OwnerViewId) is View ov)
            {
                XYZ vpt = GetCenter(el) ?? fallbackPoint;
                if (vpt != null && ov.GenLevel != null)
                {
                    string hit = ProbePointRoomOnly(vpt, RevitCompat.GetIdVal(ov.GenLevel.Id));
                    if (!string.IsNullOrWhiteSpace(hit)) return hit;
                }
                long ovId = RevitCompat.GetIdVal(ov.Id);
                string sh = _viewToSheet.TryGetValue(ovId, out string sn) ? $" / {sn}" : "";
                string lv = ov.GenLevel != null ? $"{ov.GenLevel.Name} " : "";
                return $"{lv}（視圖：{ov.Name}{sh}）".Trim();
            }

            XYZ pt = fallbackPoint ?? GetCenter(el);
            long lvlId = RevitCompat.GetIdVal(el.LevelId);
            if (lvlId <= 0 && el is Stairs st)
            {
                ElementId bid = st.get_Parameter(BuiltInParameter.STAIRS_BASE_LEVEL_PARAM)?.AsElementId();
                lvlId = RevitCompat.GetIdVal(bid);
            }
            if (lvlId <= 0 && el is StairsRun sr)
            {
                Stairs p = sr.GetStairs();
                if (p != null) lvlId = RevitCompat.GetIdVal(p.get_Parameter(BuiltInParameter.STAIRS_BASE_LEVEL_PARAM)?.AsElementId());
            }

            string levelLabel = lvlId > 0 ? GetLevelName(lvlId) : fallbackLevel;
            bool checkNeighbors = el is Wall || el is Stairs || el is StairsRun || el is Railing;
            if (pt != null) return ProbePointSpace(pt, lvlId, levelLabel, checkNeighbors);
            return !string.IsNullOrWhiteSpace(levelLabel) ? $"{levelLabel}（未配置房間區）" : "全棟 / 專案模型";
        }

        public void EnrichResult(Models.StairAuditResult res, Models.StairModelSnapshot snap)
        {
            if (res == null) return;
            var stairSpaceMap = new Dictionary<long, string>();
            if (snap?.Stairs != null)
            {
                foreach (Models.StairElementSnapshot s in snap.Stairs)
                {
                    Element el = _doc.GetElement(RevitCompat.ToElementId(s.StairId));
                    string sp = ResolveSpaceLocation(el, null, s.BaseLevel);
                    s.SpaceLocation = sp;
                    stairSpaceMap[s.StairId] = sp;
                }
            }

            if (res.RunRows != null)
            {
                foreach (Models.StairRunCheckRow rr in res.RunRows)
                {
                    Element el = _doc.GetElement(RevitCompat.ToElementId(rr.RunId)) ?? _doc.GetElement(RevitCompat.ToElementId(rr.StairId));
                    rr.SpaceLocation = ResolveSpaceLocation(el, null, stairSpaceMap.TryGetValue(rr.StairId, out string fs) ? fs : "");
                }
            }

            if (res.HeadroomRows != null)
            {
                foreach (Models.StairHeadroomCheckRow hr in res.HeadroomRows)
                {
                    Element el = _doc.GetElement(RevitCompat.ToElementId(hr.StairId));
                    hr.SpaceLocation = stairSpaceMap.TryGetValue(hr.StairId, out string sp) ? sp : ResolveSpaceLocation(el);
                }
            }

            if (res.Issues != null)
            {
                foreach (Models.StairIssueItem iss in res.Issues)
                {
                    var spaces = new List<string>();
                    var names = new List<string>();

                    if (iss.ElementIds != null && iss.ElementIds.Count > 0)
                    {
                        foreach (long eid in iss.ElementIds.Take(6))
                        {
                            Element el = _doc.GetElement(RevitCompat.ToElementId(eid));
                            if (el == null) continue;
                            string sp = ResolveSpaceLocation(el);
                            string nm = ResolveElementName(el);
                            if (!string.IsNullOrWhiteSpace(sp) && !spaces.Contains(sp)) spaces.Add(sp);
                            if (!string.IsNullOrWhiteSpace(nm) && !names.Contains(nm)) names.Add(nm);
                        }
                    }

                    if (iss.ViewId > 0 && _doc.GetElement(RevitCompat.ToElementId(iss.ViewId)) is View v)
                    {
                        string vsp = ResolveSpaceLocation(v);
                        string vnm = ResolveElementName(v);
                        if (spaces.Count == 0 && !string.IsNullOrWhiteSpace(vsp)) spaces.Add(vsp);
                        if (names.Count == 0 && !string.IsNullOrWhiteSpace(vnm)) names.Add(vnm);
                    }

                    if (spaces.Count > 0) iss.SpaceLocation = JoinLimited(spaces);
                    else if (string.IsNullOrWhiteSpace(iss.SpaceLocation)) iss.SpaceLocation = "全棟 / 專案模型";

                    if (names.Count > 0) iss.ElementName = JoinLimited(names);
                    else if (string.IsNullOrWhiteSpace(iss.ElementName)) iss.ElementName = !string.IsNullOrWhiteSpace(iss.TargetName) ? iss.TargetName : "專案模型";
                }
            }
        }

        private string ResolveFamilyInstanceRooms(FamilyInstance fi, string fallbackLevel)
        {
            foreach (Phase ph in _phases)
            {
                try
                {
                    Room fr = fi.get_FromRoom(ph);
                    Room tr = fi.get_ToRoom(ph);
                    if (fr != null && tr != null && fr.Id != tr.Id)
                    {
                        string lv = !string.IsNullOrWhiteSpace(fallbackLevel) ? fallbackLevel : (fr.Level?.Name ?? "");
                        return PrefixLevel(lv, $"{CleanRoomName(fr)} ↔ {CleanRoomName(tr)}");
                    }
                    if (fr != null) return FormatRoomLabel(fr, !string.IsNullOrWhiteSpace(fallbackLevel) ? fallbackLevel : (fr.Level?.Name ?? ""));
                    if (tr != null) return FormatRoomLabel(tr, !string.IsNullOrWhiteSpace(fallbackLevel) ? fallbackLevel : (tr.Level?.Name ?? ""));
                    Room rm = fi.get_Room(ph);
                    if (rm != null) return FormatRoomLabel(rm, !string.IsNullOrWhiteSpace(fallbackLevel) ? fallbackLevel : (rm.Level?.Name ?? ""));
                }
                catch { }
            }
            return "";
        }

        private string ProbePointSpace(XYZ pt, long levelId, string levelLabel, bool checkNeighbors)
        {
            List<CachedRoom> candidates = GetCandidateRooms(pt, levelId);
            if (string.IsNullOrWhiteSpace(levelLabel) && candidates.Count > 0) levelLabel = candidates[0].LevelName;
            if (string.IsNullOrWhiteSpace(levelLabel)) levelLabel = InferLevelName(pt.Z);

            var hits = new List<string>();
            foreach (CachedRoom cr in candidates)
            {
                if (IsInsideRoom(cr, pt))
                {
                    if (!hits.Contains(cr.Label)) hits.Add(cr.Label);
                }
            }

            if (hits.Count == 0 && checkNeighbors)
            {
                double off = RevitCompat.CmToFeet(60.0);
                XYZ[] probes = { pt + new XYZ(off, 0, 0), pt - new XYZ(off, 0, 0), pt + new XYZ(0, off, 0), pt - new XYZ(0, off, 0) };
                foreach (XYZ pr in probes)
                {
                    foreach (CachedRoom cr in candidates)
                    {
                        if (IsInsideRoom(cr, pr) && !hits.Contains(cr.Label)) hits.Add(cr.Label);
                    }
                }
            }

            if (hits.Count >= 2) return $"{hits[0]} ↔ {hits[1]}";
            if (hits.Count == 1) return hits[0];

            // Area fallback
            foreach (CachedArea ca in _areas)
            {
                if (levelId > 0 && ca.LevelId != levelId) continue;
                if (ca.LoopFt != null && PointInPoly(pt.X, pt.Y, ca.LoopFt)) return ca.Label;
            }

            // Nearest room fallback within 15 m (~49.2 ft)
            CachedRoom nearest = null;
            double best = 49.2;
            foreach (CachedRoom cr in candidates)
            {
                if (cr.Center == null) continue;
                double d = Math.Sqrt(Math.Pow(pt.X - cr.Center.X, 2) + Math.Pow(pt.Y - cr.Center.Y, 2));
                if (d < best) { best = d; nearest = cr; }
            }
            if (nearest != null) return $"{levelLabel} 鄰近：{nearest.Label}".Trim();

            return !string.IsNullOrWhiteSpace(levelLabel) ? $"{levelLabel}（未配置房間區）" : "全棟 / 專案模型";
        }

        private string ProbePointRoomOnly(XYZ pt, long levelId)
        {
            foreach (CachedRoom cr in GetCandidateRooms(pt, levelId))
            {
                if (IsInsideRoom(cr, pt)) return cr.Label;
            }
            return "";
        }

        private List<CachedRoom> GetCandidateRooms(XYZ pt, long levelId)
        {
            if (levelId > 0)
            {
                List<CachedRoom> sameLvl = _rooms.Where(r => r.LevelId == levelId).ToList();
                if (sameLvl.Count > 0) return sameLvl;
            }
            return _rooms.Where(r => pt.Z >= r.ElevationFt - 2.0 && pt.Z <= r.ElevationFt + 18.0).ToList();
        }

        private static bool IsInsideRoom(CachedRoom cr, XYZ pt)
        {
            try
            {
                if (cr.Room.IsPointInRoom(pt)) return true;
                XYZ lifted = new XYZ(pt.X, pt.Y, cr.ElevationFt + 3.28);
                return cr.Room.IsPointInRoom(lifted);
            }
            catch { return false; }
        }

        private string GetLevelName(long levelId) => levelId > 0 && _levelNames.TryGetValue(levelId, out string n) ? n : "";

        private string InferLevelName(double zFt)
        {
            Level best = null;
            double bestDiff = double.MaxValue;
            foreach (Level lv in _levels)
            {
                double diff = Math.Abs(zFt - lv.Elevation);
                if (diff < bestDiff) { bestDiff = diff; best = lv; }
            }
            return best != null ? (best.Name ?? "") : "";
        }

        private static XYZ GetCenter(Element el)
        {
            if (el == null) return null;
            if (el.Location is LocationPoint lp) return lp.Point;
            if (el.Location is LocationCurve lc && lc.Curve != null) return lc.Curve.Evaluate(0.5, true);
            try
            {
                BoundingBoxXYZ bb = el.get_BoundingBox(null);
                if (bb != null) return (bb.Min + bb.Max) * 0.5;
            }
            catch { }
            return null;
        }

        private static string CleanRoomName(Room r)
        {
            string nm = r.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? r.Name ?? "";
            string num = r.Number ?? "";
            return string.IsNullOrWhiteSpace(num) ? nm.Trim() : $"{nm.Trim()} ({num.Trim()})";
        }

        private static string CleanAreaName(Area a)
        {
            string nm = a.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? a.Name ?? "";
            return nm.Trim();
        }

        private static string FormatRoomLabel(Room r, string lvName) => PrefixLevel(lvName, CleanRoomName(r));
        private static string FormatAreaLabel(Area a, string lvName) => PrefixLevel(lvName, CleanAreaName(a));

        private static string PrefixLevel(string lv, string name)
        {
            if (string.IsNullOrWhiteSpace(lv)) return name;
            if (string.IsNullOrWhiteSpace(name)) return lv;
            return name.IndexOf(lv, StringComparison.OrdinalIgnoreCase) >= 0 ? name : $"{lv} {name}";
        }

        private static string JoinLimited(List<string> items)
        {
            if (items.Count <= 3) return string.Join("、", items);
            return $"{string.Join("、", items.Take(3))} 等 {items.Count} 處";
        }

        private static bool PointInPoly(double x, double y, List<double[]> poly)
        {
            bool inside = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                double xi = poly[i][0], yi = poly[i][1];
                double xj = poly[j][0], yj = poly[j][1];
                bool intersect = ((yi > y) != (yj > y)) && (x < (xj - xi) * (y - yi) / ((yj - yi) == 0 ? 1e-9 : (yj - yi)) + xi);
                if (intersect) inside = !inside;
            }
            return inside;
        }
    }
}
