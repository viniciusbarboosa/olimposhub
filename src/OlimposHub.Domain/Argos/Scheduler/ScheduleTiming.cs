namespace OlimposHub.Domain.Argos.Scheduler;

/// <summary>Quando um agendamento roda: a cada N horas, a partir do início e (opcional) até o fim.</summary>
public sealed record ScheduleWindow(int IntervalHours, int StartMinute, int? EndMinute, DateTime AnchorUtc);

/// <summary>
/// Cálculo dos horários (puro, sem banco). Horários de início/fim são no fuso do Argos (ex.: São Paulo).
///
/// - <b>Sem horário de fim</b>: roda sem parar a cada N horas, contando a partir do início
///   (ex.: início 08:00, a cada 5 h → 08:00, 13:00, 18:00, 23:00, 04:00, 09:00...).
/// - <b>Com horário de fim</b>: janela diária. Todo dia começa no início e roda a cada N horas até o fim
///   (ex.: 08:00–18:00 a cada 4 h → 08:00, 12:00, 16:00; no dia seguinte, 08:00 de novo).
///   Fim antes do início = janela que passa da meia-noite (ex.: 22:00–06:00).
/// </summary>
public static class ScheduleTiming
{
    public const int MinutesPerDay = 24 * 60;

    /// <summary>Âncora ao salvar: hoje (no fuso do Argos), no horário de início.</summary>
    public static DateTime AnchorFor(int startMinute, DateTime nowUtc, TimeZoneInfo tz)
    {
        var today = TimeZoneInfo.ConvertTimeFromUtc(Utc(nowUtc), tz).Date;
        return ToUtc(today.AddMinutes(startMinute), tz);
    }

    /// <summary>Próxima execução depois de <paramref name="afterUtc"/> (estritamente depois).</summary>
    public static DateTime NextRunUtc(ScheduleWindow window, DateTime afterUtc, TimeZoneInfo tz)
    {
        afterUtc = Utc(afterUtc);
        var interval = TimeSpan.FromHours(Math.Max(1, window.IntervalHours));

        if (window.EndMinute is not { } end)
        {
            var anchor = Utc(window.AnchorUtc);
            if (afterUtc < anchor) return anchor;
            var steps = (afterUtc - anchor).Ticks / interval.Ticks + 1;
            return anchor + TimeSpan.FromTicks(steps * interval.Ticks);
        }

        // Janela diária: confere o dia anterior (janela que passa da meia-noite), hoje e os próximos.
        var length = ((end - window.StartMinute) % MinutesPerDay + MinutesPerDay) % MinutesPerDay;
        var localDay = TimeZoneInfo.ConvertTimeFromUtc(afterUtc, tz).Date;
        for (var offset = -1; offset <= 2; offset++)
        {
            var dayStart = localDay.AddDays(offset).AddMinutes(window.StartMinute);
            for (var minutes = 0; minutes <= length; minutes += window.IntervalHours * 60)
            {
                var slot = ToUtc(dayStart.AddMinutes(minutes), tz);
                if (slot > afterUtc) return slot;
            }
        }
        // Não acontece (sempre há um horário nos próximos dias), mas garante um valor.
        return afterUtc + interval;
    }

    /// <summary>As próximas <paramref name="count"/> execuções (para mostrar na tela).</summary>
    public static IReadOnlyList<DateTime> Upcoming(ScheduleWindow window, DateTime afterUtc, TimeZoneInfo tz, int count)
    {
        var list = new List<DateTime>(count);
        var cursor = afterUtc;
        for (var i = 0; i < count; i++)
        {
            cursor = NextRunUtc(window, cursor, tz);
            list.Add(cursor);
        }
        return list;
    }

    /// <summary>Texto curto, ex.: "A cada 2 horas, das 08:00 às 18:00".</summary>
    public static string Describe(int intervalHours, int startMinute, int? endMinute)
    {
        var every = intervalHours == 1 ? "A cada hora" : $"A cada {intervalHours} horas";
        if (endMinute is { } end) return $"{every}, das {Clock(startMinute)} às {Clock(end)}";
        if (intervalHours == 24) return $"Todo dia às {Clock(startMinute)}";
        return $"{every}, a partir das {Clock(startMinute)}";
    }

    public static string Clock(int minuteOfDay) => $"{minuteOfDay / 60:00}:{minuteOfDay % 60:00}";

    public static bool IsValidMinute(int minute) => minute is >= 0 and < MinutesPerDay;

    private static DateTime Utc(DateTime value) => DateTime.SpecifyKind(value, DateTimeKind.Utc);

    /// <summary>Horário local → UTC. Horário que "não existe" (início do horário de verão) anda 1 hora.</summary>
    private static DateTime ToUtc(DateTime local, TimeZoneInfo tz)
    {
        local = DateTime.SpecifyKind(local, DateTimeKind.Unspecified);
        if (tz.IsInvalidTime(local)) local = local.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, tz);
    }
}
