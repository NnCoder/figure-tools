using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace FigureTools;

record Entry(string Id, string Name, string Category, string Icon, string Keys, object Tool, string? File = null);

sealed partial class Catalog
{
    public static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "plugins");
    readonly LayoutStore store;
    public readonly Dictionary<string, Entry> Items = new();
    public readonly List<string> Errors = new();
    public bool NeedsMigration { get; private set; }
    public Layout State { get; }

    public Catalog(string? settings = null, string? pluginFolder = null)
    {
        PluginFolder = pluginFolder ?? Folder;
        store = new LayoutStore(settings ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FigureTools", "layout.json"));
        State = store.Load(Errors, out bool needsMigration);
        NeedsMigration = needsMigration;
        if (State.Groups.Count == 0) State.Groups.Add("开发");
        ReloadPlugins();
        Errors.AddRange(PluginErrors);
    }

    void NormalizeLayout()
    {
        State.Order = State.Order.Where(Items.ContainsKey).Distinct().ToList();
        State.Groups = State.Groups.Where(g => !string.IsNullOrWhiteSpace(g)).Distinct().ToList();
        if (State.Groups.Count == 0) State.Groups.Add("开发");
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

    Dictionary<string, double> usageScores = new();

    public void RecordUse(string id, DateTimeOffset now)
    {
        State.Usage.RemoveAll(use => use == null || now - use.At >= TimeSpan.FromDays(30));
        State.Usage.Add(new ToolUse(id, now));
        if (State.Usage.Count > 512) State.Usage.RemoveRange(0, State.Usage.Count - 512);
        State.Recent.Remove(id);
        State.Recent.Insert(0, id);
        State.Recent = State.Recent.Take(6).ToList();
    }

    public void RefreshUsageScores(DateTimeOffset now)
    {
        usageScores = State.Usage
            .Where(use => use?.Id != null && now - use.At < TimeSpan.FromDays(30))
            .GroupBy(use => use.Id)
            .ToDictionary(group => group.Key, group => group.Sum(use =>
                Math.Pow(0.5, Math.Max(0, (now - use.At).TotalDays) / 7)));
    }

    public List<string> Find(string query, bool library = false)
    {
        query = query.Trim();
        var ids = State.Order.Where(id => library || !State.Hidden.Contains(id));
        if (query == "")
        {
            if (library) return ids.ToList();
            return ids.Where(id => Group(id) == State.Current)
                .OrderByDescending(id => usageScores.GetValueOrDefault(id)).ToList();
        }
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

    public void Save() => store.Save(State);
}
