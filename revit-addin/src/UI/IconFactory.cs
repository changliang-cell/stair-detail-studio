using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace StairDetailStudio.UI
{
    public static class IconFactory
    {
        public static ImageSource CreateAuditIcon(int size) =>
            RenderStairIcon(size, Color.FromRgb(234, 88, 12), IconGlyph.Audit);

        public static ImageSource CreateViewBuilderIcon(int size) =>
            RenderStairIcon(size, Color.FromRgb(15, 118, 110), IconGlyph.Sheet);

        public static ImageSource CreateAnnotationIcon(int size) =>
            RenderStairIcon(size, Color.FromRgb(79, 70, 229), IconGlyph.Dim);

        public static ImageSource CreateFolderIcon(int size) =>
            RenderStairIcon(size, Color.FromRgb(71, 85, 105), IconGlyph.Folder);

        public static ImageSource CreateReportIcon(int size) =>
            RenderStairIcon(size, Color.FromRgb(37, 99, 235), IconGlyph.Report);

        private enum IconGlyph
        {
            Audit,
            Sheet,
            Dim,
            Folder,
            Report
        }

        private static ImageSource RenderStairIcon(int size, Color bgColor, IconGlyph glyph)
        {
            var visual = new DrawingVisual();
            using (DrawingContext dc = visual.RenderOpen())
            {
                double s = size;
                double pad = s * 0.08;
                var bgBrush = new SolidColorBrush(bgColor);
                dc.DrawRoundedRectangle(bgBrush, null, new Rect(pad, pad, s - 2 * pad, s - 2 * pad), s * 0.2, s * 0.2);

                double strokeW = System.Math.Max(1.2, s * 0.08);
                var whitePen = new Pen(Brushes.White, strokeW)
                {
                    StartLineCap = PenLineCap.Round,
                    EndLineCap = PenLineCap.Round,
                    LineJoin = PenLineJoin.Round
                };

                if (glyph == IconGlyph.Audit || glyph == IconGlyph.Dim)
                {
                    // Stepped stair polyline
                    var fig = new PathFigure { StartPoint = new Point(s * 0.22, s * 0.74), IsClosed = false };
                    fig.Segments.Add(new LineSegment(new Point(s * 0.38, s * 0.74), true));
                    fig.Segments.Add(new LineSegment(new Point(s * 0.38, s * 0.56), true));
                    fig.Segments.Add(new LineSegment(new Point(s * 0.56, s * 0.56), true));
                    fig.Segments.Add(new LineSegment(new Point(s * 0.56, s * 0.38), true));
                    fig.Segments.Add(new LineSegment(new Point(s * 0.78, s * 0.38), true));
                    var geo = new PathGeometry(new[] { fig });
                    dc.DrawGeometry(null, whitePen, geo);

                    if (glyph == IconGlyph.Audit)
                    {
                        var amberPen = new Pen(new SolidColorBrush(Color.FromRgb(253, 224, 71)), strokeW);
                        dc.DrawLine(amberPen, new Point(s * 0.42, s * 0.24), new Point(s * 0.42, s * 0.48));
                    }
                    else
                    {
                        dc.DrawLine(whitePen, new Point(s * 0.24, s * 0.26), new Point(s * 0.76, s * 0.26));
                        dc.DrawLine(whitePen, new Point(s * 0.24, s * 0.20), new Point(s * 0.24, s * 0.32));
                        dc.DrawLine(whitePen, new Point(s * 0.76, s * 0.20), new Point(s * 0.76, s * 0.32));
                    }
                }
                else if (glyph == IconGlyph.Sheet)
                {
                    var thinPen = new Pen(Brushes.White, System.Math.Max(1.0, s * 0.06));
                    dc.DrawRectangle(null, thinPen, new Rect(s * 0.20, s * 0.22, s * 0.60, s * 0.56));
                    dc.DrawLine(thinPen, new Point(s * 0.50, s * 0.22), new Point(s * 0.50, s * 0.78));
                    dc.DrawLine(thinPen, new Point(s * 0.20, s * 0.50), new Point(s * 0.80, s * 0.50));
                }
                else if (glyph == IconGlyph.Folder)
                {
                    var fig = new PathFigure { StartPoint = new Point(s * 0.20, s * 0.30), IsClosed = true };
                    fig.Segments.Add(new LineSegment(new Point(s * 0.44, s * 0.30), true));
                    fig.Segments.Add(new LineSegment(new Point(s * 0.50, s * 0.38), true));
                    fig.Segments.Add(new LineSegment(new Point(s * 0.80, s * 0.38), true));
                    fig.Segments.Add(new LineSegment(new Point(s * 0.80, s * 0.74), true));
                    fig.Segments.Add(new LineSegment(new Point(s * 0.20, s * 0.74), true));
                    dc.DrawGeometry(null, whitePen, new PathGeometry(new[] { fig }));
                }
                else
                {
                    dc.DrawRectangle(null, whitePen, new Rect(s * 0.26, s * 0.20, s * 0.48, s * 0.60));
                    dc.DrawLine(whitePen, new Point(s * 0.36, s * 0.38), new Point(s * 0.64, s * 0.38));
                    dc.DrawLine(whitePen, new Point(s * 0.36, s * 0.52), new Point(s * 0.64, s * 0.52));
                    dc.DrawLine(whitePen, new Point(s * 0.36, s * 0.66), new Point(s * 0.54, s * 0.66));
                }
            }

            var bmp = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(visual);
            bmp.Freeze();
            return bmp;
        }
    }
}
