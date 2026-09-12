namespace Clipwell.Core;

/// <summary>
/// "2 минуты назад" / "2 minutes ago". macOS gets this from
/// RelativeDateTimeFormatter; Windows has no equivalent that speaks both
/// languages the same way, so the (small) rules live here — and are tested.
/// </summary>
public static class RelativeTime
{
    public static string String(DateTimeOffset date) => String(date, DateTimeOffset.Now);

    public static string String(DateTimeOffset date, DateTimeOffset now)
    {
        var seconds = (now - date).TotalSeconds;

        // A clock skew or an item created "in the future" must not render as a
        // negative age.
        if (seconds < 5) return L.Get("time.just_now");

        if (seconds < 60) return Ago((int)seconds, "second", "секунду", "секунды", "секунд");

        var minutes = seconds / 60;
        if (minutes < 60) return Ago((int)minutes, "minute", "минуту", "минуты", "минут");

        var hours = minutes / 60;
        if (hours < 24) return Ago((int)hours, "hour", "час", "часа", "часов");

        var days = hours / 24;
        if (days < 7) return Ago((int)days, "day", "день", "дня", "дней");

        var weeks = days / 7;
        if (weeks < 5) return Ago((int)weeks, "week", "неделю", "недели", "недель");

        var months = days / 30;
        if (months < 12) return Ago((int)Math.Max(1, months), "month", "месяц", "месяца", "месяцев");

        var years = days / 365;
        return Ago((int)Math.Max(1, years), "year", "год", "года", "лет");
    }

    private static string Ago(int n, string enUnit, string ruOne, string ruFew, string ruMany)
    {
        if (L.IsRussian) return $"{n} {Plural.RuForm(n, ruOne, ruFew, ruMany)} назад";
        return n == 1 ? $"1 {enUnit} ago" : $"{n} {enUnit}s ago";
    }
}
