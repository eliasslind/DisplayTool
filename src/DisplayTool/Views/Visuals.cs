using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using DisplayTool.Services;

namespace DisplayTool.Views;

/// <summary>
/// Small drawings for the dashboard: gamma curves, a saturation ring, refresh bars,
/// a screen-shape preview and the crosshair. Theme colors are attached with
/// SetResourceReference so they follow the light/dark switch.
/// </summary>
internal static class Visuals
{
    private static readonly Color RedLine = Color.FromRgb(0xFF, 0x70, 0x86);
    private static readonly Color GreenLine = Color.FromRgb(0x5E, 0xE0, 0xA6);
    private static readonly Color BlueLine = Color.FromRgb(0x70, 0x8E, 0xFF);

    // ---- Gamma ramp -------------------------------------------------------------------------

    /// <summary>Full chart: faint grid, dashed "no change" diagonal and the R/G/B ramps.</summary>
    public static void DrawRampChart(Canvas canvas, ColorSettings settings)
    {
        canvas.Children.Clear();
        double w = canvas.Width, h = canvas.Height;

        for (int i = 1; i < 4; i++)
        {
            AddLine(canvas, w * i / 4, 0, w * i / 4, h, "Brush.Grid");
            AddLine(canvas, 0, h * i / 4, w, h * i / 4, "Brush.Grid");
        }

        var diagonal = AddLine(canvas, 0, h, w, 0, "Brush.TextDim");
        diagonal.StrokeDashArray = new DoubleCollection { 3, 4 };

        ushort[] ramp = GammaRampService.Build(settings);
        AddRamp(canvas, ramp, 0, RedLine, w, h, 2);
        AddRamp(canvas, ramp, 256, GreenLine, w, h, 2);
        AddRamp(canvas, ramp, 512, BlueLine, w, h, 2);
    }

    /// <summary>Tile version: one accent curve with a soft fill underneath.</summary>
    public static void DrawMiniCurve(Canvas canvas, ColorSettings settings)
    {
        canvas.Children.Clear();
        double w = canvas.Width, h = canvas.Height;
        ushort[] ramp = GammaRampService.Build(settings);

        var line = new PointCollection();
        for (int i = 0; i <= 255; i += 5)
        {
            double y = (ramp[i] + ramp[256 + i] + ramp[512 + i]) / 3.0 / 65535.0;
            line.Add(new Point(i / 255.0 * w, h - y * h));
        }

        var area = new PointCollection(line) { new Point(w, h), new Point(0, h) };
        Color accent = canvas.TryFindResource("Color.Accent") is Color c ? c : Colors.SlateBlue;
        canvas.Children.Add(new Polygon
        {
            Points = area,
            Fill = new LinearGradientBrush(Color.FromArgb(90, accent.R, accent.G, accent.B), Color.FromArgb(0, accent.R, accent.G, accent.B), 90),
        });

        var polyline = new Polyline { Points = line, StrokeThickness = 2, StrokeLineJoin = PenLineJoin.Round };
        polyline.SetResourceReference(Shape.StrokeProperty, "Brush.Accent");
        canvas.Children.Add(polyline);
    }

    // ---- Saturation ring --------------------------------------------------------------------

    public static void DrawRing(Canvas canvas, double fraction)
    {
        canvas.Children.Clear();
        double size = Math.Min(canvas.Width, canvas.Height);
        const double thickness = 6;
        double r = (size - thickness) / 2;
        double cx = canvas.Width / 2, cy = canvas.Height / 2;

        var track = new Ellipse { Width = r * 2, Height = r * 2, StrokeThickness = thickness };
        track.SetResourceReference(Shape.StrokeProperty, "Brush.Track");
        Canvas.SetLeft(track, cx - r);
        Canvas.SetTop(track, cy - r);
        canvas.Children.Add(track);

        fraction = Math.Clamp(fraction, 0, 1);
        if (fraction <= 0.001) return;

        double sweep = Math.Min(fraction * 360, 359.9);
        double start = -90 * Math.PI / 180;
        double end = (sweep - 90) * Math.PI / 180;
        var figure = new PathFigure { StartPoint = new Point(cx + r * Math.Cos(start), cy + r * Math.Sin(start)) };
        figure.Segments.Add(new ArcSegment
        {
            Point = new Point(cx + r * Math.Cos(end), cy + r * Math.Sin(end)),
            Size = new Size(r, r),
            IsLargeArc = sweep > 180,
            SweepDirection = SweepDirection.Clockwise,
        });

        var arc = new Path
        {
            Data = new PathGeometry { Figures = { figure } },
            StrokeThickness = thickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
        };
        arc.SetResourceReference(Shape.StrokeProperty, "Brush.AccentFill");
        canvas.Children.Add(arc);
    }

    // ---- Refresh-rate bars ------------------------------------------------------------------

    public static void DrawBars(Canvas canvas, int refreshHz)
    {
        canvas.Children.Clear();
        double[] pattern = { 0.22, 0.38, 0.6, 0.82, 1.0, 0.82, 0.6, 0.38, 0.22 };
        double level = Math.Clamp(refreshHz / 240.0, 0.3, 1.0);
        const double bar = 3, gap = 4;
        double total = pattern.Length * bar + (pattern.Length - 1) * gap;
        double x = (canvas.Width - total) / 2;

        for (int i = 0; i < pattern.Length; i++)
        {
            double height = Math.Max(3, pattern[i] * level * canvas.Height);
            var rect = new Rectangle { Width = bar, Height = height, RadiusX = 1.5, RadiusY = 1.5 };
            rect.SetResourceReference(Shape.FillProperty, i is >= 3 and <= 5 ? "Brush.Text" : "Brush.TextMuted");
            Canvas.SetLeft(rect, x + i * (bar + gap));
            Canvas.SetTop(rect, (canvas.Height - height) / 2);
            canvas.Children.Add(rect);
        }
    }

    // ---- Screen shape -----------------------------------------------------------------------

    /// <summary>A rectangle with the mode's aspect ratio and a faint grid inside.</summary>
    public static void DrawScreen(Canvas canvas, int width, int height, int gridLines = 3)
    {
        canvas.Children.Clear();
        if (width <= 0 || height <= 0) return;

        double scale = Math.Min(canvas.Width / width, canvas.Height / height);
        double w = width * scale, h = height * scale;
        double left = (canvas.Width - w) / 2, top = (canvas.Height - h) / 2;

        var screen = new Rectangle { Width = w, Height = h, RadiusX = 4, RadiusY = 4, StrokeThickness = 1.5 };
        screen.SetResourceReference(Shape.StrokeProperty, "Brush.TextMuted");
        screen.SetResourceReference(Shape.FillProperty, "Brush.AccentSoft");
        Canvas.SetLeft(screen, left);
        Canvas.SetTop(screen, top);
        canvas.Children.Add(screen);

        for (int i = 1; i <= gridLines; i++)
        {
            AddLine(canvas, left + w * i / (gridLines + 1), top + 2, left + w * i / (gridLines + 1), top + h - 2, "Brush.Grid");
            AddLine(canvas, left + 2, top + h * i / (gridLines + 1), left + w - 2, top + h * i / (gridLines + 1), "Brush.Grid");
        }
    }

    // ---- Crosshair --------------------------------------------------------------------------

    /// <summary>Draws the crosshair centered in a square canvas of <paramref name="box"/> pixels.</summary>
    /// <summary>A screen outline with the part that stays visible at this zoom level highlighted.</summary>
    public static void DrawZoomArea(Canvas canvas, double level, double aspect = 16.0 / 9.0)
    {
        canvas.Children.Clear();
        double h = canvas.Height - 8, w = h * aspect;
        if (w > canvas.Width - 8) { w = canvas.Width - 8; h = w / aspect; }
        double left = (canvas.Width - w) / 2, top = (canvas.Height - h) / 2;

        var screen = new Rectangle { Width = w, Height = h, RadiusX = 5, RadiusY = 5, StrokeThickness = 1.2, StrokeDashArray = new DoubleCollection { 3, 3 } };
        screen.SetResourceReference(Shape.StrokeProperty, "Brush.TextDim");
        Canvas.SetLeft(screen, left);
        Canvas.SetTop(screen, top);
        canvas.Children.Add(screen);

        for (int i = 1; i <= 3; i++)
        {
            AddLine(canvas, left + w * i / 4, top + 2, left + w * i / 4, top + h - 2, "Brush.Grid");
            AddLine(canvas, left + 2, top + h * i / 4, left + w - 2, top + h * i / 4, "Brush.Grid");
        }

        double zw = w / Math.Max(level, 1), zh = h / Math.Max(level, 1);
        var visible = new Rectangle { Width = zw, Height = zh, RadiusX = 4, RadiusY = 4, StrokeThickness = 1.8 };
        visible.SetResourceReference(Shape.StrokeProperty, "Brush.Accent");
        visible.SetResourceReference(Shape.FillProperty, "Brush.AccentSoft");
        Canvas.SetLeft(visible, left + (w - zw) / 2);
        Canvas.SetTop(visible, top + (h - zh) / 2);
        canvas.Children.Add(visible);

        double cx = left + w / 2, cy = top + h / 2;
        AddLine(canvas, cx - 6, cy, cx + 6, cy, "Brush.Accent", 1.4);
        AddLine(canvas, cx, cy - 6, cx, cy + 6, "Brush.Accent", 1.4);

        var label = new TextBlock { Text = $"{level:0.00}×", FontSize = 13 };
        label.SetResourceReference(TextBlock.ForegroundProperty, "Brush.Accent");
        label.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
        Canvas.SetLeft(label, left + (w - zw) / 2 + 6);
        Canvas.SetTop(label, top + (h - zh) / 2 + 3);
        canvas.Children.Add(label);
    }

    public static void DrawCrosshair(Canvas canvas, CrosshairSettings s, double box)
    {
        canvas.Children.Clear();

        Color color;
        try { color = (Color)ColorConverter.ConvertFromString(s.Color); }
        catch (FormatException) { color = Colors.Lime; }

        var fill = new SolidColorBrush(color);
        var outline = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0));
        double c = box / 2;
        double t = Math.Clamp(s.Thickness, 1, 8);
        double len = Math.Clamp(s.Size, 2, 70);
        double gap = Math.Clamp(s.Gap, 0, 20);

        void AddRect(double x, double y, double w, double h)
        {
            var rect = new Rectangle { Width = w, Height = h, Fill = fill, Stroke = outline, StrokeThickness = 0.75 };
            Canvas.SetLeft(rect, x);
            Canvas.SetTop(rect, y);
            canvas.Children.Add(rect);
        }

        AddRect(c - gap - len, c - t / 2, len, t);
        AddRect(c + gap, c - t / 2, len, t);
        AddRect(c - t / 2, c - gap - len, t, len);
        AddRect(c - t / 2, c + gap, t, len);
        if (s.CenterDot) AddRect(c - t / 2, c - t / 2, t, t);
    }

    /// <summary>Faint grid used behind the crosshair preview.</summary>
    public static void DrawGrid(Canvas canvas, double step)
    {
        canvas.Children.Clear();
        for (double x = step; x < canvas.Width; x += step) AddLine(canvas, x, 0, x, canvas.Height, "Brush.Grid");
        for (double y = step; y < canvas.Height; y += step) AddLine(canvas, 0, y, canvas.Width, y, "Brush.Grid");
    }

    // ---- Helpers ----------------------------------------------------------------------------

    private static Line AddLine(Canvas canvas, double x1, double y1, double x2, double y2, string brushKey, double thickness = 1)
    {
        var line = new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, StrokeThickness = thickness };
        line.SetResourceReference(Shape.StrokeProperty, brushKey);
        canvas.Children.Add(line);
        return line;
    }

    private static void AddRamp(Canvas canvas, ushort[] ramp, int offset, Color color, double w, double h, double thickness)
    {
        var points = new PointCollection();
        for (int i = 0; i < 256; i += 3)
            points.Add(new Point(i / 255.0 * w, h - ramp[offset + i] / 65535.0 * h));
        points.Add(new Point(w, h - ramp[offset + 255] / 65535.0 * h));

        canvas.Children.Add(new Polyline
        {
            Points = points,
            Stroke = new SolidColorBrush(color),
            StrokeThickness = thickness,
            StrokeLineJoin = PenLineJoin.Round,
            Opacity = 0.9,
        });
    }
}
