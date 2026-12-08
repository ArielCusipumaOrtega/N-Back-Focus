namespace NBack.Core.Engine;

/// <summary>
/// Genera expresiones aritméticas limpias cuyo resultado exacto está en [0..7].
/// Cuando se requiere una coincidencia N-Back con el mismo valor numérico, selecciona
/// deliberadamente una expresión distinta (ej. "2 + 4" vs "9 - 3") para entrenar
/// cálculo mental real en lugar de reconocimiento visual de cadenas.
/// </summary>
public static class ArithmeticExpressionGenerator
{
    private static readonly string[][] ExpressionsByResult =
    [
        // 0
        ["4 − 4", "7 − 7", "5 − 5", "3 − 3", "6 − 6", "8 − 8"],
        // 1
        ["5 − 4", "8 − 7", "6 − 5", "9 − 8", "3 − 2", "4 − 3"],
        // 2
        ["1 + 1", "7 − 5", "9 − 7", "6 − 4", "8 − 6", "5 − 3"],
        // 3
        ["1 + 2", "8 − 5", "9 − 6", "7 − 4", "6 − 3", "5 − 2"],
        // 4
        ["2 + 2", "1 + 3", "9 − 5", "8 − 4", "7 − 3", "2 × 2"],
        // 5
        ["2 + 3", "1 + 4", "9 − 4", "8 − 3", "7 − 2", "6 − 1"],
        // 6
        ["2 + 4", "3 + 3", "9 − 3", "8 − 2", "2 × 3", "7 − 1"],
        // 7
        ["3 + 4", "2 + 5", "9 − 2", "8 − 1", "1 + 6", "5 + 2"]
    ];

    public static string GenerateExpression(int targetResult, Random rng, string? avoidExpression = null)
    {
        int idx = Math.Clamp(targetResult, 0, ExpressionsByResult.Length - 1);
        var pool = ExpressionsByResult[idx];

        if (!string.IsNullOrEmpty(avoidExpression) && pool.Length > 1)
        {
            var filtered = pool.Where(e => !string.Equals(e, avoidExpression, StringComparison.Ordinal)).ToArray();
            if (filtered.Length > 0)
                return filtered[rng.Next(filtered.Length)];
        }

        return pool[rng.Next(pool.Length)];
    }

    public static int EvaluateExpectedResult(string expression)
    {
        string normalized = expression.Replace('−', '-').Replace('×', '*');
        var parts = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length != 3)
            throw new FormatException($"Expresión aritmética no válida: {expression}");

        int a = int.Parse(parts[0]);
        int b = int.Parse(parts[2]);
        return parts[1] switch
        {
            "+" => a + b,
            "-" => a - b,
            "*" => a * b,
            _ => throw new FormatException($"Operador no soportado: {parts[1]}")
        };
    }
}
