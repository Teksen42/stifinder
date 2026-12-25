namespace Stifinder.Core.Search;

/// <summary>The year and month a name mentions: "Lønseddel 2026-10", "referat 14 nov 2025", "IMG_20260713". 0 when there is none.</summary>
internal readonly record struct NameDate(short Year, byte Month)
{
    public static NameDate Read(List<NameWord> words)
    {
        var parts = words.Where(word => word.IsPart).ToList();
        for (var i = 0; i < parts.Count; i++)
        {
            var text = parts[i].Text;
            if (TimeWords.MonthNumber(text) is > 0 and var named && (text.Length > 3 || text is "maj" || Number(parts, i - 1) is > 0 and <= 31))
            {
                var after = AsYear(Number(parts, i + 1));
                return new((short)(after > 0 ? after : AsYear(Number(parts, i - 1))), (byte)named);
            }

            var number = Number(parts, i);
            if (text.Length == 8 && AsYear(number / 10000) is > 0 and var packedYear && number / 100 % 100 is >= 1 and <= 12 and var packedMonth)
            {
                return new((short)packedYear, (byte)packedMonth);
            }

            if (text.Length == 6 && AsYear(number / 100) is > 0 and var shortYear && number % 100 is >= 1 and <= 12 and var shortMonth)
            {
                return new((short)shortYear, (byte)shortMonth);
            }

            if (AsYear(number) == 0)
            {
                continue;
            }

            if (parts.Count > i + 1 && parts[i + 1].Text.Length == 2 && Number(parts, i + 1) is >= 1 and <= 12 and var next)
            {
                return new((short)number, (byte)next); // 2026-10
            }

            if (i >= 2 && Number(parts, i - 1) is >= 1 and <= 12 and var month && Number(parts, i - 2) is >= 1 and <= 31)
            {
                return new((short)number, (byte)month); // 03.11.2026
            }

            if (parts.Skip(i + 1).Select(part => TimeWords.MonthNumber(part.Text)).FirstOrDefault(found => found > 0) is > 0 and var later)
            {
                return new((short)number, (byte)later);
            }

            return new((short)number, 0);
        }

        return default;
    }

    private static int Number(List<NameWord> parts, int at) =>
        at >= 0 && at < parts.Count && parts[at].Text.Length <= 8 && int.TryParse(parts[at].Text, out var number) ? number : -1;

    private static int AsYear(int number) => number is >= 1990 and <= 2099 ? number : 0;
}
