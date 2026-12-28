using System;
using System.IO;
using System.Runtime.InteropServices;

namespace FigureTools;

// Use the current user's visible Startup shortcut as the source of truth.
internal sealed class LoginStartup(string directory)
{
    public static LoginStartup Current => new(Environment.GetFolderPath(Environment.SpecialFolder.Startup));
    readonly string executable = Path.Combine(AppContext.BaseDirectory, "FigureTools.exe");
    string Link => Path.Combine(directory, "FigureTools.lnk");

    string Shortcut(string path, bool create)
    {
        var type = Type.GetTypeFromProgID("WScript.Shell", true)!;
        dynamic shell = Activator.CreateInstance(type)!;
        try
        {
            dynamic shortcut = shell.CreateShortcut(path);
            try
            {
                if (create)
                {
                    shortcut.TargetPath = executable;
                    shortcut.WorkingDirectory = AppContext.BaseDirectory;
                    shortcut.Description = "指尖工具";
                    shortcut.Save();
                }
                return (string)shortcut.TargetPath;
            }
            finally { Marshal.FinalReleaseComObject(shortcut); }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }

    public bool Enabled => !string.IsNullOrEmpty(directory) && File.Exists(Link) &&
        string.Equals(Shortcut(Link, false), executable, StringComparison.OrdinalIgnoreCase);

    public void Apply(bool enable, Action save)
    {
        if (string.IsNullOrEmpty(directory)) throw new IOException("无法找到当前用户的启动文件夹。");
        if (enable == Enabled) { save(); return; }
        if (enable)
        {
            if (!File.Exists(executable)) throw new IOException("未找到 FigureTools.exe。");
            if (File.Exists(Link) && !string.Equals(Path.GetFileName(Shortcut(Link,false)), "FigureTools.exe", StringComparison.OrdinalIgnoreCase))
                throw new IOException("启动文件夹中已有其他程序使用同名快捷方式。");
            Directory.CreateDirectory(directory);
        }
        byte[]? previous = File.Exists(Link) ? File.ReadAllBytes(Link) : null;
        try
        {
            if (enable)
            {
                Shortcut(Link, true);
                if (!Enabled) throw new IOException("自启动快捷方式校验失败。");
            }
            else File.Delete(Link);
            save();
        }
        catch
        {
            if (previous == null) File.Delete(Link);
            else File.WriteAllBytes(Link, previous);
            throw;
        }
    }
}
