using static Stifinder.Core.Text.Speech;


namespace Stifinder.App.Text;

/// <summary>Numbers, sizes and times the way they are written on screen in the chosen language.</summary>
internal static class OnScreen
{
    private static readonly string[] Units = ["KB", "MB", "GB", "TB"];

    public static string Number(int value) => value.ToString("N0", Culture);

    public static string Count(int count, string one, string many) => $"{Number(count)} {(count == 1 ? one : many)}";

    public static string Files(int count) => Count(count, Say("fil", "file"), Say("filer", "files"));

    public static string Size(long bytes)
    {
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < Units.Length)
        {
            value /= 1024;
            unit++;
        }

        // One decimal only where it tells something: 1,2 MB, but 46 MB and 24 KB.
        var text = unit >= 2 && value < 10
            ? value.ToString("0.#", Culture)
            : value.ToString("0", Culture);
        return $"{text} {(unit > 0 ? Units[unit - 1] : Say("byte", bytes == 1 ? "byte" : "bytes"))}";
    }

    /// <summary>The size a question asks for: "over 5 MB", "under 1 GB" or "mellem 10 og 50 MB".</summary>
    public static string? SizeRange(long? min, long? max)
    {
        switch (min, max)
        {
            case (null, null):
                return null;
            case (_, 0):
                return Say("tomme", "empty");
            case ({ } from, null):
                return "over " + Size(from);
            case (null, { } to):
                return "under " + Size(to);
            case ({ } from, { } to):
                var (first, last) = (Size(from), Size(to));
                var unit = last[last.LastIndexOf(' ')..];
                return first == last ? last
                    : first.EndsWith(unit, StringComparison.Ordinal) ? Say($"mellem {first[..^unit.Length]} og {last}", $"between {first[..^unit.Length]} and {last}")
                    : Say($"mellem {first} og {last}", $"between {first} and {last}");
        }
    }

    public static string When(DateTime utc, DateTime now)
    {
        var local = utc.ToLocalTime();
        if (local > now.AddMinutes(1) && local.Date != now.Date)
        {
            return local.ToString(Say("d. MMM yyyy", "d MMM yyyy"), Culture);
        }

        if (now - local < TimeSpan.FromMinutes(1) && local <= now)
        {
            return Say("Lige nu", "Just now");
        }

        if (local.Date == now.Date)
        {
            return Say("I dag ", "Today ") + local.ToString(Say("HH.mm", "HH:mm"), Culture);
        }

        if (local.Date == now.Date.AddDays(-1))
        {
            return Say("I går ", "Yesterday ") + local.ToString(Say("HH.mm", "HH:mm"), Culture);
        }

        return local.ToString(local.Year == now.Year ? Say("d. MMM HH.mm", "d MMM HH:mm") : Say("d. MMM yyyy", "d MMM yyyy"), Culture);
    }

    public static string When(DateTime utc) => When(utc, DateTime.Now);

    /// <summary>
    /// The time a question asks for: "i går", "november" or "14. dec. til 20. dec.".
    /// <paramref name="toUtc"/> is the first moment after the period, so the last day shown is the one before.
    /// </summary>
    public static string? Period(DateTime? fromUtc, DateTime? toUtc, DateTime now)
    {
        switch (fromUtc?.ToLocalTime(), toUtc?.ToLocalTime())
        {
            case (null, null):
                return null;
            case ({ } from, null):
                return Say("siden ", "since ") + Day(from);
            case (null, { } to):
                return Say("før ", "before ") + Day(to);
            case ({ } from, { } to):
                return Between(from.Date, to.AddTicks(-1).Date);
        }

        string Between(DateTime first, DateTime last)
        {
            if (first == last)
            {
                return first == now.Date ? Say("i dag", "today") : first == now.Date.AddDays(-1) ? Say("i går", "yesterday") : Day(first);
            }

            if (first.Year == last.Year && first is { Month: 1, Day: 1 } && last is { Month: 12, Day: 31 })
            {
                return first.ToString("yyyy", Culture);
            }

            if (first.Day == 1 && last == first.AddMonths(1).AddDays(-1))
            {
                return first.ToString(first.Year == now.Year ? "MMMM" : "MMMM yyyy", Culture);
            }

            return first.Year == last.Year
                ? first.ToString(Say("d. MMM", "d MMM"), Culture) + Say(" til ", " to ") + Day(last)
                : Day(first) + Say(" til ", " to ") + last.ToString(Say("d. MMM yyyy", "d MMM yyyy"), Culture);
        }

        string Day(DateTime day) => day.ToString(day.Year == now.Year ? Say("d. MMM", "d MMM") : Say("d. MMM yyyy", "d MMM yyyy"), Culture);
    }

    /// <summary>The whole date for tooltips: "torsdag den 3. november 2026 kl. 10.15".</summary>
    public static string WhenInFull(DateTime utc) =>
        utc.ToLocalTime().ToString(Say("dddd 'den' d. MMMM yyyy 'kl.' HH.mm", "dddd d MMMM yyyy 'at' HH:mm"), Culture);
}
