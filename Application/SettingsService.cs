using System;
using System.Windows;
using System.Windows.Input;

namespace FigureTools;

sealed class SettingsService(Catalog catalog, Triggers triggers)
{
    Layout State => catalog.State;

    public TriggerOptions Register()
    {
        if (State.Triggers?.Valid != true) State.Triggers = new();
        try
        {
            triggers.Apply(State.Triggers, () => { });
            return State.Triggers;
        }
        catch (Exception ex)
        {
            var fallback = State.Triggers with { Key = Key.None, Modifiers = ModifierKeys.None };
            try { triggers.Apply(fallback, () => { }); }
            catch { fallback = new(TriggerButton.None); }
            MessageBox.Show(ex.Message + Environment.NewLine + "当前可用方式：" + fallback.Summary + "。请从托盘打开设置。", "设置");
            return fallback;
        }
    }

    public void Apply(AppSettings next) => triggers.Apply(next.Triggers, () => Persist(next));

    // Triggers rolls back registrations if this transaction fails.
    void Persist(AppSettings next)
    {
        var previous = State.Settings;
        State.Settings = next;
        try
        {
            if (next.StartAtLogin != previous.StartAtLogin)
                LoginStartup.Current.Apply(next.StartAtLogin, catalog.Save);
            else catalog.Save();
        }
        catch
        {
            State.Settings = previous;
            throw;
        }
    }
}
