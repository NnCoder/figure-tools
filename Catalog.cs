using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

using System.Text;
using System.Text.Json;

namespace FigureTools;

public interface IToolInfo
{
    string Group => "插件";
    string Keywords => "";
    string Icon => "◇";
}

public interface IQuickAction
{
    string Name { get; }
    void Execute();
}

record Entry(string Id, string Name, string Category, string Icon, string Keys, object Tool, string? File = null);

sealed record AppSettings(TriggerOptions Triggers, bool HidePanelOutside = true,
    bool CloseLibraryOutside = true, bool ShowOnStartup = true, bool WheelPaging = true, bool ShowRecent = true, bool StartAtLogin = false, bool UseSelection = true);

sealed class Layout
{
    public List<string> Groups { get; set; } = new();
    public List<string> Order { get; set; } = new();
    public string?[] Pins { get; set; } = new string?[] { "stamp", "calc", null, null };
    public List<string> Recent { get; set; } = new();
    public Dictionary<string, string> Names { get; set; } = new();
    public Dictionary<string, string> Locations { get; set; } = new();
    public HashSet<string> Hidden { get; set; } = new();
    public string Current { get; set; } = "开发";
    public bool HidePanelOutside { get; set; } = true;
    public bool CloseLibraryOutside { get; set; } = true;
    public TriggerOptions Triggers { get; set; } = new();
    public bool ShowOnStartup { get; set; } = true;
    public bool WheelPaging { get; set; } = true;
    public bool ShowRecent { get; set; } = true;
    public bool UseSelection { get; set; } = true;
    public bool CalculatorAddition { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool StartAtLogin { get; set; }

    // Keep the flat layout.json format used by previous releases.
    [System.Text.Json.Serialization.JsonIgnore]
    public AppSettings Settings
    {
        get => new(Triggers, HidePanelOutside, CloseLibraryOutside, ShowOnStartup, WheelPaging, ShowRecent, StartAtLogin, UseSelection);
        set
        {
            Triggers = value.Triggers;
            HidePanelOutside = value.HidePanelOutside;
            CloseLibraryOutside = value.CloseLibraryOutside;
            ShowOnStartup = value.ShowOnStartup;
            WheelPaging = value.WheelPaging;
            ShowRecent = value.ShowRecent;
            StartAtLogin = value.StartAtLogin;
            UseSelection = value.UseSelection;
        }
    }
    public int Version { get; set; }
}

sealed record CopyTimestamp(bool Milliseconds) : IQuickAction
{
    public string Name => Milliseconds ? "复制毫秒戳" : "复制秒戳";
    public void Execute()
    {
        var now = DateTimeOffset.Now;
        System.Windows.Clipboard.SetText((Milliseconds ? now.ToUnixTimeMilliseconds() : now.ToUnixTimeSeconds()).ToString());
    }
}

sealed partial class Catalog
{
    public static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "plugins");
    readonly string path;
    public readonly Dictionary<string, Entry> Items = new();
    public readonly List<string> Errors = new();
    public bool NeedsMigration { get; private set; }
    public Layout State { get; private set; } = new();

    public Catalog(string? settings = null, string? pluginFolder = null)
    {
        PluginFolder = pluginFolder ?? Folder;
        path = settings ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FigureTools", "layout.json");
        if (File.Exists(path))
        {
            try
            {
                var s = JsonSerializer.Deserialize<Layout>(File.ReadAllText(path));
                if (s?.Pins?.Length != 4 || s.Groups == null || s.Order == null || s.Recent == null ||
                    s.Hidden == null || s.Names == null || s.Locations == null) throw new InvalidDataException();
                State = s;
                NeedsMigration = s.Version < 1;
            }
            catch (Exception e) { Errors.Add("布局读取失败，使用默认布局。" + e.Message); }
        }
        if (State.Version < 1)
        {
            State.Groups = State.Groups.Select(g => g == "时间" ? "开发" : g).Distinct().ToList();
            foreach (var id in State.Locations.Keys.ToArray())
                if (State.Locations[id] == "时间") State.Locations[id] = "开发";
            State.Current = "开发";
            State.Version = 1;
        }
        Add(new("stamp", "时间戳", "开发", "◷", "unix timestamp sjc", new TimestampTool()));
        Add(new("calc", "日期计算器", "开发", "±", "date diff sjjsq rqjsq 时间计算器 时间差 日期加减", 
            new CalculatorTool(State.CalculatorAddition, addition =>
            {
                State.CalculatorAddition = addition;
                Save();
            })));
        foreach (bool ms in new[] { false, true })
        {
            var action = new CopyTimestamp(ms);
            Add(new(ms ? "copy-ms" : "copy-s", action.Name, "开发", ms ? "ms" : "s", "复制时间戳 copy unix", action));
        }
        foreach (var entry in DeveloperTool.BuiltIns()) Add(entry);
        ReloadPlugins();
        Errors.AddRange(PluginErrors);
    }

    void NormalizeLayout()
    {
        State.Order = State.Order.Where(Items.ContainsKey).Distinct().ToList();
        State.Groups = State.Groups.Where(g => !string.IsNullOrWhiteSpace(g)).Distinct().ToList();
        if (!State.Groups.Contains(State.Current)) State.Current = State.Groups.First();
        for (int i = 0; i < 4; i++)
            if (State.Pins[i] is string id && (!Items.ContainsKey(id) || State.Hidden.Contains(id))) State.Pins[i] = null;
    }

    internal void Add(Entry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.Name) || string.IsNullOrWhiteSpace(entry.Category)) throw new InvalidDataException("工具名或组名为空");
        Items.Add(entry.Id, entry);
        if (!State.Order.Contains(entry.Id)) State.Order.Add(entry.Id);
        var g = Group(entry.Id);
        if (!State.Groups.Contains(g)) State.Groups.Add(g);
    }

    public string Name(string id) => State.Names.GetValueOrDefault(id) ?? Items[id].Name;
    public string Group(string id) => State.Locations.GetValueOrDefault(id) ?? Items[id].Category;

    static readonly Encoding Gb = CodePagesEncodingProvider.Instance.GetEncoding(936)!;
    static readonly int[] Starts = { 1601, 1637, 1833, 2078, 2274, 2302, 2433, 2594, 2787, 3106, 3212, 3472, 3635, 3722, 3730, 3858, 4027, 4086, 4390, 4558, 4684, 4925, 5249 };
    static string Initials(string text)
    {
        var result = new StringBuilder();
        foreach (char c in text)
        {
            if (char.IsAsciiLetterOrDigit(c)) { result.Append(c); continue; }
            var bytes = Gb.GetBytes(c.ToString());
            if (bytes.Length != 2) continue;
            int code = (bytes[0] - 160) * 100 + bytes[1] - 160;
            if (code >= 1601 && code <= 5589) result.Append("abcdefghjklmnopqrstwxyz"[Array.FindLastIndex(Starts, n => code >= n)]);
        }
        return result.ToString();
    }

    public List<string> Find(string query, bool library = false)
    {
        query = query.Trim();
        var ids = State.Order.Where(id => library || !State.Hidden.Contains(id));
        if (query == "") return ids.Where(id => library || Group(id) == State.Current).ToList();
        return ids.Where(id =>
        {
            var item = Items[id];
            return $"{Name(id)} {item.Name} {item.Keys} {Group(id)} {Initials(Name(id))}".Contains(query, StringComparison.OrdinalIgnoreCase);
        }).OrderByDescending(id => Name(id).StartsWith(query, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    public void Pin(string id, int slot)
    {
        int old = Array.IndexOf(State.Pins, id);
        if (old >= 0) State.Pins[old] = State.Pins[slot];
        State.Pins[slot] = id;
        State.Hidden.Remove(id);
    }

    public void Move(string id, string group, string? before = null)
    {
        if (before == id) return;
        State.Locations[id] = group;
        State.Order.Remove(id);
        State.Order.Insert(before == null ? State.Order.Count : State.Order.IndexOf(before), id);
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(State));
        File.Move(path + ".tmp", path, true);
    }
}











