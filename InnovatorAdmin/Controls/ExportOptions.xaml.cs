using InnovatorAdmin.Dialog;
using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace InnovatorAdmin.Controls
{
  public partial class ExportOptions : UserControl, IWizardStep
  {
    private IWizard _wizard;
    private InstallScript _script;

    public ExportOptions()
    {
      InitializeComponent();
    }

    public void Configure(IWizard wizard)
    {
      _wizard = wizard;
      wizard.Message = "填写包信息，然后选择导出方式。";
      wizard.NextEnabled = false;
      if (_script != null)
      {
        wizard.InstallScript = _script;
        return;
      }

      _script = wizard.InstallScript;
      packageName.Text = _script.Title ?? string.Empty;
      packageAuthor.Text = _script.Creator ?? wizard.ConnectionInfo?.FirstOrDefault()?.UserName ?? string.Empty;
      packageWebsite.Text = _script.Website?.ToString() ?? string.Empty;
      packageDescription.Text = _script.Description ?? string.Empty;
    }

    private bool FlushMetadata()
    {
      if (string.IsNullOrWhiteSpace(packageName.Text))
      {
        MessageDialog.Show("请填写包名称。", "包校验", owner: ModalWindow.OwnerHandle(this));
        packageName.Focus();
        return false;
      }

      _script.Title = packageName.Text;
      _script.Creator = packageAuthor.Text;
      _script.Website = Uri.TryCreate(packageWebsite.Text, UriKind.Absolute, out var website) ? website : null;
      _script.Description = packageDescription.Text;
      return true;
    }

    public void GoNext() => throw new NotSupportedException("无法手动进入下一步。");

    private void PackageFile_Click(object sender, RoutedEventArgs e)
    {
      Run(() =>
      {
        if (!FlushMetadata())
          return;

        var dialog = new SaveFileDialog
        {
          Title = "保存 Innovator 包",
          FileName = _script.Title + ".innpkg",
          Filter = "Innovator 包（单文件）|*.innpkg|Innovator 包（开发用多文件）|*.innpkg|清单文件（向后兼容）|*.mf"
        };
        dialog.FileOk += (_, args) =>
        {
          var extension = dialog.FilterIndex == 3 ? ".mf" : ".innpkg";
          if (string.Equals(Path.GetExtension(dialog.FileName), extension, StringComparison.OrdinalIgnoreCase))
            return;

          args.Cancel = true;
          MessageDialog.Show($"此格式需要使用 {extension} 扩展名。", "包校验", owner: ModalWindow.OwnerHandle(this));
        };
        var owner = Window.GetWindow(this);
        if ((owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) == true)
        {
          var path = dialog.FileName;
          var format = dialog.FilterIndex;
          SaveWithProgress(() => WritePackage(path, format, _script));
        }
      });
    }

    private static void WritePackage(string path, int format, InstallScript script)
    {
      if (format == 3)
      {
        new ManifestFolder(path).Write(script);
        return;
      }

      var now = DateTime.Now;
      script.Created ??= now;
      script.Modified = now;
      using IPackage package = format == 2 ? new DirectoryPackage(path) : new ZipPackage(path);
      package.Write(script);
    }

    private void DatabasePackage_Click(object sender, RoutedEventArgs e)
    {
      Run(() =>
      {
        if (FlushMetadata())
        {
          var connection = _wizard.Connection;
          SaveWithProgress(() => new DatabasePackage(connection).Write(_script));
        }
      });
    }

    private void SaveWithProgress(Action save)
    {
      ProgressDialog.Display(ModalWindow.OwnerHandle(this), "保存包", "正在保存…", _ => save());
    }

    private void Install_Click(object sender, RoutedEventArgs e)
    {
      Run(() =>
      {
        if (!FlushMetadata())
          return;

        var wizard = _wizard;
        var step = new ConnectionSelection
        {
          MultiSelect = true,
          NextLabel = "安装(&I)",
          GoNextAction = () =>
          {
            wizard.InstallScript = _script;
            wizard.GoToStep(new InstallProgress());
          }
        };
        wizard.GoToStep(step);
      });
    }

    private void Compare_Click(object sender, RoutedEventArgs e)
    {
      Run(() =>
      {
        if (!FlushMetadata())
          return;

        var wizard = _wizard;
        var baseline = _script;
        var references = baseline.Lines.Where(item => item.Reference != null && item.Type == InstallType.Create)
          .Select(item => ExportDraft.CopyReference(item.Reference)).ToArray();
        var step = new ConnectionSelection { MultiSelect = false, NextLabel = "导出比较结果(&E)" };
        step.GoNextAction = () =>
        {
          var connection = wizard.ConnectionInfo.First();
          var draft = ExportDraft.Create();
          draft.ExportUri = new Uri(connection.Url);
          draft.ExportDb = connection.Database;
          wizard.GoToStep(new ProgressStep<ExportProcessor>(wizard.ExportProcessor)
          {
            MethodInvoke = processor => processor.Export(draft, references),
            GoNextAction = () =>
            {
              wizard.InstallScript = draft;
              wizard.GoToStep(new Compare { BaseInstall = baseline });
            }
          });
        };
        wizard.GoToStep(step);
      });
    }

    private static void Run(Action action)
    {
      try
      {
        action();
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }
  }
}
