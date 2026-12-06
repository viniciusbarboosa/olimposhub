namespace OlimposHub.Web.Components.Charts;

/// <summary>Escala "redonda" para os eixos (ex.: máximo 37 → eixo até 40 com marcas a cada 10).</summary>
public static class ChartMath
{
    public const int TickCount = 4;

    public static (double Max, double Step) NiceScale(double dataMax)
    {
        if (dataMax <= 0) return (TickCount, 1);
        var rawStep = dataMax / TickCount;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(rawStep)));
        var normalized = rawStep / magnitude;
        var nice = normalized <= 1 ? 1 : normalized <= 2 ? 2 : normalized <= 2.5 ? 2.5 : normalized <= 5 ? 5 : 10;
        var step = nice * magnitude;
        return (Math.Ceiling(dataMax / step) * step, step);
    }

    /// <summary>Escala para durações (ms) com passos "de relógio": 1 s, 15 s, 1 min, 5 min, 1 h...</summary>
    public static (double Max, double Step) NiceDurationScale(double dataMaxMs)
    {
        if (dataMaxMs <= 0) return (TickCount * 1_000, 1_000);
        if (dataMaxMs < 4_000) return NiceScale(dataMaxMs); // abaixo de 4 s, milissegundos "redondos"
        double[] steps = [1_000, 2_000, 5_000, 10_000, 15_000, 30_000, 60_000, 120_000, 300_000, 600_000, 900_000, 1_800_000, 3_600_000, 7_200_000, 21_600_000];
        var step = steps.FirstOrDefault(s => dataMaxMs / s <= TickCount, 43_200_000);
        return (Math.Ceiling(dataMaxMs / step) * step, step);
    }

    public static IEnumerable<double> Ticks(double max, double step)
    {
        for (var value = 0.0; value <= max + step / 1000; value += step)
            yield return value;
    }

    /// <summary>Percentual com ponto decimal (para CSS inline independente da cultura).</summary>
    public static string Pct(double value, double max) =>
        (max <= 0 ? 0 : Math.Clamp(value / max * 100, 0, 100)).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
}
