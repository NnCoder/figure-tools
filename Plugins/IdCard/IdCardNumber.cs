using System;
using System.Collections.Generic;
using System.Globalization;

namespace FigureTools.Plugins.IdCard;

public enum IdCardSex
{
    Random,
    Male,
    Female
}

public static class IdCardNumber
{
    public const int MaxCount = 1000;
    static readonly int[] Weights = { 7, 9, 10, 5, 8, 4, 2, 1, 6, 3, 7, 9, 10, 5, 8, 4, 2 };
    const string CheckCodes = "10X98765432";
    static readonly DateOnly MinBirth = new(1900, 1, 1);

    // 各省级行政区取一个常见区县代码，区划代码留空时随机选用。
    static readonly string[] SampleRegions =
    {
        "110101", "110105", "110108", "120101", "130102", "140105", "150102",
        "210102", "210202", "220102", "230103", "310101", "310104", "310115",
        "320102", "320508", "330106", "330203", "340104", "350102", "350203",
        "360102", "370102", "370202", "410105", "420106", "420111", "430102",
        "430104", "440103", "440106", "440304", "440305", "450103", "460106",
        "500103", "500112", "510104", "510107", "520102", "530102", "540102",
        "610113", "620102", "630103", "640104", "650104"
    };

    public static IReadOnlyList<string> Generate(string regionText, string startText, string endText,
        IdCardSex sex, string countText, DateOnly today)
    {
        if (!int.TryParse(countText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int count) ||
            count < 1 || count > MaxCount)
            throw new FormatException($"数量请输入 1 至 {MaxCount} 之间的整数");

        string region = regionText.Trim();
        if (region.Length > 0 && !IsRegionCode(region)) throw new FormatException("区划代码应为 6 位数字，例如 110101");

        var start = ParseDate(startText, "起始日期");
        var end = ParseDate(endText, "结束日期");
        if (start < MinBirth) throw new FormatException("出生日期不能早于 1900-01-01");
        if (start > end) throw new FormatException("起始日期不能晚于结束日期");
        if (end > today) throw new FormatException("出生日期不能晚于今天");

        int days = end.DayNumber - start.DayNumber;
        var result = new string[count];
        for (int i = 0; i < count; i++)
        {
            string area = region.Length > 0 ? region : SampleRegions[Random.Shared.Next(SampleRegions.Length)];
            var birth = start.AddDays(Random.Shared.Next(days + 1));
            bool male = sex switch
            {
                IdCardSex.Male => true,
                IdCardSex.Female => false,
                _ => Random.Shared.Next(2) == 0
            };
            // 顺序码末位奇数为男、偶数为女，范围 001 至 998。
            int sequence = Random.Shared.Next(499) + 1;
            sequence = male ? sequence * 2 - 1 : sequence * 2;
            string body = area
                + birth.ToString("yyyyMMdd", CultureInfo.InvariantCulture)
                + sequence.ToString("000", CultureInfo.InvariantCulture);
            result[i] = body + CheckDigit(body);
        }
        return result;
    }

    public static bool IsRegionCode(string text)
    {
        if (text.Length != 6 || text[0] == '0') return false;
        foreach (char c in text)
            if (c is < '0' or > '9') return false;
        return true;
    }

    public static char CheckDigit(string body)
    {
        if (body.Length != 17) throw new ArgumentException("主体码应为 17 位", nameof(body));
        int sum = 0;
        for (int i = 0; i < 17; i++)
        {
            if (body[i] is < '0' or > '9') throw new ArgumentException("主体码只能包含数字", nameof(body));
            sum += (body[i] - '0') * Weights[i];
        }
        return CheckCodes[sum % 11];
    }

    public static bool IsValid(string number)
    {
        if (number is not { Length: 18 }) return false;
        string body = number[..17];
        foreach (char c in body)
            if (c is < '0' or > '9') return false;
        if (!DateOnly.TryParseExact(number.Substring(6, 8), "yyyyMMdd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out _)) return false;
        return number[17] == CheckDigit(body);
    }

    static DateOnly ParseDate(string text, string label)
    {
        string[] formats = { "yyyy-MM-dd", "yyyy/MM/dd", "yyyyMMdd" };
        if (!DateOnly.TryParseExact(text.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            throw new FormatException($"{label}格式应为 yyyy-MM-dd，例如 1995-06-01");
        return date;
    }
}
