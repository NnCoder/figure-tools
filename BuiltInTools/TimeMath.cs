using System;
using System.Globalization;

namespace FigureTools;

static class TimeMath
{
    public const string Pattern = "yyyy-MM-dd HH:mm:ss.fff";
    static readonly CultureInfo Culture = CultureInfo.InvariantCulture;
    public static string Format(DateTimeOffset time, bool utc = false) =>
        (utc ? time.UtcDateTime : time.LocalDateTime).ToString(Pattern, Culture);

    public static DateTimeOffset Parse(string text, bool utc = false)
    {
        string[] formats = { "yyyy-MM-dd", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss.FFF" };
        if (!DateTime.TryParseExact(text.Trim().Replace('T',' '), formats, Culture, DateTimeStyles.None, out var date))
            throw new FormatException("请输入日期时间，例如 2026-01-01 12:30:00.000");
        if (!utc && TimeZoneInfo.Local.IsInvalidTime(date))
            throw new FormatException("夏令时切换期间不存在这个本地时间");
        return new DateTimeOffset(date, utc ? TimeSpan.Zero : TimeZoneInfo.Local.GetUtcOffset(date));
    }

    public static DateTimeOffset FromUnix(string text, bool millis)
    {
        if (!long.TryParse(text, NumberStyles.Integer, Culture, out long value))
            throw new FormatException("时间戳应为整数");
        return millis ? DateTimeOffset.FromUnixTimeMilliseconds(value) : DateTimeOffset.FromUnixTimeSeconds(value);
    }

    public static DateTimeOffset ReadDate(string text)
    {
        text = text.Trim();
        int digits = text.TrimStart('+', '-').Length;
        if (digits is 10 or 13 && long.TryParse(text, NumberStyles.Integer, Culture, out _))
            return FromUnix(text, digits == 13);
        return Parse(text);
    }

    public static DateTimeOffset Shift(DateTimeOffset start, string[] parts, bool subtract)
    {
        int sign = subtract ? -1 : 1;
        int Whole(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return 0;
            if (!int.TryParse(value.Trim(), NumberStyles.None, Culture, out int n))
                throw new FormatException("年和月请输入非负整数");
            return n;
        }
        int months = checked((Whole(parts[0]) * 12 + Whole(parts[1])) * sign);
        if (months != 0)
        {
            var local = start.LocalDateTime.AddMonths(months);
            start = Parse(local.ToString(Pattern, Culture));
        }
        int[] factors = {86400000,3600000,60000,1000,1};
        decimal total = 0;
        for (int i = 0; i < factors.Length; i++)
        {
            var input = parts[i+2].Trim();
            if (input == "") continue;
            if (!decimal.TryParse(input, NumberStyles.AllowDecimalPoint, Culture, out var value))
                throw new FormatException("请输入非负数，向前推算请选择“减”");
            total += value * factors[i];
        }
        long ms = checked((long)decimal.Round(total, 0, MidpointRounding.AwayFromZero));
        return DateTimeOffset.FromUnixTimeMilliseconds(checked(start.ToUnixTimeMilliseconds() + sign * ms));
    }

    public static string[] Difference(DateTimeOffset start, DateTimeOffset end)
    {
        var span = end - start;
        var d = span.Duration();
        var parts = new System.Collections.Generic.List<string>();
        if (d.Days != 0) parts.Add($"{d.Days} 天");
        if (d.Hours != 0) parts.Add($"{d.Hours} 小时");
        if (d.Minutes != 0) parts.Add($"{d.Minutes} 分钟");
        if (d.Seconds != 0 || d.Milliseconds != 0 || parts.Count == 0)
            parts.Add((d.Seconds + d.Milliseconds / 1000m).ToString("0.###", Culture) + " 秒");
        decimal seconds = span.Ticks / (decimal)TimeSpan.TicksPerSecond;
        return new[] {
            (span < TimeSpan.Zero ? "−" : "") + string.Join(" ",parts),
            (seconds / 60).ToString("0.########",Culture),
            seconds.ToString("0.###",Culture)
        };
    }
}
