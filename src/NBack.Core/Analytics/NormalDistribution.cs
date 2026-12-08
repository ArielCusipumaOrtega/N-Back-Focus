namespace NBack.Core.Analytics;

/// <summary>
/// Aproximación de alta precisión de Acklam para la función cuantil normal estándar (probit / Phi^-1).
/// Error relativo máximo &lt; 1.15e-9 en todo el dominio (0, 1).
/// Utilizada en Teoría de Detección de Señales (d' y sesgo c).
/// </summary>
public static class NormalDistribution
{
    private const double A1 = -3.969683028665376e+01;
    private const double A2 =  2.209460984245205e+02;
    private const double A3 = -2.759285104469687e+02;
    private const double A4 =  1.383577518672690e+02;
    private const double A5 = -3.066479806614716e+01;
    private const double A6 =  2.506628277459239e+00;

    private const double B1 = -5.447609879822406e+01;
    private const double B2 =  1.615858368580409e+02;
    private const double B3 = -1.556989798598866e+02;
    private const double B4 =  6.680131188771972e+01;
    private const double B5 = -1.328068155288572e+01;

    private const double C1 = -7.784894002430293e-03;
    private const double C2 = -3.223964580411365e-01;
    private const double C3 = -2.400758277161838e+00;
    private const double C4 = -2.549732539343734e+00;
    private const double C5 =  4.374664141464968e+00;
    private const double C6 =  2.938163982698783e+00;

    private const double D1 =  7.784695709041462e-03;
    private const double D2 =  3.224671290700398e-01;
    private const double D3 =  2.445134137142996e+00;
    private const double D4 =  3.754408661907416e+00;

    private const double PLow = 0.02425;
    private const double PHigh = 1.0 - PLow;

    public static double InverseNormalCdf(double p)
    {
        if (double.IsNaN(p) || p <= 0.0 || p >= 1.0)
        {
            throw new ArgumentOutOfRangeException(nameof(p), p, "La probabilidad p debe estar estrictamente en (0, 1).");
        }

        if (p < PLow)
        {
            double q = Math.Sqrt(-2.0 * Math.Log(p));
            return (((((C1 * q + C2) * q + C3) * q + C4) * q + C5) * q + C6) /
                   ((((D1 * q + D2) * q + D3) * q + D4) * q + 1.0);
        }

        if (p <= PHigh)
        {
            double q = p - 0.5;
            double r = q * q;
            return (((((A1 * r + A2) * r + A3) * r + A4) * r + A5) * r + A6) * q /
                   (((((B1 * r + B2) * r + B3) * r + B4) * r + B5) * r + 1.0);
        }

        {
            double q = Math.Sqrt(-2.0 * Math.Log(1.0 - p));
            return -(((((C1 * q + C2) * q + C3) * q + C4) * q + C5) * q + C6) /
                    ((((D1 * q + D2) * q + D3) * q + D4) * q + 1.0);
        }
    }
}
