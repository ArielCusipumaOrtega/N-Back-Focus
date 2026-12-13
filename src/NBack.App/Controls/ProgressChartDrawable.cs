using NBack.Core.Localization;
using NBack.Core.Models;
using NBack.Data.Models;

namespace NBack.App.Controls;

/// <summary>
/// Gráfica vectorial dual interactiva (Nivel N en cian + sensibilidad d' en índigo)
/// con selección por hover/táctil y tooltip flotante auto-ajustado.
/// </summary>
public sealed class ProgressChartDrawable : IDrawable
{
    private readonly List<(PointF Point, SessionSummaryRow Session)> _hitPoints = [];

    public bool IsDarkTheme { get; set; } = true;
    public IReadOnlyList<SessionSummaryRow> Sessions { get; set; } = [];
    public int? SelectedIndex { get; private set; }

    public bool UpdateSelection(PointF pointer)
    {
        if (_hitPoints.Count == 0)
            return ClearSelection();

        int bestIdx = -1;
        float bestDistSq = float.MaxValue;
        const float maxRadiusSq = 36f * 36f;

        for (int i = 0; i < _hitPoints.Count; i++)
        {
            float dx = _hitPoints[i].Point.X - pointer.X;
            float dy = _hitPoints[i].Point.Y - pointer.Y;
            float distSq = dx * dx + dy * dy;
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                bestIdx = i;
            }
        }

        int? next = bestDistSq <= maxRadiusSq ? bestIdx : null;
        if (next == SelectedIndex)
            return false;

        SelectedIndex = next;
        return true;
    }

    public bool ClearSelection()
    {
        if (SelectedIndex is null)
            return false;
        SelectedIndex = null;
        return true;
    }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        canvas.SaveState();
        canvas.Antialias = true;
        _hitPoints.Clear();

        Color gridColor = IsDarkTheme ? Color.FromArgb("#1F2A3C") : Color.FromArgb("#DCE5F2");
        Color textColor = IsDarkTheme ? Color.FromArgb("#94A3B8") : Color.FromArgb("#475569");
        Color cyan = Color.FromArgb("#38BDF8");
        Color indigo = Color.FromArgb("#818CF8");

        if (Sessions.Count == 0)
        {
            canvas.FontColor = textColor;
            canvas.FontSize = 13f;
            canvas.DrawString(
                LocalizedStrings.Current.Get("StatsChartEmpty"),
                dirtyRect,
                HorizontalAlignment.Center,
                VerticalAlignment.Center);
            canvas.RestoreState();
            return;
        }

        // Ordenar cronológicamente (máximo últimos 30 puntos)
        var ordered = Sessions.OrderBy(s => s.StartedAtUtc).TakeLast(30).ToList();

        float left = 36f;
        float right = dirtyRect.Width - 16f;
        float top = 16f;
        float bottom = dirtyRect.Height - 28f;
        float plotW = MathF.Max(20f, right - left);
        float plotH = MathF.Max(20f, bottom - top);

        int maxN = Math.Max(4, ordered.Max(s => s.NLevel) + 1);
        double maxDPrime = Math.Max(3.5, ordered.Max(s => s.CombinedDPrime) + 0.5);

        // Líneas horizontales de referencia
        canvas.StrokeColor = gridColor;
        canvas.StrokeSize = 1f;
        canvas.FontColor = textColor;
        canvas.FontSize = 10f;

        for (int i = 0; i <= 4; i++)
        {
            float y = bottom - (plotH * i / 4f);
            canvas.DrawLine(left, y, right, y);
            float nLabel = maxN * i / 4f;
            canvas.DrawString($"N{nLabel:0.#}", 2, y - 7, left - 6, 14, HorizontalAlignment.Right, VerticalAlignment.Center);
        }

        float StepX(int idx) => ordered.Count == 1
            ? left + plotW / 2f
            : left + (plotW * idx / (ordered.Count - 1));

        // Curva d' (Índigo)
        var dPath = new PathF();
        for (int i = 0; i < ordered.Count; i++)
        {
            float x = StepX(i);
            float normD = (float)Math.Clamp(ordered[i].CombinedDPrime / maxDPrime, 0.0, 1.0);
            float y = bottom - normD * plotH;
            if (i == 0) dPath.MoveTo(x, y);
            else dPath.LineTo(x, y);
        }
        canvas.StrokeColor = indigo;
        canvas.StrokeSize = 2.2f;
        canvas.DrawPath(dPath);

        // Curva Nivel N (Cyan) + relleno suave
        var nPath = new PathF();
        var fillPath = new PathF();
        for (int i = 0; i < ordered.Count; i++)
        {
            float x = StepX(i);
            float normN = Math.Clamp((float)ordered[i].NLevel / maxN, 0f, 1f);
            float y = bottom - normN * plotH;
            _hitPoints.Add((new PointF(x, y), ordered[i]));

            if (i == 0)
            {
                nPath.MoveTo(x, y);
                fillPath.MoveTo(x, bottom);
                fillPath.LineTo(x, y);
            }
            else
            {
                nPath.LineTo(x, y);
                fillPath.LineTo(x, y);
            }
        }
        fillPath.LineTo(StepX(ordered.Count - 1), bottom);
        fillPath.Close();

        canvas.FillColor = cyan.WithAlpha(0.14f);
        canvas.FillPath(fillPath);

        canvas.StrokeColor = cyan;
        canvas.StrokeSize = 2.8f;
        canvas.DrawPath(nPath);

        // Puntos sobre la curva N
        for (int i = 0; i < _hitPoints.Count; i++)
        {
            var pt = _hitPoints[i].Point;
            bool isSelected = SelectedIndex == i;

            if (isSelected)
            {
                // Guía vertical + halo luminoso
                canvas.StrokeColor = cyan.WithAlpha(0.35f);
                canvas.StrokeSize = 1.2f;
                canvas.DrawLine(pt.X, top, pt.X, bottom);

                canvas.FillColor = cyan.WithAlpha(0.28f);
                canvas.FillCircle(pt.X, pt.Y, 9f);
            }

            canvas.FillColor = isSelected ? Colors.White : cyan;
            canvas.FillCircle(pt.X, pt.Y, isSelected ? 4.8f : 3.5f);
        }

        // Leyenda inferior
        canvas.FillColor = cyan;
        canvas.FillCircle(left + 6, dirtyRect.Height - 10, 4);
        canvas.FontColor = textColor;
        canvas.FontSize = 11f;
        canvas.DrawString(LocalizedStrings.Current.Get("StatsChartLegendN"), left + 14, dirtyRect.Height - 18, 70, 16, HorizontalAlignment.Left, VerticalAlignment.Center);

        canvas.FillColor = indigo;
        canvas.FillCircle(left + 90, dirtyRect.Height - 10, 4);
        canvas.DrawString(LocalizedStrings.Current.Get("StatsChartLegendDPrime"), left + 98, dirtyRect.Height - 18, 120, 16, HorizontalAlignment.Left, VerticalAlignment.Center);

        // Tooltip flotante interactivo
        if (SelectedIndex is int sel && sel >= 0 && sel < _hitPoints.Count)
        {
            DrawTooltip(canvas, dirtyRect, _hitPoints[sel].Point, _hitPoints[sel].Session);
        }

        canvas.RestoreState();
    }

    private void DrawTooltip(ICanvas canvas, RectF bounds, PointF anchor, SessionSummaryRow session)
    {
        float tipW = 166f;
        float tipH = 54f;
        float x = Math.Clamp(anchor.X - tipW / 2f, 8f, MathF.Max(8f, bounds.Width - tipW - 8f));
        float y = anchor.Y - tipH - 12f;
        if (y < 6f)
            y = Math.Min(bounds.Height - tipH - 26f, anchor.Y + 14f);

        var rect = new RectF(x, y, tipW, tipH);
        canvas.FillColor = IsDarkTheme ? Color.FromArgb("#0F172A").WithAlpha(0.95f) : Color.FromArgb("#FFFFFF").WithAlpha(0.96f);
        canvas.FillRoundedRectangle(rect, 10f);

        canvas.StrokeColor = Color.FromArgb("#38BDF8").WithAlpha(0.85f);
        canvas.StrokeSize = 1.2f;
        canvas.DrawRoundedRectangle(rect, 10f);

        var local = session.StartedAtUtc.ToLocalTime();
        string line1 = $"{session.Mode.ToDisplayName()} · {session.NLevel}-Back";
        string line2 = $"{session.CombinedAccuracy:P0} · d' {session.CombinedDPrime:F2} · {local:dd MMM HH:mm}";

        canvas.FontColor = IsDarkTheme ? Color.FromArgb("#F1F5F9") : Color.FromArgb("#0F172A");
        canvas.FontSize = 11.5f;
        canvas.DrawString(line1, x + 8, y + 6, tipW - 16, 18, HorizontalAlignment.Left, VerticalAlignment.Center);

        canvas.FontColor = Color.FromArgb("#38BDF8");
        canvas.FontSize = 10.5f;
        canvas.DrawString(line2, x + 8, y + 27, tipW - 16, 18, HorizontalAlignment.Left, VerticalAlignment.Center);
    }
}
