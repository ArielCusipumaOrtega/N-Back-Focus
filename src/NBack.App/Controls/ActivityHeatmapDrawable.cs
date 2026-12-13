using NBack.Core.Analytics;
using NBack.Core.Localization;

namespace NBack.App.Controls;

/// <summary>
/// Mapa de calor vectorial interactivo de constancia diaria (90 días, 7 filas × ~13 columnas)
/// con selección por hover/táctil y tooltip de fecha y bloques completados.
/// </summary>
public sealed class ActivityHeatmapDrawable : IDrawable
{
    private readonly List<(RectF Rect, DailyActivityPoint Point)> _cells = [];

    public bool IsDarkTheme { get; set; } = true;
    public IReadOnlyList<DailyActivityPoint> Points { get; set; } = [];
    public int? SelectedIndex { get; private set; }

    public bool UpdateSelection(PointF pointer)
    {
        int? hit = null;
        for (int i = 0; i < _cells.Count; i++)
        {
            if (_cells[i].Rect.Inflate(2f, 2f).Contains(pointer))
            {
                hit = i;
                break;
            }
        }

        if (hit == SelectedIndex)
            return false;

        SelectedIndex = hit;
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
        _cells.Clear();

        if (Points.Count == 0)
        {
            canvas.RestoreState();
            return;
        }

        int rows = 7;
        int cols = (int)Math.Ceiling(Points.Count / (double)rows);
        float gap = 4f;
        float padX = 6f;
        float padTop = 6f;
        float padBottom = 26f; // Espacio reservado para tooltip / estado inferior

        float availW = dirtyRect.Width - padX * 2 - gap * (cols - 1);
        float availH = dirtyRect.Height - padTop - padBottom - gap * (rows - 1);
        float cell = MathF.Max(6f, MathF.Min(availW / cols, availH / rows));

        float totalW = cols * cell + (cols - 1) * gap;
        float startX = (dirtyRect.Width - totalW) / 2f;
        float startY = padTop;

        Color emptyColor = IsDarkTheme ? Color.FromArgb("#1B2436") : Color.FromArgb("#E2E8F0");
        Color lowColor = Color.FromArgb("#0E4F3C");
        Color medColor = Color.FromArgb("#059669");
        Color highColor = Color.FromArgb("#10B981");
        Color maxColor = Color.FromArgb("#34D399");

        for (int i = 0; i < Points.Count; i++)
        {
            int col = i / rows;
            int row = i % rows;
            int count = Points[i].SessionCount;

            canvas.FillColor = count switch
            {
                <= 0 => emptyColor,
                1 => lowColor,
                2 or 3 => medColor,
                4 or 5 => highColor,
                _ => maxColor
            };

            float x = startX + col * (cell + gap);
            float y = startY + row * (cell + gap);
            var cellRect = new RectF(x, y, cell, cell);
            _cells.Add((cellRect, Points[i]));

            canvas.FillRoundedRectangle(cellRect, 3f);

            if (SelectedIndex == i)
            {
                canvas.StrokeColor = Color.FromArgb("#38BDF8");
                canvas.StrokeSize = 1.8f;
                canvas.DrawRoundedRectangle(cellRect.Inflate(1f, 1f), 3.5f);
            }
        }

        // Pie de tooltip interactivo (sin tapar las celdas)
        float footerY = dirtyRect.Height - 20f;
        var loc = LocalizedStrings.Current;
        if (SelectedIndex is int sel && sel >= 0 && sel < _cells.Count)
        {
            var pt = _cells[sel].Point;
            string countText = pt.SessionCount switch
            {
                0 => loc.Get("StatsHeatmapNoBlocks"),
                1 => loc.Get("StatsHeatmapOneBlock"),
                _ => loc.Format("StatsHeatmapMultiBlocksFormat", pt.SessionCount)
            };
            canvas.FontColor = Color.FromArgb("#38BDF8");
            canvas.FontSize = 11.5f;
            canvas.DrawString(
                $"{pt.Date.ToString("dd MMM yyyy", loc.CurrentCulture)} · {countText}",
                0, footerY, dirtyRect.Width, 18,
                HorizontalAlignment.Center, VerticalAlignment.Center);
        }
        else
        {
            canvas.FontColor = IsDarkTheme ? Color.FromArgb("#64748B") : Color.FromArgb("#64748B");
            canvas.FontSize = 10.5f;
            canvas.DrawString(
                loc.Get("StatsHeatmapHint"),
                0, footerY, dirtyRect.Width, 18,
                HorizontalAlignment.Center, VerticalAlignment.Center);
        }

        canvas.RestoreState();
    }
}
