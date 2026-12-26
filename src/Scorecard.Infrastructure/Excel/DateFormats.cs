namespace Scorecard.Infrastructure.Excel;

/// <summary>Excel keeps a date as a number; only the cell's number format says that it is one.</summary>
internal static class DateFormats
{
    /// <summary>The built-in formats that show a day; 18–21 and 45–47 show a time only.</summary>
    public static bool IsBuiltInDate(int id) => id is (>= 14 and <= 17) or 22 or (>= 27 and <= 36) or (>= 50 and <= 58);

    /// <summary>A custom format shows a date when it has a day or a year, or a month without a clock.</summary>
    public static bool IsDate(string code)
    {
        var day = false;
        var month = false;
        var clock = false;
        for (var i = 0; i < code.Length; i++)
        {
            switch (code[i])
            {
                case '"':
                    i = Skip(code, i, '"');
                    break;
                case '[':
                    i = Skip(code, i, ']');
                    break;
                case '\\' or '_' or '*':
                    i++;
                    break;
                case ';':
                    return day || (month && !clock);
                case 'd' or 'D' or 'y' or 'Y':
                    day = true;
                    break;
                case 'm' or 'M':
                    month = true;
                    break;
                case 'h' or 'H' or 's' or 'S':
                    clock = true;
                    break;
            }
        }

        return day || (month && !clock);
    }

    private static int Skip(string code, int from, char end)
    {
        var at = code.IndexOf(end, from + 1);
        return at < 0 ? code.Length : at;
    }
}
