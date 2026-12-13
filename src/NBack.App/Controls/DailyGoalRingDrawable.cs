using NBack.Core.Localization;

namespace NBack.App.Controls;

/// <summary>
/// Anillo circular vectorial de meta diaria con lectura tabular centrada.
/// </summary>
public sealed class DailyGoalRingDrawable : IDrawable
{
    public bool IsDarkTheme { get; set; } = true;
    public int CompletedBlocks { get; set; }
    public int DailyGoalBlocks { get; set; } = 5;

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        canvas.SaveState();
        canvas.Antialias = true;

        float size = MathF.Min(dirtyRect.Width, dirtyRect.Height);
        float stroke = MathF.Max(7f, size * 0.105f);
        float radius = MathF.Max(16f, (size - stroke) / 2f - 4f);
        float cx = dirtyRect.Center.X;
        float cy = dirtyRect.Center.Y;

        double progress = DailyGoalBlocks > 0
            ? Math.Clamp((double)CompletedBlocks / DailyGoalBlocks, 0.0, 1.0)
            : 0.0;

        Color trackColor = IsDarkTheme ? Color.FromArgb("#1F2A3C") : Color.FromArgb("#DCE5F2");
        Color arcColor = progress >= 1.0 ? Color.FromArgb("#10B981") : Color.FromArgb("#38BDF8");

        // Pista de fondo
        canvas.StrokeColor = trackColor;
        canvas.StrokeSize = stroke;
        canvas.DrawCircle(cx, cy, radius);

        // Halo exterior suave al completar meta
        if (progress >= 1.0)
        {
            canvas.StrokeColor = arcColor.WithAlpha(0.22f);
            canvas.StrokeSize = stroke + 6f;
            canvas.DrawCircle(cx, cy, radius);
        }

        // Arco de progreso en sentido horario desde las 12 (90° en coordenadas matemáticas de DrawArc)
        if (progress > 0.005)
        {
            canvas.StrokeColor = arcColor;
            canvas.StrokeSize = stroke;
            canvas.StrokeLineCap = LineCap.Round;

            if (progress >= 0.999)
            {
                canvas.DrawCircle(cx, cy, radius);
            }
            else
            {
                float sweep = (float)(progress * 360.0);
                float startAngle = 90f;
                float endAngle = startAngle - sweep;
                canvas.DrawArc(
                    cx - radius, cy - radius,
                    radius * 2f, radius * 2f,
                    startAngle, endAngle,
                    clockwise: true,
                    closed: false);
            }
        }

        // Lectura central tabular
        canvas.FontColor = IsDarkTheme ? Color.FromArgb("#F1F5F9") : Color.FromArgb("#0F172A");
        canvas.FontSize = MathF.Max(14f, size * 0.21f);
        canvas.DrawString(
            $"{CompletedBlocks}/{DailyGoalBlocks}",
            cx - radius, cy - size * 0.17f,
            radius * 2f, size * 0.24f,
            HorizontalAlignment.Center, VerticalAlignment.Center);

        canvas.FontColor = IsDarkTheme ? Color.FromArgb("#94A3B8") : Color.FromArgb("#475569");
        canvas.FontSize = MathF.Max(9.5f, size * 0.11f);
        canvas.DrawString(
            progress >= 1.0 ? LocalizedStrings.Current.Get("GoalRingGoalMet") : LocalizedStrings.Current.Get("GoalRingToday"),
            cx - radius, cy + size * 0.06f,
            radius * 2f, size * 0.18f,
            HorizontalAlignment.Center, VerticalAlignment.Center);

        canvas.RestoreState();
    }
}
