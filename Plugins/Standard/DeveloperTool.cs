using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace FigureTools;

class DeveloperTool(string id, string name, string hint, params string[] operations) : ITool, ISelectedTextTool, IToolWindowSize
{
    public double Width => 620;
    public double Height => 558;
    public string Name => name;
    internal TextBox? SelectionInput { get; private set; }

    public void SetSelectedText(string text)
    {
        if (SelectionInput == null) return;
        SelectionInput.SelectAll();
        SelectionInput.SelectedText = text;
        SelectionInput.CaretIndex = SelectionInput.Text.Length;
    }
    static readonly UTF8Encoding Utf8 = new(false, true);

    public static IEnumerable<PluginTool> BuiltIns()
    {
        static PluginTool Tool(string id, string name, string icon, string keys, string hint, params string[] actions) =>
            new(id, name, "开发", icon, keys, id == "uuid" ? new UuidTool(id, name, hint, actions) : new DeveloperTool(id, name, hint, actions));
        yield return Tool("json", "JSON 格式化", "{}", "json 压缩 美化 校验", "JSON 文本", "格式化", "压缩");
        yield return Tool("url", "URL 编解码", "%", "url encode decode 百分号", "URL 参数值 · UTF-8", "编码", "解码");
        yield return Tool("base64", "Base64", "64", "base64 b64 编码 解码", "UTF-8 文本或 Base64", "编码", "解码");
        yield return Tool("uuid", "插入 UUID", "#", "uuid guid 随机 生成", "生成数量 · 1 至 1000", "标准格式", "去掉连字符", "大写");
        yield return Tool("hash", "文本摘要", "Σ", "sha256 sha512 md5 hash 哈希", "原文 · UTF-8", "SHA-256", "SHA-512", "MD5");
        yield return Tool("radix", "进制转换", "01", "hex bin dec oct jzzh", "无符号 64 位整数 · 选择输入进制", "十进制", "十六进制", "二进制", "八进制");
    }

    static string Json(string text, bool pretty)
    {
        using var doc = JsonDocument.Parse(text);
        return JsonSerializer.Serialize(doc.RootElement, new JsonSerializerOptions
        {
            WriteIndented = pretty,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
    }

    static string DecodeUrl(string text)
    {
        var bytes = Utf8.GetBytes(text);
        int count = 0;
        for (int i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] != '%') bytes[count++] = bytes[i];
            else
            {
                if (i + 2 >= bytes.Length || !Uri.IsHexDigit((char)bytes[i + 1]) || !Uri.IsHexDigit((char)bytes[i + 2]))
                    throw new FormatException("百分号后需要两位十六进制数字");
                bytes[count++] = (byte)(Uri.FromHex((char)bytes[i + 1]) * 16 + Uri.FromHex((char)bytes[i + 2]));
                i += 2;
            }
        }
        return Utf8.GetString(bytes, 0, count);
    }

    internal string Run(string text, int mode)
    {
        if (text.Length > 500000) throw new FormatException("输入请控制在 50 万字符以内");
        switch (id)
        {
            case "json": return Json(text, mode == 0);
            case "url": return mode == 0 ? Uri.EscapeDataString(text) : DecodeUrl(text);
            case "base64":
                if (mode == 0) return Convert.ToBase64String(Utf8.GetBytes(text));
                try { return Utf8.GetString(Convert.FromBase64String(text)); }
                catch (FormatException) { throw new FormatException("请输入有效的 Base64 文本"); }
            case "uuid":
                if (!int.TryParse(text, out int n) || n < 1 || n > 1000) throw new FormatException("请输入 1 至 1000 之间的整数");
                return string.Join(Environment.NewLine, Enumerable.Range(0, n).Select(_ =>
                {
                    var value = Guid.NewGuid().ToString(mode == 1 ? "N" : "D");
                    return mode == 2 ? value.ToUpperInvariant() : value;
                }));
            case "hash":
                var data = Utf8.GetBytes(text);
                return Convert.ToHexStringLower(mode switch { 0 => SHA256.HashData(data), 1 => SHA512.HashData(data), _ => MD5.HashData(data) });
            case "radix":
                int radix = new[] { 10, 16, 2, 8 }[mode];
                text = text.Trim();
                if (text.StartsWith('-') || text.StartsWith('+')) throw new FormatException("请输入无符号整数");
                ulong value;
                try { value = Convert.ToUInt64(text, radix); }
                catch (Exception e) when (e is FormatException or ArgumentException or OverflowException)
                { throw new FormatException("请检查进制和数字范围，支持无符号 64 位整数"); }
                return string.Join(Environment.NewLine, $"DEC   {value}", $"HEX   {value:X}", $"BIN   {value:B}", $"OCT   {Convert.ToString(unchecked((long)value), 8)}");
            default: throw new InvalidOperationException();
        }
    }

    Action<string>? showFallback;
    public void ShowFallback(string uuid) => showFallback?.Invoke(uuid);

    public FrameworkElement CreateView()
    {
        var panel = new StackPanel();
        TextBox Field(bool readOnly) => new()
        {
            FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"),
            FontSize = 15,
            IsReadOnly = readOnly,
            Height = readOnly ? 158 : id == "uuid" ? 40 : 125,
            AcceptsReturn = readOnly || id != "uuid",
            VerticalContentAlignment = VerticalAlignment.Top,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            TextWrapping = TextWrapping.Wrap,
            IsUndoEnabled = !readOnly
        };
        var input = Field(false);
        if (id != "uuid") SelectionInput = input;
        var output = Field(true);
        var status = new TextBlock { Foreground = Brushes.SlateGray, Margin = new Thickness(0, 8, 0, 0), TextWrapping = TextWrapping.Wrap };
        Button Action(string title, Action fn)
        {
            var button = new Button { Content = title, Margin = new Thickness(0, 0, 6, 0), Padding = new Thickness(10, 6, 10, 6) };
            button.Click += (_, _) => fn();
            return button;
        }
        void Transform(int mode)
        {
            output.Clear();
            status.Foreground = Brushes.Firebrick;
            try
            {
                output.Text = Run(input.Text, mode);
                status.Foreground = Brushes.Teal;
                status.Text = $"{operations[mode]}完成 · {output.Text.Length} 字符";
            }
            catch (JsonException ex) { status.Text = $"JSON 格式错误 · 第 {ex.LineNumber + 1} 行，字节位置 {ex.BytePositionInLine + 1}"; }
            catch (DecoderFallbackException) { status.Text = "解码结果不是有效的 UTF-8 文本"; }
            catch (FormatException ex) { status.Text = ex.Message; }
        }
        void Header(string label, Button button)
        {
            var header = new DockPanel { Margin = new Thickness(0, 0, 0, 7) };
            DockPanel.SetDock(button, Dock.Right);
            header.Children.Add(button);
            header.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            panel.Children.Add(header);
        }
        Header(hint, Action("清空", () => { input.Clear(); input.Focus(); }));
        panel.Children.Add(input);
        var actions = new WrapPanel { Margin = new Thickness(0, 10, 0, 10) };
        for (int i = 0; i < operations.Length; i++)
        {
            int mode = i;
            actions.Children.Add(Action(operations[i], () => Transform(mode)));
        }
        panel.Children.Add(actions);
        var copy = Action("复制结果", () =>
        {
            try { Clipboard.SetText(output.Text); status.Foreground = Brushes.Teal; status.Text = "结果已复制"; }
            catch (System.Runtime.InteropServices.ExternalException) { status.Foreground = Brushes.Firebrick; status.Text = "剪贴板忙，请重试"; }
        });
        copy.IsEnabled = false;
        output.TextChanged += (_, _) => copy.IsEnabled = output.Text.Length > 0;
        Header("结果", copy);
        panel.Children.Add(output);
        panel.Children.Add(status);
        input.TextChanged += (_, _) => { output.Clear(); status.Foreground = Brushes.SlateGray; status.Text = "Ctrl + Enter 运行" + operations[0]; };
        input.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control) { e.Handled = true; Transform(0); }
        };
        input.Loaded += (_, _) => input.Focus();
        if (id == "uuid")
        {
            input.Text = "1";
            Transform(0);
            showFallback = value =>
            {
                input.Text = "1";
                output.Text = value;
                status.Foreground = Brushes.SlateGray;
                status.Text = "未能确认输入位置或发送受阻，请核对后手动复制。";
            };
        }
        return panel;
    }
}



sealed class UuidTool(string id, string name, string hint, string[] operations)
    : DeveloperTool(id, name, hint, operations), IInsertTextTool
{
    public string GenerateText() => Guid.NewGuid().ToString("D");
    public string OptionsLabel => "批量生成与格式…";
    public string WindowTitle => "UUID 生成与格式";
}
