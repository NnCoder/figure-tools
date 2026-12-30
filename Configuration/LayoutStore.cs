using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace FigureTools;

sealed class LayoutStore(string path)
{
    public Layout Load(List<string> errors, out bool needsMigration)
    {
        var state = new Layout();
        needsMigration = false;
        if (File.Exists(path))
        {
            try
            {
                var s = JsonSerializer.Deserialize<Layout>(File.ReadAllText(path));
                if (s?.Pins?.Length != 4 || s.Groups == null || s.Order == null || s.Recent == null ||
                    s.Hidden == null || s.Names == null || s.Locations == null) throw new InvalidDataException();
                s.PluginSettings ??= new();
                if (s.CalculatorAddition) s.PluginSettings.TryAdd("FigureTools.Standard/addition", "true");
                s.Usage ??= new();
                state = s;
                needsMigration = s.Version < 1;
            }
            catch (Exception e) { errors.Add("布局读取失败，使用默认布局。" + e.Message); }
        }
        if (state.Version < 1)
        {
            state.Groups = state.Groups.Select(g => g == "时间" ? "开发" : g).Distinct().ToList();
            foreach (var id in state.Locations.Keys.ToArray())
                if (state.Locations[id] == "时间") state.Locations[id] = "开发";
            state.Current = "开发";
            state.Version = 1;
        }
        return state;
    }

    public void Save(Layout state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(state));
        File.Move(path + ".tmp", path, true);
    }
}
