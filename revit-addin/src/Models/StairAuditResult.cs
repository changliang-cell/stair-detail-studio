using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace StairDetailStudio.Models
{
    public class StairRunSnapshot
    {
        [JsonProperty("runId")]
        public long RunId { get; set; }

        [JsonProperty("stairId")]
        public long StairId { get; set; }

        [JsonProperty("actualRunWidthCm")]
        public double ActualRunWidthCm { get; set; }

        [JsonProperty("riserHeightCm")]
        public double RiserHeightCm { get; set; }

        [JsonProperty("treadDepthCm")]
        public double TreadDepthCm { get; set; }

        [JsonProperty("actualRisers")]
        public int ActualRisers { get; set; }

        [JsonProperty("actualTreads")]
        public int ActualTreads { get; set; }

        [JsonProperty("flightHeightCm")]
        public double FlightHeightCm { get; set; }

        [JsonProperty("baseElevationM")]
        public double BaseElevationM { get; set; }

        [JsonProperty("topElevationM")]
        public double TopElevationM { get; set; }
    }

    public class StairHeadroomSample
    {
        [JsonProperty("stairId")]
        public long StairId { get; set; }

        [JsonProperty("stairLabel")]
        public string StairLabel { get; set; } = "";

        [JsonProperty("runId")]
        public long RunId { get; set; }

        [JsonProperty("locationLabel")]
        public string LocationLabel { get; set; } = "";

        [JsonProperty("samplePointM")]
        public double[] SamplePointM { get; set; } = new[] { 0.0, 0.0, 0.0 };

        [JsonProperty("measuredClearCm")]
        public double MeasuredClearCm { get; set; }

        [JsonProperty("hitCategoryName")]
        public string HitCategoryName { get; set; } = "";

        [JsonProperty("hitElementName")]
        public string HitElementName { get; set; } = "";
    }

    public class StairRailingSnapshot
    {
        [JsonProperty("railingId")]
        public long RailingId { get; set; }

        [JsonProperty("name")]
        public string Name { get; set; } = "";

        [JsonProperty("topRailHeightCm")]
        public double TopRailHeightCm { get; set; }
    }

    public class StairElementSnapshot
    {
        [JsonProperty("stairId")]
        public long StairId { get; set; }

        [JsonProperty("label")]
        public string Label { get; set; } = "";

        [JsonProperty("baseLevel")]
        public string BaseLevel { get; set; } = "";

        [JsonProperty("topLevel")]
        public string TopLevel { get; set; } = "";

        [JsonProperty("isAccessible")]
        public bool IsAccessible { get; set; }

        [JsonProperty("isMultistory")]
        public bool IsMultistory { get; set; }

        [JsonProperty("spaceLocation")]
        public string SpaceLocation { get; set; } = "";

        [JsonProperty("runs")]
        public List<StairRunSnapshot> Runs { get; set; } = new List<StairRunSnapshot>();

        [JsonProperty("headroomSamples")]
        public List<StairHeadroomSample> HeadroomSamples { get; set; } = new List<StairHeadroomSample>();

        [JsonProperty("railings")]
        public List<StairRailingSnapshot> Railings { get; set; } = new List<StairRailingSnapshot>();
    }

    public class StairViewAuditSnapshot
    {
        [JsonProperty("viewId")]
        public long ViewId { get; set; }

        [JsonProperty("viewName")]
        public string ViewName { get; set; } = "";

        [JsonProperty("viewKind")]
        public string ViewKind { get; set; } = "FloorPlan"; // FloorPlan | Section

        [JsonProperty("sheetNumber")]
        public string SheetNumber { get; set; } = "";

        [JsonProperty("scale")]
        public int Scale { get; set; }

        [JsonProperty("templateName")]
        public string TemplateName { get; set; } = "";

        [JsonProperty("isDependent")]
        public bool IsDependent { get; set; }

        [JsonProperty("hasAccessibleKeyword")]
        public bool HasAccessibleKeyword { get; set; }

        [JsonProperty("hasFormulaNote")]
        public bool HasFormulaNote { get; set; }

        [JsonProperty("hasRadiusNote")]
        public bool HasRadiusNote { get; set; }

        [JsonProperty("hasSpotElevation")]
        public bool HasSpotElevation { get; set; }

        [JsonProperty("hasHeadroomNote")]
        public bool HasHeadroomNote { get; set; }

        [JsonProperty("hasHandrailNote")]
        public bool HasHandrailNote { get; set; }

        [JsonProperty("hasConnectorNote")]
        public bool HasConnectorNote { get; set; }

        [JsonProperty("hasAccessible30Note")]
        public bool HasAccessible30Note { get; set; }
    }

    public class StairModelSnapshot
    {
        [JsonProperty("documentTitle")]
        public string DocumentTitle { get; set; } = "";

        [JsonProperty("has3DViewForHeadroom")]
        public bool Has3DViewForHeadroom { get; set; }

        [JsonProperty("stairs")]
        public List<StairElementSnapshot> Stairs { get; set; } = new List<StairElementSnapshot>();

        [JsonProperty("stairViews")]
        public List<StairViewAuditSnapshot> StairViews { get; set; } = new List<StairViewAuditSnapshot>();
    }

    public class StairAuditRunOptions
    {
        public string RulesFilePath { get; set; } = "";
        public double? FinishAllowanceOverrideCm { get; set; }
        public double? MinWidthOverrideCm { get; set; }
    }

    public class StairRunCheckRow
    {
        [JsonProperty("stairId")]
        public long StairId { get; set; }

        [JsonProperty("runId")]
        public long RunId { get; set; }

        [JsonProperty("stairLabel")]
        public string StairLabel { get; set; } = "";

        [JsonProperty("kind")]
        public string Kind { get; set; } = "一般梯";

        [JsonProperty("actualWidthCm")]
        public double ActualWidthCm { get; set; }

        [JsonProperty("riserCm")]
        public double RiserCm { get; set; }

        [JsonProperty("treadCm")]
        public double TreadCm { get; set; }

        [JsonProperty("comfort2RPlusTCm")]
        public double Comfort2RPlusTCm { get; set; }

        [JsonProperty("flightHeightCm")]
        public double FlightHeightCm { get; set; }

        [JsonProperty("riserCount")]
        public int RiserCount { get; set; }

        [JsonProperty("formulaText")]
        public string FormulaText { get; set; } = "";

        [JsonProperty("spaceLocation")]
        public string SpaceLocation { get; set; } = "";

        [JsonProperty("status")]
        public string Status { get; set; } = "PASS";
    }

    public class StairHeadroomCheckRow
    {
        [JsonProperty("stairId")]
        public long StairId { get; set; }

        [JsonProperty("stairLabel")]
        public string StairLabel { get; set; } = "";

        [JsonProperty("locationLabel")]
        public string LocationLabel { get; set; } = "";

        [JsonProperty("measuredClearCm")]
        public double MeasuredClearCm { get; set; }

        [JsonProperty("finishAllowanceCm")]
        public double FinishAllowanceCm { get; set; }

        [JsonProperty("netClearCm")]
        public double NetClearCm { get; set; }

        [JsonProperty("limitCm")]
        public double LimitCm { get; set; }

        [JsonProperty("hitTarget")]
        public string HitTarget { get; set; } = "";

        [JsonProperty("spaceLocation")]
        public string SpaceLocation { get; set; } = "";

        [JsonProperty("status")]
        public string Status { get; set; } = "PASS";
    }

    public class StairViewCheckRow
    {
        [JsonProperty("viewId")]
        public long ViewId { get; set; }

        [JsonProperty("viewName")]
        public string ViewName { get; set; } = "";

        [JsonProperty("viewKind")]
        public string ViewKind { get; set; } = "";

        [JsonProperty("sheetNumber")]
        public string SheetNumber { get; set; } = "";

        [JsonProperty("scale")]
        public int Scale { get; set; }

        [JsonProperty("templateName")]
        public string TemplateName { get; set; } = "";

        [JsonProperty("missingItemsText")]
        public string MissingItemsText { get; set; } = "";

        [JsonProperty("status")]
        public string Status { get; set; } = "PASS";
    }

    public class StairIssueItem
    {
        [JsonProperty("code")]
        public string Code { get; set; } = "";

        [JsonProperty("group")]
        public string Group { get; set; } = "";

        [JsonProperty("severity")]
        public string Severity { get; set; } = "INFO";

        [JsonProperty("track")]
        public string Track { get; set; } = "法規檢討";

        [JsonProperty("codeArticle")]
        public string CodeArticle { get; set; } = "";

        [JsonProperty("targetName")]
        public string TargetName { get; set; } = "";

        [JsonProperty("spaceLocation")]
        public string SpaceLocation { get; set; } = "";

        [JsonProperty("elementName")]
        public string ElementName { get; set; } = "";

        [JsonProperty("elementIdText")]
        public string ElementIdText { get; set; } = "";

        [JsonProperty("measuredValue")]
        public string MeasuredValue { get; set; } = "";

        [JsonProperty("limitValue")]
        public string LimitValue { get; set; } = "";

        [JsonProperty("message")]
        public string Message { get; set; } = "";

        [JsonProperty("suggestion")]
        public string Suggestion { get; set; } = "";

        [JsonProperty("viewId")]
        public long ViewId { get; set; } = -1;

        [JsonProperty("elementIds")]
        public List<long> ElementIds { get; set; } = new List<long>();
    }

    public class StairAuditMeta
    {
        [JsonProperty("documentTitle")]
        public string DocumentTitle { get; set; } = "";

        [JsonProperty("profileName")]
        public string ProfileName { get; set; } = "";

        [JsonProperty("generatedAt")]
        public string GeneratedAt { get; set; } = "";

        [JsonProperty("elapsedMs")]
        public long ElapsedMs { get; set; }
    }

    public class StairAuditSummary
    {
        [JsonProperty("stairCount")]
        public int StairCount { get; set; }

        [JsonProperty("runCount")]
        public int RunCount { get; set; }

        [JsonProperty("minActualWidthCm")]
        public double MinActualWidthCm { get; set; }

        [JsonProperty("maxRiserCm")]
        public double MaxRiserCm { get; set; }

        [JsonProperty("minHeadroomCm")]
        public double MinHeadroomCm { get; set; }

        [JsonProperty("stairViewCount")]
        public int StairViewCount { get; set; }

        [JsonProperty("blockerCount")]
        public int BlockerCount { get; set; }

        [JsonProperty("warningCount")]
        public int WarningCount { get; set; }

        [JsonProperty("infoCount")]
        public int InfoCount { get; set; }
    }

    public class StairAuditResult
    {
        [JsonProperty("meta")]
        public StairAuditMeta Meta { get; set; } = new StairAuditMeta();

        [JsonProperty("summary")]
        public StairAuditSummary Summary { get; set; } = new StairAuditSummary();

        [JsonProperty("issues")]
        public List<StairIssueItem> Issues { get; set; } = new List<StairIssueItem>();

        [JsonProperty("runRows")]
        public List<StairRunCheckRow> RunRows { get; set; } = new List<StairRunCheckRow>();

        [JsonProperty("headroomRows")]
        public List<StairHeadroomCheckRow> HeadroomRows { get; set; } = new List<StairHeadroomCheckRow>();

        [JsonProperty("viewRows")]
        public List<StairViewCheckRow> ViewRows { get; set; } = new List<StairViewCheckRow>();
    }
}
