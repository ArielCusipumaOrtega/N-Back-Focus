using NBack.Core.Localization;
using NBack.Core.Models;
using NBack.Presentation.Abstractions;

namespace NBack.App.Controls;

/// <summary>
/// Renderizador vectorial 60+ FPS del tablero N-Back (3x3 o 4x4) con:
/// - Cruz de fijación central (estándar de laboratorio para reducir movimientos sacádicos).
/// - Resplandor suave con entrada/salida fluida sincronizada con StimulusProgress.
/// - Soporte de 8 colores accesibles (Triple/Quad) y 8 formas geométricas vectoriales (Quad).
/// - Indicador sutil de pulso de audio y borde de feedback Hit/FalseAlarm opcional.
/// </summary>
public sealed class NBackBoardDrawable : IDrawable
{
    // Paleta accesible de 8 colores inspirada en Okabe-Ito (alto contraste sobre Obsidian)
    public static readonly Color[] AccessibleStimulusColors =
    [
        Color.FromArgb("#38BDF8"), // 0: Sky Cyan
        Color.FromArgb("#F59E0B"), // 1: Amber Gold
        Color.FromArgb("#10B981"), // 2: Emerald
        Color.FromArgb("#F43F5E"), // 3: Rose Coral
        Color.FromArgb("#A78BFA"), // 4: Violet
        Color.FromArgb("#FB923C"), // 5: Orange
        Color.FromArgb("#E879F9"), // 6: Fuchsia
        Color.FromArgb("#FACC15")  // 7: Warm Yellow
    ];

    // Mapeo de 8 posiciones periféricas (0..7) a celdas de cuadrícula 3x3 (excluyendo el centro 4)
    private static readonly int[] Grid3x3CellMap = [0, 1, 2, 3, 5, 6, 7, 8];

    public bool IsDarkTheme { get; set; } = true;
    public bool Grid4x4 { get; set; }
    public SessionState State { get; set; } = SessionState.Idle;
    public int CountdownSeconds { get; set; }

    public bool IsStimulusVisible { get; set; }
    public int? ActivePosition { get; set; }
    public int? ActiveColorIndex { get; set; }
    public int? ActiveShapeIndex { get; set; }
    public bool PositionModalityActive { get; set; } = true;
    public double StimulusProgress { get; set; }

    /// <summary>Pulso visual [0..1] cuando se dispara un estímulo de audio.</summary>
    public double AudioPulseIntensity { get; set; }

    /// <summary>Modo visual/silencioso accesible: muestra la letra/número/nota en el centro sin mover la vista.</summary>
    public bool ShowVisualAudioGlyph { get; set; }
    public string? ActiveAudioLabel { get; set; }

    /// <summary>Expresión aritmética mental (ej. "2 + 4") renderizada nítidamente dentro del estímulo activo.</summary>
    public string? ActiveArithmeticExpression { get; set; }

    /// <summary>Feedback de borde [0..1] y color (esmeralda=Hit, rosa=FalseAlarm).</summary>
    public double FeedbackBorderIntensity { get; set; }
    public Color FeedbackBorderColor { get; set; } = Colors.Transparent;

    public void ApplySnapshot(BoardVisualSnapshot s)
    {
        IsDarkTheme = s.IsDarkTheme;
        Grid4x4 = s.Grid4x4;
        PositionModalityActive = s.PositionModalityActive;
        ShowVisualAudioGlyph = s.ShowVisualAudioGlyph;
        State = s.State;
        CountdownSeconds = s.CountdownSeconds;
        IsStimulusVisible = s.IsStimulusVisible;
        StimulusProgress = s.StimulusProgress;
        ActivePosition = s.ActivePosition;
        ActiveColorIndex = s.ActiveColorIndex;
        ActiveShapeIndex = s.ActiveShapeIndex;
        ActiveAudioLabel = s.ActiveAudioLabel;
        ActiveArithmeticExpression = s.ActiveArithmeticExpression;
        AudioPulseIntensity = s.AudioPulseIntensity;
        FeedbackBorderIntensity = s.FeedbackBorderIntensity;
        FeedbackBorderColor = string.IsNullOrWhiteSpace(s.FeedbackBorderHex)
            ? Colors.Transparent
            : Color.FromArgb(s.FeedbackBorderHex);
    }

    public void Draw(ICanvas canvas, RectF dirtyRect)
    {
        canvas.SaveState();
        canvas.Antialias = true;

        float size = MathF.Min(dirtyRect.Width, dirtyRect.Height);
        float pad = 12f;
        float boardSize = MathF.Max(80f, size - pad * 2);
        float originX = dirtyRect.Center.X - boardSize / 2f;
        float originY = dirtyRect.Center.Y - boardSize / 2f;
        var boardRect = new RectF(originX, originY, boardSize, boardSize);

        // Fondo contenedor del tablero
        Color boardBg = IsDarkTheme ? Color.FromArgb("#111827") : Color.FromArgb("#FFFFFF");
        Color boardStroke = IsDarkTheme ? Color.FromArgb("#233046") : Color.FromArgb("#D5DFEE");
        Color cellFill = IsDarkTheme ? Color.FromArgb("#172033") : Color.FromArgb("#EEF3FA");
        Color cellStroke = IsDarkTheme ? Color.FromArgb("#25334D") : Color.FromArgb("#CFDCEB");

        canvas.FillColor = boardBg;
        canvas.FillRoundedRectangle(boardRect, 20f);

        canvas.StrokeColor = boardStroke;
        canvas.StrokeSize = 1.5f;
        canvas.DrawRoundedRectangle(boardRect, 20f);

        // Borde de feedback sutil (Hit / FalseAlarm)
        if (FeedbackBorderIntensity > 0.02)
        {
            canvas.StrokeColor = FeedbackBorderColor.WithAlpha((float)(0.85 * FeedbackBorderIntensity));
            canvas.StrokeSize = 3.5f;
            canvas.DrawRoundedRectangle(boardRect, 20f);
        }

        int gridDim = Grid4x4 ? 4 : 3;
        float innerMargin = 14f;
        float gap = Grid4x4 ? 8f : 12f;
        float available = boardSize - (innerMargin * 2) - (gap * (gridDim - 1));
        float cellSize = available / gridDim;
        float cellRadius = Grid4x4 ? 10f : 14f;

        // Determinar celda activa (o centro en modo Single Audio)
        int? activeGridCell = null;
        if (IsStimulusVisible)
        {
            if (PositionModalityActive && ActivePosition.HasValue)
            {
                activeGridCell = Grid4x4
                    ? Math.Clamp(ActivePosition.Value, 0, 15)
                    : Grid3x3CellMap[Math.Clamp(ActivePosition.Value, 0, 7)];
            }
            else if (!PositionModalityActive && !Grid4x4)
            {
                // En Single Audio (sin modalidad Posición), mostramos pulso en el centro
                activeGridCell = 4;
            }
        }

        // Animación suave de entrada/salida del estímulo
        float stimAlpha = ComputeStimulusAlpha(StimulusProgress);
        float stimScale = 0.86f + 0.14f * MathF.Sin(MathF.Min(1f, (float)StimulusProgress * 4f) * (MathF.PI / 2f));

        // Dibujar celdas
        for (int row = 0; row < gridDim; row++)
        {
            for (int col = 0; col < gridDim; col++)
            {
                int cellIndex = row * gridDim + col;
                float cx = originX + innerMargin + col * (cellSize + gap);
                float cy = originY + innerMargin + row * (cellSize + gap);
                var cellRect = new RectF(cx, cy, cellSize, cellSize);

                bool isCenterFixation = !Grid4x4 && cellIndex == 4 && PositionModalityActive;
                if (isCenterFixation)
                {
                    DrawFixationCross(canvas, cellRect);
                    continue;
                }

                canvas.FillColor = cellFill;
                canvas.FillRoundedRectangle(cellRect, cellRadius);
                canvas.StrokeColor = cellStroke;
                canvas.StrokeSize = 1f;
                canvas.DrawRoundedRectangle(cellRect, cellRadius);

                if (activeGridCell == cellIndex && IsStimulusVisible)
                {
                    DrawActiveStimulus(canvas, cellRect, cellRadius, stimAlpha, stimScale);
                }
            }
        }

        // Overlay visual de estímulo de audio para cuadrícula 4x4 (sin celda central vacía)
        if (Grid4x4 && ShowVisualAudioGlyph && IsStimulusVisible && !string.IsNullOrEmpty(ActiveAudioLabel))
        {
            var centerPill = new RectF(boardRect.Center.X - 38f, boardRect.Center.Y - 22f, 76f, 44f);
            DrawVisualAudioBadge(canvas, centerPill, ActiveAudioLabel, stimAlpha);
        }

        // Overlay de cuenta regresiva o pausa
        if (State == SessionState.Countdown && CountdownSeconds > 0)
        {
            DrawCenterOverlay(canvas, boardRect, CountdownSeconds.ToString(), LocalizedStrings.Current.Get("BoardGetReady"));
        }
        else if (State == SessionState.Paused)
        {
            DrawCenterOverlay(canvas, boardRect, LocalizedStrings.Current.Get("BoardPausedTitle"), LocalizedStrings.Current.Get("BoardPausedHint"));
        }

        canvas.RestoreState();
    }

    private void DrawFixationCross(ICanvas canvas, RectF cellRect)
    {
        float cx = cellRect.Center.X;
        float cy = cellRect.Center.Y;

        // Pulso sutil de audio alrededor de la cruz central
        if (AudioPulseIntensity > 0.02)
        {
            float maxR = cellRect.Width * 0.42f;
            float r = cellRect.Width * 0.18f + (float)(1.0 - AudioPulseIntensity) * (maxR - cellRect.Width * 0.18f);
            canvas.StrokeColor = Color.FromArgb("#818CF8").WithAlpha((float)(0.75 * AudioPulseIntensity));
            canvas.StrokeSize = 2.5f;
            canvas.DrawCircle(cx, cy, r);
        }

        if (ShowVisualAudioGlyph && IsStimulusVisible && !string.IsNullOrEmpty(ActiveAudioLabel))
        {
            float stimAlpha = ComputeStimulusAlpha(StimulusProgress);
            var badgeRect = new RectF(
                cellRect.X + cellRect.Width * 0.14f,
                cellRect.Y + cellRect.Height * 0.22f,
                cellRect.Width * 0.72f,
                cellRect.Height * 0.56f);
            DrawVisualAudioBadge(canvas, badgeRect, ActiveAudioLabel, stimAlpha);
            return;
        }

        float arm = cellRect.Width * 0.14f;
        canvas.StrokeColor = IsDarkTheme ? Color.FromArgb("#475569") : Color.FromArgb("#94A3B8");
        canvas.StrokeSize = 2.2f;
        canvas.StrokeLineCap = LineCap.Round;
        canvas.DrawLine(cx - arm, cy, cx + arm, cy);
        canvas.DrawLine(cx, cy - arm, cx, cy + arm);
    }

    private void DrawVisualAudioBadge(ICanvas canvas, RectF rect, string label, float alpha)
    {
        Color indigo = Color.FromArgb("#818CF8");
        canvas.FillColor = (IsDarkTheme ? Color.FromArgb("#1E1B4B") : Color.FromArgb("#EEF2FF")).WithAlpha(alpha * 0.94f);
        canvas.FillRoundedRectangle(rect, 12f);

        canvas.StrokeColor = indigo.WithAlpha(alpha * 0.9f);
        canvas.StrokeSize = 1.8f;
        canvas.DrawRoundedRectangle(rect, 12f);

        canvas.FontColor = (IsDarkTheme ? Color.FromArgb("#E0E7FF") : Color.FromArgb("#312E81")).WithAlpha(alpha);
        canvas.FontSize = label.Length <= 2 ? 26f : 16f;
        canvas.DrawString(label, rect, HorizontalAlignment.Center, VerticalAlignment.Center);
    }

    private void DrawActiveStimulus(ICanvas canvas, RectF cellRect, float radius, float alpha, float scale)
    {
        Color stimColor = ActiveColorIndex.HasValue
            ? AccessibleStimulusColors[Math.Clamp(ActiveColorIndex.Value, 0, AccessibleStimulusColors.Length - 1)]
            : Color.FromArgb("#38BDF8");

        float inset = cellRect.Width * (1f - scale) * 0.5f;
        var scaledRect = new RectF(
            cellRect.X + inset,
            cellRect.Y + inset,
            cellRect.Width - inset * 2,
            cellRect.Height - inset * 2);

        // Halo / Glow suave exterior
        canvas.FillColor = stimColor.WithAlpha(alpha * 0.24f);
        canvas.FillRoundedRectangle(
            new RectF(cellRect.X - 3, cellRect.Y - 3, cellRect.Width + 6, cellRect.Height + 6),
            radius + 3);

        if (ActiveShapeIndex.HasValue)
        {
            // Modo Quad: dibuja forma geométrica nítida con el color activo
            DrawGeometricShape(canvas, scaledRect, Math.Clamp(ActiveShapeIndex.Value, 0, 7), stimColor.WithAlpha(alpha));
        }
        else
        {
            // Modos Single / Dual / Triple / Dual+Aritmética: bloque luminoso redondeado
            canvas.FillColor = stimColor.WithAlpha(alpha);
            canvas.FillRoundedRectangle(scaledRect, radius);

            canvas.FillColor = Colors.White.WithAlpha(alpha * 0.18f);
            canvas.FillRoundedRectangle(
                new RectF(scaledRect.X + 4, scaledRect.Y + 4, scaledRect.Width - 8, scaledRect.Height * 0.35f),
                MathF.Max(4f, radius - 3));

            if (!string.IsNullOrEmpty(ActiveArithmeticExpression))
            {
                canvas.FontColor = Color.FromArgb("#0B0F17").WithAlpha(alpha);
                canvas.FontSize = Grid4x4 ? 17f : 23f;
                canvas.DrawString(ActiveArithmeticExpression, scaledRect, HorizontalAlignment.Center, VerticalAlignment.Center);
            }
        }
    }

    private static void DrawGeometricShape(ICanvas canvas, RectF rect, int shapeIndex, Color color)
    {
        float cx = rect.Center.X;
        float cy = rect.Center.Y;
        float r = MathF.Min(rect.Width, rect.Height) * 0.36f;

        canvas.FillColor = color;
        canvas.StrokeColor = color;

        switch (shapeIndex)
        {
            case 0: // Círculo
                canvas.FillCircle(cx, cy, r);
                break;

            case 1: // Cuadrado redondeado
                canvas.FillRoundedRectangle(cx - r * 0.9f, cy - r * 0.9f, r * 1.8f, r * 1.8f, 6f);
                break;

            case 2: // Triángulo
            {
                var path = new PathF();
                path.MoveTo(cx, cy - r);
                path.LineTo(cx + r * 0.95f, cy + r * 0.85f);
                path.LineTo(cx - r * 0.95f, cy + r * 0.85f);
                path.Close();
                canvas.FillPath(path);
                break;
            }

            case 3: // Rombo
            {
                var path = new PathF();
                path.MoveTo(cx, cy - r);
                path.LineTo(cx + r, cy);
                path.LineTo(cx, cy + r);
                path.LineTo(cx - r, cy);
                path.Close();
                canvas.FillPath(path);
                break;
            }

            case 4: // Hexágono
            {
                var path = BuildRegularPolygon(cx, cy, r, sides: 6, rotationDeg: -30f);
                canvas.FillPath(path);
                break;
            }

            case 5: // Estrella de 5 puntas
            {
                var path = BuildStar(cx, cy, r, r * 0.45f, points: 5);
                canvas.FillPath(path);
                break;
            }

            case 6: // Cruz gruesa
            {
                float arm = r * 0.95f;
                float thick = r * 0.52f;
                canvas.FillRoundedRectangle(cx - arm, cy - thick / 2f, arm * 2f, thick, 4f);
                canvas.FillRoundedRectangle(cx - thick / 2f, cy - arm, thick, arm * 2f, 4f);
                break;
            }

            case 7: // Anillo (Donut)
                canvas.StrokeSize = r * 0.42f;
                canvas.DrawCircle(cx, cy, r * 0.78f);
                break;
        }
    }

    private static PathF BuildRegularPolygon(float cx, float cy, float radius, int sides, float rotationDeg)
    {
        var path = new PathF();
        for (int i = 0; i < sides; i++)
        {
            float angle = (rotationDeg + (360f * i / sides)) * MathF.PI / 180f;
            float x = cx + radius * MathF.Cos(angle);
            float y = cy + radius * MathF.Sin(angle);
            if (i == 0) path.MoveTo(x, y);
            else path.LineTo(x, y);
        }
        path.Close();
        return path;
    }

    private static PathF BuildStar(float cx, float cy, float outerR, float innerR, int points)
    {
        var path = new PathF();
        int totalVertices = points * 2;
        for (int i = 0; i < totalVertices; i++)
        {
            float r = i % 2 == 0 ? outerR : innerR;
            float angle = (-90f + (180f * i / points)) * MathF.PI / 180f;
            float x = cx + r * MathF.Cos(angle);
            float y = cy + r * MathF.Sin(angle);
            if (i == 0) path.MoveTo(x, y);
            else path.LineTo(x, y);
        }
        path.Close();
        return path;
    }

    private void DrawCenterOverlay(ICanvas canvas, RectF boardRect, string mainText, string subtitle)
    {
        canvas.FillColor = (IsDarkTheme ? Color.FromArgb("#0B0F17") : Color.FromArgb("#F3F6FB")).WithAlpha(0.82f);
        canvas.FillRoundedRectangle(boardRect, 20f);

        canvas.FontColor = Color.FromArgb("#38BDF8");
        canvas.FontSize = mainText.Length == 1 ? 76f : 34f;
        canvas.DrawString(mainText, boardRect.X, boardRect.Center.Y - 46, boardRect.Width, 68, HorizontalAlignment.Center, VerticalAlignment.Center);

        canvas.FontColor = IsDarkTheme ? Color.FromArgb("#94A3B8") : Color.FromArgb("#475569");
        canvas.FontSize = 14f;
        canvas.DrawString(subtitle, boardRect.X, boardRect.Center.Y + 26, boardRect.Width, 30, HorizontalAlignment.Center, VerticalAlignment.Center);
    }

    private static float ComputeStimulusAlpha(double progress)
    {
        if (progress < 0.12)
            return (float)(progress / 0.12);
        if (progress > 0.85)
            return (float)Math.Max(0.0, (1.0 - progress) / 0.15);
        return 1.0f;
    }
}
