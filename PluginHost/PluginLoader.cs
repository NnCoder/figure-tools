using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;

namespace FigureTools;

sealed partial class Catalog
{
    public string PluginFolder { get; }
    public readonly List<string> PluginErrors = new();
    public event Action<string>? RemovingTool;
    readonly Dictionary<string, Module> modules = new(StringComparer.OrdinalIgnoreCase);

    // Share the host contracts, but keep plugin versions in separate collectible
    // contexts. Reading managed DLLs into memory leaves the originals replaceable.
    sealed class PluginContext(string folder) : AssemblyLoadContext(isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName name)
        {
            var host = typeof(ITool).Assembly;
            if (name.Name == host.GetName().Name) return host;
            if (string.IsNullOrEmpty(name.Name) || Path.GetFileName(name.Name) != name.Name) return null;
            var file = Path.Combine(folder, name.Name + ".dll");
            if (!File.Exists(file)) return null;
            using var stream = new MemoryStream(File.ReadAllBytes(file));
            return LoadFromStream(stream);
        }
    }

    sealed record Module(PluginContext Context, string Hash, List<Entry> Entries);

    void Release(Module module)
    {
        foreach (var entry in module.Entries)
        {
            try { (entry.Tool as IDisposable)?.Dispose(); }
            catch (Exception ex) { PluginErrors.Add(entry.Name + " 释放失败：" + ex.Message); }
        }
        module.Context.Unload();
    }

    Module Prepare(string file, byte[] bytes, string hash)
    {
        var module = new Module(new PluginContext(Path.GetDirectoryName(file)!), hash, new());
        try
        {
            using var stream = new MemoryStream(bytes);
            var assembly = module.Context.LoadFromStream(stream);
            foreach (var type in assembly.GetExportedTypes())
            {
                if (type.IsAbstract || type.ContainsGenericParameters) continue;
                if (typeof(IToolPack).IsAssignableFrom(type))
                {
                    var pack = (IToolPack)Activator.CreateInstance(type)!;
                    var pluginName = assembly.GetName().Name!;
                    var namePrefix = pluginName + "/";
                    var dataDir = Path.Combine(PluginFolder, ".data", pluginName);
                    var preferences = new PluginPreferences(
                        key => State.PluginSettings.GetValueOrDefault(namePrefix + key),
                        (key, value) => { State.PluginSettings[namePrefix + key] = value; Save(); },
                        dataDir);
                    foreach (var spec in pack.CreateTools(preferences))
                    {
                        // The bundled pack preserves IDs from layouts written before tools became plugins.
                        var key = assembly.GetName().Name == "FigureTools.Standard" ? spec.Id : namePrefix + spec.Id;
                        if (string.IsNullOrWhiteSpace(spec.Id) || string.IsNullOrWhiteSpace(spec.Name) ||
                            string.IsNullOrWhiteSpace(spec.Category) || spec.Tool is not (ITool or IQuickAction))
                            throw new InvalidDataException("工具包包含无效入口");
                        if (State.Hidden.Contains(key)) (spec.Tool as IDisposable)?.Dispose();
                        module.Entries.Add(new(key, spec.Name, spec.Category, spec.Icon, spec.Keys, spec.Tool, file));
                    }
                    continue;
                }
                if (!(typeof(ITool).IsAssignableFrom(type) || typeof(IQuickAction).IsAssignableFrom(type))) continue;
                var id = assembly.GetName().Name + "/" + type.FullName;
                if (Items.TryGetValue(id, out var existing) &&
                    !StringComparer.OrdinalIgnoreCase.Equals(existing.File, file))
                    throw new InvalidDataException($"工具 {existing.Name} 已由 {Path.GetFileName(existing.File)} 加载");
                var tool = Activator.CreateInstance(type)!;
                try
                {
                    var info = tool as IToolInfo;
                    var name = tool is ITool view ? view.Name : ((IQuickAction)tool).Name;
                    var group = info?.Group ?? "插件";
                    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(group))
                        throw new InvalidDataException("工具名或分组为空");
                    if (State.Hidden.Contains(id)) (tool as IDisposable)?.Dispose();
                    module.Entries.Add(new(id, name, group, info?.Icon ?? "◇", info?.Keywords ?? "", tool, file));
                }
                catch { (tool as IDisposable)?.Dispose(); throw; }
            }
            var ids = new HashSet<string>();
            foreach (var entry in module.Entries)
                if (!ids.Add(entry.Id) || (Items.TryGetValue(entry.Id, out var other) &&
                    !StringComparer.OrdinalIgnoreCase.Equals(other.File, file)))
                    throw new InvalidDataException("工具 ID 重复：" + entry.Id);
            return module;
        }
        catch { Release(module); throw; }
    }

    void ReplaceModule(string file, Module? next)
    {
        if (modules.Remove(file, out var old))
        {
            foreach (var entry in old.Entries)
            {
                try { RemovingTool?.Invoke(entry.Id); }
                catch (Exception ex) { PluginErrors.Add(entry.Name + " 关闭失败：" + ex.Message); }
                Items.Remove(entry.Id);
            }
            Release(old);
        }
        if (next == null) return;
        modules[file] = next;
        foreach (var entry in next.Entries) Add(entry);
    }

    internal void SetToolEnabled(string id, bool enabled)
    {
        if (!enabled)
        {
            State.Hidden.Add(id);
            for (int i = 0; i < 4; i++) if (State.Pins[i] == id) State.Pins[i] = null;
            RemovingTool?.Invoke(id);
            if (Items.TryGetValue(id, out var entry)) (entry.Tool as IDisposable)?.Dispose();
            return;
        }
        State.Hidden.Remove(id);
        if (Items.TryGetValue(id, out var current) && current.File is string file && File.Exists(file))
        {
            try
            {
                var bytes = File.ReadAllBytes(file);
                var hash = Convert.ToHexString(SHA256.HashData(bytes));
                ReplaceModule(file, Prepare(file, bytes, hash));
            }
            catch (Exception ex) { PluginErrors.Add(Path.GetFileName(file) + "：" + ex.GetBaseException().Message); }
        }
    }

    public bool ReloadPlugins()
    {
        PluginErrors.Clear();
        bool changed = false;
        string[] files;
        try
        {
            files = Directory.Exists(PluginFolder) ? Directory.GetFiles(PluginFolder, "*.dll").Concat(
                Directory.GetDirectories(PluginFolder).Where(d => !Path.GetFileName(d).StartsWith('.'))
                    .Select(MainDll).OfType<string>()).ToArray() : [];
        }
        catch (Exception ex)
        {
            PluginErrors.Add(ex.Message);
            NormalizeLayout();
            return false;
        }
        foreach (var missing in modules.Keys.Except(files, StringComparer.OrdinalIgnoreCase).ToArray())
        {
            ReplaceModule(missing, null);
            changed = true;
        }
        foreach (var file in files.OrderByDescending(file =>
            Path.GetFileName(file).Equals("FigureTools.Standard.dll", StringComparison.OrdinalIgnoreCase))
            .ThenBy(file => file, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var bytes = File.ReadAllBytes(file);
                var hash = Convert.ToHexString(SHA256.HashData(bytes));
                modules.TryGetValue(file, out var old);
                if (old?.Hash == hash) continue;
                var next = Prepare(file, bytes, hash);
                if (next.Entries.Count == 0 && old?.Entries.Count > 0)
                {
                    Release(next);
                    throw new InvalidDataException("新版未提供有效工具");
                }
                ReplaceModule(file, next);
                changed = true;
            }
            catch (Exception ex)
            {
                var reason = ex is ReflectionTypeLoadException types
                    ? types.LoaderExceptions.FirstOrDefault()?.Message : ex.GetBaseException().Message;
                PluginErrors.Add(Path.GetFileName(file) + "：" + reason +
                    (modules.ContainsKey(file) ? "（本次继续使用旧版）" : ""));
            }
        }
        NormalizeLayout();
        return changed;
    }

    public int InstallPlugin(string source)
    {
        Directory.CreateDirectory(PluginFolder);
        var file = Path.Combine(PluginFolder, Path.GetFileName(source));
        var bytes = File.ReadAllBytes(source);
        var next = Prepare(file, bytes, Convert.ToHexString(SHA256.HashData(bytes)));
        var temp = Path.Combine(PluginFolder, Guid.NewGuid() + ".tmp");
        try
        {
            if (next.Entries.Count == 0) throw new InvalidDataException("未找到公开的 ITool 或 IQuickAction 工具");
            if (!StringComparer.OrdinalIgnoreCase.Equals(file, Path.GetFullPath(source)))
            {
                File.WriteAllBytes(temp, bytes);
                File.Move(temp, file, true);
            }
        }
        catch { Release(next); throw; }
        finally { if (File.Exists(temp)) File.Delete(temp); }
        ReplaceModule(file, next);
        NormalizeLayout();
        return next.Entries.Count;
    }

    public void DisablePlugin(string file)
    {
        if (!modules.ContainsKey(file)) return;
        var dir = Path.GetDirectoryName(file)!;
        if (!StringComparer.OrdinalIgnoreCase.Equals(dir, PluginFolder))
        {
            Directory.Move(dir, Path.Combine(PluginFolder, "." + Path.GetFileName(dir) + ".disabled-" + Guid.NewGuid().ToString("N")));
            ReplaceModule(file, null);
            NormalizeLayout();
            return;
        }
        var disabled = file + ".disabled";
        if (File.Exists(disabled)) disabled += "." + Guid.NewGuid().ToString("N");
        File.Move(file, disabled);
        ReplaceModule(file, null);
        NormalizeLayout();
    }
}


