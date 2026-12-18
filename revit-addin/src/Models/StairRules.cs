using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace StairDetailStudio.Models
{
    public class StairCodeLimitsConfig
    {
        [JsonProperty("article33Column")]
        public int Article33Column { get; set; } = 3;

        [JsonProperty("minWidthCm")]
        public double MinWidthCm { get; set; } = 120.0;

        [JsonProperty("minAccessibleWidthCm")]
        public double MinAccessibleWidthCm { get; set; } = 120.0;

        [JsonProperty("maxRiserGeneralCm")]
        public double MaxRiserGeneralCm { get; set; } = 18.0;

        [JsonProperty("minTreadGeneralCm")]
        public double MinTreadGeneralCm { get; set; } = 26.0;

        [JsonProperty("maxRiserAccessibleCm")]
        public double MaxRiserAccessibleCm { get; set; } = 16.0;

        [JsonProperty("minTreadAccessibleCm")]
        public double MinTreadAccessibleCm { get; set; } = 26.0;

        [JsonProperty("comfortMinCm")]
        public double ComfortMinCm { get; set; } = 55.0;

        [JsonProperty("comfortMaxCm")]
        public double ComfortMaxCm { get; set; } = 65.0;

        [JsonProperty("maxFlightHeightCm")]
        public double MaxFlightHeightCm { get; set; } = 400.0;

        [JsonProperty("minHeadroomCm")]
        public double MinHeadroomCm { get; set; } = 190.0;

        [JsonProperty("headroomWarningBufferCm")]
        public double HeadroomWarningBufferCm { get; set; } = 5.0;

        [JsonProperty("stairFinishAllowanceCm")]
        public double StairFinishAllowanceCm { get; set; } = 0.0;

        [JsonProperty("minRailingHeightCm")]
        public double MinRailingHeightCm { get; set; } = 75.0;

        [JsonProperty("standardRailingHeightCm")]
        public double StandardRailingHeightCm { get; set; } = 85.0;

        [JsonProperty("accessibleHandrailExtensionCm")]
        public double AccessibleHandrailExtensionCm { get; set; } = 30.0;

        [JsonProperty("defaultTurningRadiusCm")]
        public double DefaultTurningRadiusCm { get; set; } = 220.0;
    }

    public class StairLayoutConfig
    {
        [JsonProperty("planViewNamePrefix")]
        public string PlanViewNamePrefix { get; set; } = "DD 樓梯";

        [JsonProperty("sectionSplitHeightThresholdM")]
        public double SectionSplitHeightThresholdM { get; set; } = 15.0;

        [JsonProperty("cropMarginMm")]
        public double CropMarginMm { get; set; } = 2200.0;

        [JsonProperty("planViewportFractions", ObjectCreationHandling = ObjectCreationHandling.Replace)]
        public List<double[]> PlanViewportFractions { get; set; } = new List<double[]>
        {
            new[] { 0.21, 0.24 }, // ① 左下
            new[] { 0.21, 0.71 }, // ② 左上
            new[] { 0.56, 0.25 }, // ③ 右下
            new[] { 0.65, 0.67 }  // ④ 右上
        };
    }

    public class StairRules
    {
        [JsonProperty("profileName")]
        public string ProfileName { get; set; } = "細設樓梯詳圖標準版 AR5";

        [JsonProperty("description")]
        public string Description { get; set; } = "";

        [JsonProperty("seriesName")]
        public string SeriesName { get; set; } = "AR5";

        [JsonProperty("expectedScale")]
        public int ExpectedScale { get; set; } = 50;

        [JsonProperty("planTemplatePatterns", ObjectCreationHandling = ObjectCreationHandling.Replace)]
        public List<string> PlanTemplatePatterns { get; set; } = new List<string> { "細設樓梯平面圖", "樓梯平面圖" };

        [JsonProperty("sectionTemplatePatterns", ObjectCreationHandling = ObjectCreationHandling.Replace)]
        public List<string> SectionTemplatePatterns { get; set; } = new List<string> { "細設樓梯剖面", "樓梯剖面圖" };

        [JsonProperty("linearDimTypePreferred")]
        public string LinearDimTypePreferred { get; set; } = "Diagonal 2mm 執照圖";

        [JsonProperty("radialDimTypePreferred")]
        public string RadialDimTypePreferred { get; set; } = "Arrow 2mm 執照圖";

        [JsonProperty("spotElevTypePreferred")]
        public string SpotElevTypePreferred { get; set; } = "目標 (專案基準點)";

        [JsonProperty("codeLimits")]
        public StairCodeLimitsConfig CodeLimits { get; set; } = new StairCodeLimitsConfig();

        [JsonProperty("layoutConfig")]
        public StairLayoutConfig LayoutConfig { get; set; } = new StairLayoutConfig();

        [JsonProperty("accessibleKeywords", ObjectCreationHandling = ObjectCreationHandling.Replace)]
        public List<string> AccessibleKeywords { get; set; } = new List<string> { "無障礙", "行動不便", "GH", "Accessible", "ADA" };

        public static StairRules LoadFromFile(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                throw new FileNotFoundException("找不到樓梯詳圖規則 JSON 檔。", path);
            var settings = new JsonSerializerSettings { ObjectCreationHandling = ObjectCreationHandling.Replace };
            StairRules r = JsonConvert.DeserializeObject<StairRules>(File.ReadAllText(path, Encoding.UTF8), settings) ?? new StairRules();
            if (r.CodeLimits == null) r.CodeLimits = new StairCodeLimitsConfig();
            if (r.LayoutConfig == null) r.LayoutConfig = new StairLayoutConfig();
            return r;
        }

        public StairRules Clone()
        {
            var settings = new JsonSerializerSettings { ObjectCreationHandling = ObjectCreationHandling.Replace };
            return JsonConvert.DeserializeObject<StairRules>(JsonConvert.SerializeObject(this), settings) ?? new StairRules();
        }
    }
}
