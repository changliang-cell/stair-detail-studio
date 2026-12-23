using System;
using System.Collections.Generic;
using System.Linq;

namespace StairDetailStudio.Engine
{
    public class SectionPlanarFaceInfo
    {
        public int RefIndex { get; set; }
        public double PosMm { get; set; }
        public double NormalSign { get; set; }
        public double MinOrthMm { get; set; }
        public double MaxOrthMm { get; set; }
        public bool IsAxisV { get; set; }
    }

    public class SectionRunSpan
    {
        public long RunId { get; set; }
        public long StairId { get; set; }
        public double BaseVMm { get; set; }
        public double TopVMm { get; set; }
        public double MinUMm { get; set; }
        public double MaxUMm { get; set; }
        public bool GoesRight { get; set; }
        public int Risers { get; set; }
        public double RiserHeightMm { get; set; }
        public double TreadDepthMm { get; set; }
    }

    public class ExistingSectionDimInfo
    {
        public bool IsAlongV { get; set; }
        public double PosMm { get; set; }
        public double SpanMinMm { get; set; }
        public double SpanMaxMm { get; set; }
        public double ValueMm { get; set; }
        public int SegmentCount { get; set; } = 1;
    }

    public class PlannedPairDim
    {
        public int RefIndexA { get; set; }
        public int RefIndexB { get; set; }
        public bool IsAlongV { get; set; }
        public double LinePosMm { get; set; }
        public double ExpectedMm { get; set; }
        public string Tag { get; set; } = "";
    }

    public class PlannedChainDim
    {
        public List<int> RefIndices { get; set; } = new List<int>();
        public double LinePosMm { get; set; }
        public List<double> ExpectedSegmentsMm { get; set; } = new List<double>();
    }

    public static class StairSectionAnnotationPlanner
    {
        public static List<PlannedPairDim> PlanRunRiserAndTreadDims(
            IReadOnlyList<SectionRunSpan> runs,
            IReadOnlyList<SectionPlanarFaceInfo> faces,
            IReadOnlyList<ExistingSectionDimInfo> existingDims)
        {
            var planned = new List<PlannedPairDim>();
            if (runs == null || faces == null) return planned;
            IReadOnlyList<ExistingSectionDimInfo> existing = existingDims ?? new List<ExistingSectionDimInfo>();

            foreach (SectionRunSpan run in runs)
            {
                if (run == null || run.TopVMm <= run.BaseVMm + 20.0) continue;

                double runMidU = (run.MinUMm + run.MaxUMm) * 0.5;
                double expectedRiser = run.RiserHeightMm > 10.0 ? run.RiserHeightMm : 160.0;
                double expectedTread = run.TreadDepthMm > 10.0 ? run.TreadDepthMm : 260.0;

                // --- Single-step Riser (vertical dim along V) ---
                bool hasRiserDim = existing.Any(d =>
                    d.IsAlongV
                    && Math.Abs(d.ValueMm - expectedRiser) <= 15.0
                    && d.SpanMaxMm >= run.BaseVMm - 200.0
                    && d.SpanMinMm <= run.TopVMm + 200.0);

                if (!hasRiserDim)
                {
                    List<SectionPlanarFaceInfo> vFaces = DedupeByPos(
                        faces.Where(f =>
                            f.IsAxisV
                            && f.NormalSign > 0
                            && f.PosMm >= run.BaseVMm + 20.0
                            && f.PosMm <= run.TopVMm - 20.0
                            && f.MaxOrthMm >= run.MinUMm - 80.0
                            && f.MinOrthMm <= run.MaxUMm + 80.0
                            && (f.MaxOrthMm - f.MinOrthMm) < 800.0),
                        5.0);

                    if (vFaces.Count < 2)
                    {
                        vFaces = DedupeByPos(
                            faces.Where(f =>
                                f.IsAxisV
                                && f.NormalSign > 0
                                && f.PosMm >= run.BaseVMm + 20.0
                                && f.PosMm <= run.TopVMm - 20.0
                                && f.MaxOrthMm >= run.MinUMm - 80.0
                                && f.MinOrthMm <= run.MaxUMm + 80.0),
                            5.0);
                    }

                    var riserPairs = new List<Tuple<SectionPlanarFaceInfo, SectionPlanarFaceInfo>>();
                    for (int i = 0; i < vFaces.Count - 1; i++)
                    {
                        double delta = vFaces[i + 1].PosMm - vFaces[i].PosMm;
                        if (Math.Abs(delta - expectedRiser) <= 15.0)
                        {
                            riserPairs.Add(Tuple.Create(vFaces[i], vFaces[i + 1]));
                        }
                    }

                    if (riserPairs.Count > 0)
                    {
                        Tuple<SectionPlanarFaceInfo, SectionPlanarFaceInfo> pick = riserPairs[riserPairs.Count / 2];
                        double defaultU = runMidU - 450.0;
                        ExistingSectionDimInfo alignCol = existing
                            .Where(d => d.IsAlongV && d.ValueMm >= 120.0 && d.ValueMm <= 220.0 && Math.Abs(d.PosMm - runMidU) <= 600.0)
                            .OrderBy(d => Math.Abs(d.PosMm - defaultU))
                            .FirstOrDefault();

                        double lineU = alignCol != null ? alignCol.PosMm : defaultU;
                        planned.Add(new PlannedPairDim
                        {
                            RefIndexA = pick.Item1.RefIndex,
                            RefIndexB = pick.Item2.RefIndex,
                            IsAlongV = true,
                            LinePosMm = lineU,
                            ExpectedMm = Math.Round(pick.Item2.PosMm - pick.Item1.PosMm, 1),
                            Tag = $"Run {run.RunId} Riser"
                        });
                    }
                }

                // --- Single-step Tread (horizontal dim along U) ---
                bool hasTreadDim = existing.Any(d =>
                    !d.IsAlongV
                    && Math.Abs(d.ValueMm - expectedTread) <= 15.0
                    && d.PosMm >= run.BaseVMm - 200.0
                    && d.PosMm <= run.TopVMm + 200.0);

                if (!hasTreadDim)
                {
                    List<SectionPlanarFaceInfo> uFaces = DedupeByPos(
                        faces.Where(f =>
                            !f.IsAxisV
                            && f.PosMm >= run.MinUMm - 20.0
                            && f.PosMm <= run.MaxUMm + 20.0
                            && f.MinOrthMm >= run.BaseVMm - 20.0
                            && f.MaxOrthMm <= run.TopVMm + 20.0),
                        5.0);

                    var treadPairs = new List<Tuple<SectionPlanarFaceInfo, SectionPlanarFaceInfo>>();
                    for (int i = 0; i < uFaces.Count - 1; i++)
                    {
                        double delta = uFaces[i + 1].PosMm - uFaces[i].PosMm;
                        if (Math.Abs(delta - expectedTread) <= 15.0)
                        {
                            treadPairs.Add(Tuple.Create(uFaces[i], uFaces[i + 1]));
                        }
                    }

                    if (treadPairs.Count > 0)
                    {
                        Tuple<SectionPlanarFaceInfo, SectionPlanarFaceInfo> pick = treadPairs[treadPairs.Count / 2];
                        double midTreadV = (Math.Max(pick.Item1.MaxOrthMm, pick.Item2.MaxOrthMm) + Math.Min(pick.Item1.MinOrthMm, pick.Item2.MinOrthMm)) * 0.5;
                        double lineV = Math.Min(midTreadV + 320.0, run.TopVMm - 180.0);
                        if (lineV < run.BaseVMm + 120.0) lineV = (run.BaseVMm + run.TopVMm) * 0.5;

                        planned.Add(new PlannedPairDim
                        {
                            RefIndexA = pick.Item1.RefIndex,
                            RefIndexB = pick.Item2.RefIndex,
                            IsAlongV = false,
                            LinePosMm = lineV,
                            ExpectedMm = Math.Round(pick.Item2.PosMm - pick.Item1.PosMm, 1),
                            Tag = $"Run {run.RunId} Tread"
                        });
                    }
                }
            }

            return planned;
        }

        public static List<PlannedPairDim> PlanLandingHeadroomDims(
            IReadOnlyList<SectionPlanarFaceInfo> faces,
            IReadOnlyList<ExistingSectionDimInfo> existingDims,
            double stairwellCenterU)
        {
            var planned = new List<PlannedPairDim>();
            if (faces == null) return planned;
            IReadOnlyList<ExistingSectionDimInfo> existing = existingDims ?? new List<ExistingSectionDimInfo>();

            foreach (bool isLeft in new[] { true, false })
            {
                List<SectionPlanarFaceInfo> tops = DedupeByPosKeepWidest(
                    faces.Where(f =>
                        f.IsAxisV
                        && f.NormalSign > 0
                        && (f.MaxOrthMm - f.MinOrthMm) >= 800.0
                        && OverlapsSide(f, stairwellCenterU, isLeft)),
                    10.0);

                List<SectionPlanarFaceInfo> soffits = DedupeByPosKeepWidest(
                    faces.Where(f =>
                        f.IsAxisV
                        && f.NormalSign < 0
                        && (f.MaxOrthMm - f.MinOrthMm) >= 800.0
                        && OverlapsSide(f, stairwellCenterU, isLeft)),
                    10.0);

                foreach (SectionPlanarFaceInfo top in tops)
                {
                    SectionPlanarFaceInfo upper = soffits.FirstOrDefault(s =>
                    {
                        double clear = s.PosMm - top.PosMm;
                        return clear >= 1750.0 && clear <= 4800.0;
                    });
                    if (upper == null) continue;

                    double span = upper.PosMm - top.PosMm;
                    bool alreadyCovered = existing.Any(d =>
                    {
                        if (!d.IsAlongV || d.ValueMm < 1750.0 || d.ValueMm > 4800.0) return false;
                        double overlap = Math.Min(d.SpanMaxMm, upper.PosMm) - Math.Max(d.SpanMinMm, top.PosMm);
                        return overlap >= span * 0.5;
                    });

                    if (alreadyCovered) continue;

                    double lineU = isLeft ? top.MaxOrthMm : top.MinOrthMm;
                    planned.Add(new PlannedPairDim
                    {
                        RefIndexA = top.RefIndex,
                        RefIndexB = upper.RefIndex,
                        IsAlongV = true,
                        LinePosMm = lineU,
                        ExpectedMm = Math.Round(span, 1),
                        Tag = isLeft ? $"Headroom L {top.PosMm:F0}" : $"Headroom R {top.PosMm:F0}"
                    });
                }
            }

            return planned;
        }

        public static List<PlannedChainDim> PlanFloorHeightChains(
            IReadOnlyList<double> targetFloorElevationsMm,
            IReadOnlyList<SectionPlanarFaceInfo> faces,
            IReadOnlyList<ExistingSectionDimInfo> existingDims,
            double stairwellMaxU)
        {
            var chains = new List<PlannedChainDim>();
            if (targetFloorElevationsMm == null || targetFloorElevationsMm.Count < 2 || faces == null) return chains;
            IReadOnlyList<ExistingSectionDimInfo> existing = existingDims ?? new List<ExistingSectionDimInfo>();

            List<double> sortedElevs = new List<double>();
            foreach (double e in targetFloorElevationsMm.OrderBy(x => x))
            {
                if (sortedElevs.Count == 0 || Math.Abs(e - sortedElevs[sortedElevs.Count - 1]) > 30.0)
                {
                    sortedElevs.Add(e);
                }
            }
            if (sortedElevs.Count < 2) return chains;

            List<SectionPlanarFaceInfo> landingTops = faces
                .Where(f => f.IsAxisV && f.NormalSign > 0 && (f.MaxOrthMm - f.MinOrthMm) >= 800.0)
                .ToList();

            var matched = new List<Tuple<double, SectionPlanarFaceInfo>>();
            foreach (double elev in sortedElevs)
            {
                SectionPlanarFaceInfo face = landingTops
                    .Where(f => Math.Abs(f.PosMm - elev) <= 30.0)
                    .OrderByDescending(f => f.MaxOrthMm)
                    .FirstOrDefault();
                if (face != null)
                {
                    matched.Add(Tuple.Create(elev, face));
                }
            }
            if (matched.Count < 2) return chains;

            List<ExistingSectionDimInfo> rightFloorDims = existing
                .Where(d => d.IsAlongV && d.PosMm > stairwellMaxU + 300.0 && d.ValueMm >= 1800.0)
                .ToList();

            double lineU = rightFloorDims.Count > 0
                ? rightFloorDims.OrderByDescending(d => d.SegmentCount).First().PosMm
                : stairwellMaxU + 1800.0;

            PlannedChainDim current = null;
            for (int i = 0; i < matched.Count - 1; i++)
            {
                double e0 = matched[i].Item1;
                double e1 = matched[i + 1].Item1;
                double segMm = e1 - e0;
                if (segMm < 1800.0)
                {
                    current = null;
                    continue;
                }

                bool covered = rightFloorDims.Any(d =>
                    Math.Abs(d.SpanMinMm - e0) <= 100.0 && Math.Abs(d.SpanMaxMm - e1) <= 100.0);

                if (covered)
                {
                    current = null;
                    continue;
                }

                if (current == null)
                {
                    current = new PlannedChainDim { LinePosMm = lineU };
                    current.RefIndices.Add(matched[i].Item2.RefIndex);
                    chains.Add(current);
                }

                current.RefIndices.Add(matched[i + 1].Item2.RefIndex);
                current.ExpectedSegmentsMm.Add(Math.Round(segMm, 1));
            }

            return chains;
        }

        public static bool ResolveRunNumberSideIsRight(bool goesRight)
        {
            return goesRight;
        }

        private static List<SectionPlanarFaceInfo> DedupeByPos(IEnumerable<SectionPlanarFaceInfo> source, double toleranceMm)
        {
            var result = new List<SectionPlanarFaceInfo>();
            foreach (SectionPlanarFaceInfo f in source.OrderBy(x => x.PosMm))
            {
                if (result.Count == 0 || Math.Abs(f.PosMm - result[result.Count - 1].PosMm) > toleranceMm)
                {
                    result.Add(f);
                }
            }
            return result;
        }

        private static bool OverlapsSide(SectionPlanarFaceInfo f, double centerU, bool isLeft)
        {
            return isLeft
                ? f.MinOrthMm < centerU - 100.0
                : f.MaxOrthMm > centerU + 100.0;
        }

        private static List<SectionPlanarFaceInfo> DedupeByPosKeepWidest(
            IEnumerable<SectionPlanarFaceInfo> source,
            double toleranceMm)
        {
            var result = new List<SectionPlanarFaceInfo>();
            SectionPlanarFaceInfo last = null;
            foreach (SectionPlanarFaceInfo f in source.OrderBy(x => x.PosMm).ThenByDescending(x => x.MaxOrthMm - x.MinOrthMm))
            {
                if (last == null || Math.Abs(f.PosMm - last.PosMm) > toleranceMm)
                {
                    result.Add(f);
                    last = f;
                }
            }
            return result;
        }
    }
}
