using System;
using Autodesk.Revit.DB;

namespace StairDetailStudio.Engine
{
    public static class RevitCompat
    {
        public static long GetIdVal(ElementId id)
        {
            if (id == null || id == ElementId.InvalidElementId)
            {
                return -1;
            }
            return id.Value;
        }

        public static ElementId ToElementId(long idValue)
        {
            if (idValue < 0)
            {
                return ElementId.InvalidElementId;
            }
            return new ElementId(idValue);
        }

        public static double FtToCm(double feet) => feet * 30.48;

        public static double FtToM(double feet) => feet * 0.3048;

        public static double CmToFeet(double cm) => cm / 30.48;

        public static double MmToFeet(double mm) => mm / 304.8;

        public static bool ContainsIgnoreCase(string text, string pattern)
        {
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(pattern))
            {
                return false;
            }
            return text.IndexOf(pattern, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
