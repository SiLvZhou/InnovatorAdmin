using System;
using System.ComponentModel;

namespace InnovatorAdmin.Dialog
{
  public class SettingsDialog : ConfigDialog<Settings>
  {
    public SettingsDialog()
    {
      DataSource = Settings.Current;
      Message = "配置 Innovator Admin。";
    }

    protected override void OnOk()
    {
      var properties = TypeDescriptor.GetProperties(DataSource);
      if (Filter.Contains(properties[nameof(Settings.BatchSize)]) && DataSource.BatchSize <= 0)
        throw new InvalidOperationException("每批数量必须为正整数。");
      if (Filter.Contains(properties[nameof(Settings.ThreadCount)]) && DataSource.ThreadCount <= 0)
        throw new InvalidOperationException("线程数必须为正整数。");
      if (Filter.Contains(properties[nameof(Settings.DiffToolCommand)])
        && !string.IsNullOrWhiteSpace(DataSource.DiffToolCommand)
        && !Settings.HasToolMacros(DataSource.DiffToolCommand, "base", "compare"))
        throw new InvalidOperationException("比较工具命令需要包含 $(base) 和 $(compare)。");
      if (Filter.Contains(properties[nameof(Settings.MergeToolCommand)])
        && !string.IsNullOrWhiteSpace(DataSource.MergeToolCommand)
        && !Settings.HasToolMacros(DataSource.MergeToolCommand, "base", "local", "remote", "merge"))
        throw new InvalidOperationException("合并工具命令需要包含 $(base)、$(local)、$(remote) 和 $(merge)。");

      DataSource.Save(Filter);
    }
  }
}
