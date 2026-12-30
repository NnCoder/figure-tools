using System.Collections.Generic;

namespace FigureTools;

public sealed class StandardTools : IToolPack
{
    public IEnumerable<PluginTool> CreateTools(PluginPreferences preferences)
    {
        yield return new("stamp", "时间戳", "开发", "◷", "unix timestamp sjc", new TimestampTool());
        yield return new("calc", "日期计算器", "开发", "±", "date diff sjjsq rqjsq 时间计算器 时间差 日期加减", 
            new CalculatorTool(preferences.Read("addition") == "true", addition =>
            {
                preferences.Write("addition", addition ? "true" : "false");
            }));
        foreach (bool ms in new[] { false, true })
        {
            var action = new CopyTimestamp(ms);
            yield return new(ms ? "copy-ms" : "copy-s", action.Name, "开发", ms ? "ms" : "s", "复制时间戳 copy unix", action);
        }
        foreach (var entry in DeveloperTool.BuiltIns()) yield return entry;
    }
}
