using System.Collections.Generic;

namespace FigureTools;

sealed record AppSettings(TriggerOptions Triggers, bool HidePanelOutside = true,
    bool CloseLibraryOutside = true, bool ShowOnStartup = true, bool WheelPaging = true, bool ShowRecent = true, bool StartAtLogin = false, bool UseSelection = true, bool DeveloperMode = false);

sealed record ToolUse(string Id, System.DateTimeOffset At);

sealed class Layout
{
    public List<string> Groups { get; set; } = new();
    public List<string> Order { get; set; } = new();
    public string?[] Pins { get; set; } = new string?[] { "stamp", "calc", null, null };
    public List<ToolUse> Usage { get; set; } = new();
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
    public bool DeveloperMode { get; set; }
    public Dictionary<string, string> PluginSettings { get; set; } = new();
    public bool CalculatorAddition { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool StartAtLogin { get; set; }

    // Keep the flat layout.json format used by previous releases.
    [System.Text.Json.Serialization.JsonIgnore]
    public AppSettings Settings
    {
        get => new(Triggers, HidePanelOutside, CloseLibraryOutside, ShowOnStartup, WheelPaging, ShowRecent, StartAtLogin, UseSelection, DeveloperMode);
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
            DeveloperMode = value.DeveloperMode;
        }
    }
    public int Version { get; set; }
}
