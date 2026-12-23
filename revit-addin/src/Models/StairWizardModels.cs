using System.Collections.Generic;

namespace StairDetailStudio.Models
{
    public class StairSelectionItem
    {
        public long StairId { get; set; }
        public string Label { get; set; } = "";
        public string LevelSpanText { get; set; } = "";
        public double HeightM { get; set; }
        public bool IsAccessible { get; set; }
        public bool IsSelected { get; set; } = true;

        public string DisplayText => $"{Label} ({LevelSpanText}, 高差 {HeightM:F1}m{(IsAccessible ? ", 無障礙" : "")})";
    }

    public class NamedIdChoice
    {
        public long Id { get; set; }
        public string Name { get; set; } = "";
    }

    public class StairViewChoice
    {
        public long ViewId { get; set; }
        public string ViewName { get; set; } = "";
        public string ViewKind { get; set; } = "";
        public bool IsSelected { get; set; } = true;

        public string DisplayText => $"[{ViewKind}] {ViewName}";
    }

    public class StairViewBuilderPreflight
    {
        public string DocumentTitle { get; set; } = "";
        public List<StairSelectionItem> Stairs { get; set; } = new List<StairSelectionItem>();
        public List<NamedIdChoice> PlanTemplates { get; set; } = new List<NamedIdChoice>();
        public List<NamedIdChoice> SectionTemplates { get; set; } = new List<NamedIdChoice>();
        public List<NamedIdChoice> TitleBlocks { get; set; } = new List<NamedIdChoice>();
    }

    public class StairViewBuilderOptions
    {
        public string RulesFilePath { get; set; } = "";
        public long SelectedStairId { get; set; } = -1;
        public string StairCode { get; set; } = "AB";
        public bool IsAccessibleStair { get; set; } = false;
        public long PlanTemplateId { get; set; } = -1;
        public long SectionTemplateId { get; set; } = -1;
        public bool CreateFloorPlans { get; set; } = true;
        public bool CreateSectionView { get; set; } = true;
        public bool SplitSectionIntoDependentViews { get; set; } = true;
        public bool CreateA1Sheets { get; set; } = true;
        public long TitleBlockId { get; set; } = -1;
        public string PlanSheetNumber { get; set; } = "AR5-01A";
        public string SectionSheetNumber { get; set; } = "AR5-01C";
    }

    public class StairAnnotationPreflight
    {
        public string DocumentTitle { get; set; } = "";
        public List<StairViewChoice> CandidateViews { get; set; } = new List<StairViewChoice>();
        public string ResolvedLinearDimType { get; set; } = "";
        public string ResolvedSpotElevType { get; set; } = "";
    }

    public class StairAnnotationOptions
    {
        public string RulesFilePath { get; set; } = "";
        public List<long> SelectedViewIds { get; set; } = new List<long>();
        public bool AddStairsPath { get; set; } = true;
        public bool AddPlanTreadFormulaAndWidth { get; set; } = true;
        public bool AddLandingTurningRadius { get; set; } = true;
        public double TurningRadiusCm { get; set; } = 220.0;
        public bool AddLandingSpotElevations { get; set; } = true;
        public bool AddAccessible30CmExtension { get; set; } = false;
        public bool AddSectionStepNumbersAndRT { get; set; } = true;
        public bool AddSectionHeadroomRayLines { get; set; } = true;
        public bool AddSectionStepRTLinearDims { get; set; } = true;
        public bool AddSectionNativeTreadNumbers { get; set; } = true;
        public bool AddSectionHeadroomLinearDims { get; set; } = true;
        public bool AddSectionHandrailLinearDims { get; set; } = true;
        public bool AddSectionFloorHeightChain { get; set; } = true;
        public bool AddSectionOccludedTreadDashedLines { get; set; } = false;
    }

    public class StairExecutionResult
    {
        public bool Succeeded { get; set; }
        public string ErrorMessage { get; set; } = "";
        public List<string> Logs { get; set; } = new List<string>();
    }
}
