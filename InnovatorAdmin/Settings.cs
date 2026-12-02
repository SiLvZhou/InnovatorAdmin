using ICSharpCode.AvalonEdit.Document;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace InnovatorAdmin
{
  public class Settings
  {
    [DisplayName("批量执行：每批数量")]
    public int BatchSize { get; set; }
    [DisplayName("批量执行：线程数")]
    public int ThreadCount { get; set; }
    [DisplayName("比较工具"), ParamControl(typeof(Editor.FilePathControl), "Base|Compare")]
    public string DiffToolCommand { get; set; }
    [DisplayName("合并工具"), ParamControl(typeof(Editor.FilePathControl), "Base|Local|Remote|Merge")]
    public string MergeToolCommand { get; set; }

    public string PromptMergeTool() => PromptMergeTool(IntPtr.Zero);

    internal string PromptMergeTool(IntPtr owner)
    {
      while (!HasToolMacros(MergeToolCommand, "base", "local", "remote", "merge"))
      {
        var dialog = new Dialog.SettingsDialog
        {
          DataSource = this,
          Message = string.IsNullOrWhiteSpace(MergeToolCommand)
            ? "请输入合并工具命令，并用 $(base)、$(local)、$(remote) 和 $(merge) 指定文件路径。"
            : "请在合并工具命令中补齐 $(base)、$(local)、$(remote) 和 $(merge)。"
        };
        dialog.Filter.Add(s => s.MergeToolCommand);
        if (dialog.ShowDialog(owner) != true)
          return null;
      }
      return this.MergeToolCommand;
    }

    public Task PerformDiff(string baseName, ITextSource baseSource
      , string compareName, ITextSource compareSource)
    {
      return PerformDiff(baseName, s => WriteTextSource(s, baseSource)
        , compareName, s => WriteTextSource(s, compareSource));
    }
    public Task PerformDiff(string baseName, Func<Stream, Task> baseWriter
      , string compareName, Func<Stream, Task> compareWriter)
    {
      return PerformDiff(baseName, baseWriter, compareName, compareWriter, IntPtr.Zero);
    }

    internal async Task PerformDiff(string baseName, Func<Stream, Task> baseWriter
      , string compareName, Func<Stream, Task> compareWriter, IntPtr owner)
    {
      while (!HasToolMacros(DiffToolCommand, "base", "compare"))
      {
        var dialog = new Dialog.SettingsDialog
        {
          DataSource = this,
          Message = string.IsNullOrWhiteSpace(DiffToolCommand)
            ? "请输入比较工具命令，并用 $(base) 和 $(compare) 指定文件路径。"
            : "请在比较工具命令中补齐 $(base) 和 $(compare)。"
        };
        dialog.Filter.Add(s => s.DiffToolCommand);
        if (dialog.ShowDialog(owner) != true)
          return;
      }

      var basePath = WriteTempFile(baseName, baseWriter);
      var comparePath = WriteTempFile(compareName, compareWriter);

      var cmd = GetFilePathAndArguments(this.DiffToolCommand
        .Replace("$(base)", "\"" + (await basePath) + "\"", StringComparison.OrdinalIgnoreCase)
        .Replace("$(compare)", "\"" + (await comparePath) + "\"", StringComparison.OrdinalIgnoreCase));
      using var process = Process.Start(cmd.Item1, cmd.Item2);
    }

    internal void RunMergeTool(string command, MergeFilePaths paths)
    {
      var expanded = command
        .Replace("$(base)", QuotePath(paths.Base), StringComparison.OrdinalIgnoreCase)
        .Replace("$(local)", QuotePath(paths.Local), StringComparison.OrdinalIgnoreCase)
        .Replace("$(remote)", QuotePath(paths.Remote), StringComparison.OrdinalIgnoreCase)
        .Replace("$(merge)", QuotePath(paths.Merged), StringComparison.OrdinalIgnoreCase);
      var arguments = GetFilePathAndArguments(expanded);
      using var process = Process.Start(arguments.Item1, arguments.Item2)
        ?? throw new InvalidOperationException("无法启动合并工具。");
      process.WaitForExit();
    }

    private static string QuotePath(string path) => "\"" + path + "\"";

    internal static bool HasToolMacros(string command, params string[] names) =>
      !string.IsNullOrWhiteSpace(command)
      && names.All(name => command.Contains("$(" + name + ")", StringComparison.OrdinalIgnoreCase));

    internal static Tuple<string, string> GetFilePathAndArguments(string path)
    {
      path = path.Trim();
      if (path.StartsWith("\""))
      {
        var idx = path.IndexOf('"', 1);
        if (idx < 1)
          return Tuple.Create(path, string.Empty);
        else
          return Tuple.Create(path.Substring(1, idx - 1), path.Substring(idx + 1).Trim());
      }
      else
      {
        var idx = path.IndexOf(' ');
        while (idx >= 0 && !File.Exists(path.Substring(0, idx)))
          idx = path.IndexOf(' ', idx + 1);

        if (idx < 1)
          return Tuple.Create(path, string.Empty);
        else
          return Tuple.Create(path.Substring(0, idx), path.Substring(idx + 1).Trim());
      }
    }

    private async Task<string> WriteTempFile(string name, Func<Stream, Task> writer)
    {
      var path = Path.Combine(Path.GetTempPath(),
        SnippetManager.CleanFileName(name) + "-" + Path.GetFileNameWithoutExtension(Path.GetRandomFileName()) + ".txt");
      using (var stream = new FileStream(path, FileMode.Create, FileAccess.Write))
      {
        await writer.Invoke(stream);
      }
      return path;
    }

    private async Task WriteTextSource(Stream stream, ITextSource data)
    {
      using (var writer = new StreamWriter(stream))
      using (var reader = data.CreateReader())
      {
        await reader.CopyToAsync(writer);
      }
    }

    public void Save() => Save(null);

    internal void Save(IPropertyFilter filter)
    {
      var properties = TypeDescriptor.GetProperties(this);
      bool Includes(string name) => filter == null || filter.Contains(properties[name]);
      var stored = Properties.Settings.Default;
      var previous = (stored.DiffToolCommand, stored.MergeToolCommand, stored.BatchCount, stored.ThreadCount);
      try
      {
        if (Includes(nameof(DiffToolCommand))) stored.DiffToolCommand = DiffToolCommand;
        if (Includes(nameof(MergeToolCommand))) stored.MergeToolCommand = MergeToolCommand;
        if (Includes(nameof(BatchSize))) stored.BatchCount = BatchSize;
        if (Includes(nameof(ThreadCount))) stored.ThreadCount = ThreadCount;
        stored.Save();
      }
      catch
      {
        (stored.DiffToolCommand, stored.MergeToolCommand, stored.BatchCount, stored.ThreadCount) = previous;
        throw;
      }
    }

    public static Settings Current
    {
      get
      {
        return new Settings()
        {
          BatchSize = Properties.Settings.Default.BatchCount,
          ThreadCount = Properties.Settings.Default.ThreadCount,
          DiffToolCommand = Properties.Settings.Default.DiffToolCommand,
          MergeToolCommand = Properties.Settings.Default.MergeToolCommand
        };
      }
    }
  }
}
