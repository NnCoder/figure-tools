using System;
using System.IO;
using System.Linq;

namespace FigureTools;

sealed partial class Catalog
{
    static string? MainDll(string dir)
    {
        var folder = new DirectoryInfo(dir);
        if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
        var named = Path.Combine(dir, folder.Name + ".dll");
        if (File.Exists(named)) return named;
        var files = Directory.GetFiles(dir, "*.dll")
            .Where(f => !Path.GetFileName(f).Equals("FigureTools.dll", StringComparison.OrdinalIgnoreCase)).ToArray();
        return files.Length == 1 ? files[0] : null;
    }

    public int InstallFolder(string source)
    {
        var root = new DirectoryInfo(source);
        var destination = Path.Combine(PluginFolder, root.Name);
        if (root.Name.Length == 0 || root.Name.StartsWith('.') || Directory.Exists(destination))
            throw new IOException("请选择独立的插件目录，已安装的同名目录请直接在 plugins 中更新。");
        if (Path.GetFullPath(destination).StartsWith(root.FullName + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new IOException("不能安装包含插件目录的上级文件夹。");
        var main = MainDll(root.FullName) ?? throw new InvalidDataException("请在文件夹根目录放置一个插件 DLL。多个 DLL 时主 DLL 须与文件夹同名。");
        Directory.CreateDirectory(PluginFolder);
        var stage = Path.Combine(PluginFolder, ".install-" + Guid.NewGuid().ToString("N"));
        void CopyTree(DirectoryInfo folder, string target)
        {
            Directory.CreateDirectory(target);
            foreach (var item in folder.EnumerateFileSystemInfos())
            {
                if (item.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new IOException("插件包不能包含链接。");
                var path = Path.Combine(target, item.Name);
                if (item is DirectoryInfo child) CopyTree(child, path);
                else File.Copy(item.FullName, path);
            }
        }
        Directory.CreateDirectory(stage);
        try
        {
            CopyTree(root, stage);
            Directory.Move(stage, destination);
        }
        catch { Directory.Delete(stage, true); throw; }
        try { return InstallPlugin(Path.Combine(destination, Path.GetFileName(main))); }
        catch
        {
            Directory.Move(destination, stage);
            Directory.Delete(stage, true);
            throw;
        }
    }
}
