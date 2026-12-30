using System;

namespace FigureTools;

internal static class StandardChecks
{
    static void Check(bool ok, string check) { if (!ok) throw new Exception(check); }
    public static void CheckTools(Func<string,object> toolFor)
    {
        string Run(string id, string value, int mode = 0) => ((DeveloperTool)toolFor(id)).Run(value, mode);
        Check(Run("json", Run("json", "[1,2]"), 1) == "[1,2]", "json");
        foreach (var id in new[] { "url", "base64" })
            Check(Run(id, Run(id, "中文 + %/😊"), 1) == "中文 + %/😊", id);
        Check(Guid.TryParse(Run("uuid", "1"), out _), "uuid");
        Check(Run("hash", "abc") == "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", "hash");
        Check(Run("radix", "FF", 1).Contains("DEC   255"), "hex");
        void Assert(bool ok) { if (!ok) throw new Exception("Check failed"); }
        var start = TimeMath.Parse("1970-01-01", true);
        Assert(start.ToUnixTimeMilliseconds() == 0);
        Assert(TimeMath.Format(TimeMath.FromUnix("-1", true), true) == "1969-12-31 23:59:59.999");
        Assert(TimeMath.FromUnix("1700000000", false) == TimeMath.FromUnix("1700000000000", true));
        Assert(TimeMath.Shift(start, new[]{"0","0","0","1.5","0","0","0"},true) == start.AddMinutes(-90));
        Assert(TimeMath.Difference(start, start.AddMilliseconds(-1))[2] == "-0.001");
        Assert(TimeMath.Shift(TimeMath.Parse("2024-02-28", true),new[]{"0","0","1","0","0","0","0"},false).Day == 29);
        try { TimeMath.Parse("2025-02-29"); throw new Exception("Invalid date accepted"); } catch (FormatException) { }
        try { TimeMath.FromUnix("abc", false); throw new Exception("Invalid timestamp accepted"); } catch (FormatException) { }
        var view = new TimestampView();
        view.Utc.IsChecked = true;
        view.Unix.Text = "1700000000";
        Assert(view.UnitLabel.Text == "秒" && view.Date.Text == "2023-11-14 22:13:20.000");
        view.Unix.Text = "1700000000123";
        Assert(view.UnitLabel.Text == "毫秒" && view.Date.Text.EndsWith(".123"));
        view.Seconds.IsChecked = true;
        Assert(view.Unix.Text == "1700000000");
        view.Local.IsChecked = true;
        view.Utc.IsChecked = true;
        view.Millis.IsChecked = true;
        Assert(view.Unix.Text == "1700000000123");
        view.Unix.Text = "1700000000";
        Assert(view.Date.Text == "1970-01-20 16:13:20.000");
        view.Date.Text = "1970-01-01";
        Assert(view.Unix.Text == "0");
        view.Date.Text = "2025-02-29";
        Assert(view.Unix.Text == "" && !view.CopyUnix.IsEnabled);
        view.Unix.Text = "-1";
        Assert(view.Date.Text == "1969-12-31 23:59:59.999");
        view.Unix.Clear();
        Assert(view.Date.Text == "" && !view.CopyDate.IsEnabled);
    }
    public static void CheckArithmetic(Action<ITool> preview)
    {
        var arithmetic=new CalculatorTool(true,_=>{});
        var arithmeticView=(CalculatorView)arithmetic.CreateView();
        arithmeticView.FillSelection("2024-01-31 12:30:00.123");
        arithmeticView.Preset(0);
        Check(arithmeticView.Result(0)=="2024-02-29 12:30:00.123","leap month");
        preview(arithmetic);
    }
    public static void CheckView(string id, ITool tool, Func<object> reload)
    {
        if (tool is DeveloperTool developer && id != "uuid")
        {
            developer.SetSelectedText("  选中 + abc  ");
            Check(developer.SelectionInput?.Text == "  选中 + abc  ", "developer selection");
        }
        if (tool is CalculatorTool calculator)
        {
            var calc = (CalculatorView)calculator.CreateView();
            calculator.SetSelectedText("2026-12-16 09:00:00 至 2026-12-16 18:30:00");
            Check(calc.Diff.IsChecked == true && calc.Result(0) == "9 小时 30 分钟" &&
                calc.Result(1) == "570" && calc.Result(2) == "34200", "date range");
            calc.Swap();
            Check(calc.Result(2) == "-34200", "swap");
            calculator.SetSelectedText("1700000000\n1700000000123");
            Check(calc.Result(2) == "0.123", "mixed timestamp precision");
            calculator.SetSelectedText("2024-02-29 12:30:00.125");
            Check(calc.Add.IsChecked == true, "single date mode");
            calc.Parts[0].Text = "1";
            calc.Parts[2].Text = "0";
            Check(calc.Result(0) == "2025-02-28 12:30:00.125", "year rounding");
            calc.Preset(7);
            calc.Minus.IsChecked = true;
            calc.Parts[3].Text = "1.5";
            Check(calc.Result(0) == "2024-02-22 11:00:00.125","compound duration");
            var picker = CalculatorView.BuildCalendar(calc.Start);
            picker.SelectedDate = new DateTime(2024, 3, 1);
            Check(calc.Start.Text == "2024-03-01 12:30:00.125","calendar preserves time");
            calc.Parts[1].Text = "0.5";
            Check(calc.Result(0) == "—","invalid month");
            calc.Preset(1);
            calc.Start.Text = "2025-02-29";
            Check(calc.Result(2) == "—","invalid date clears results");
            var saved = (ITool)reload();
            var wrapper = (System.Windows.Controls.UserControl)saved.CreateView();
            var layout = (System.Windows.Controls.UserControl)wrapper.Content;
            Check(((System.Windows.Controls.RadioButton)layout.FindName("Add")).IsChecked == true,
                "remember calculator mode");
        }
        if (tool is TimestampTool stamp)
        {
            var view = (TimestampView)stamp.CreateView();
            stamp.SetSelectedText(" 1700000000 ");
            Check(view.Unix.Text == "1700000000" && view.CopyDate.IsEnabled, "selected timestamp");
            stamp.SetSelectedText("2026-01-01");
            Check(view.Date.Text == "2026-01-01" && view.CopyUnix.IsEnabled, "selected date");
        }
    }
}
