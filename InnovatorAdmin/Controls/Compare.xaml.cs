using InnovatorAdmin.Dialog;
using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace InnovatorAdmin.Controls
{
  public partial class Compare : UserControl, IWizardStep
  {
    private sealed record StatusOption(DiffType? Type, string Label);
    private sealed record DiffRow(InstallItemDiff Diff, string Name, string Status);

    private IWizard _wizard;
    private InstallScript _right;
    private ICollectionView _view;

    public InstallScript BaseInstall { get; set; }

    public Compare()
    {
      InitializeComponent();
      statusBox.ItemsSource = new[] { new StatusOption(null, "全部类型") }
        .Concat(Enum.GetValues<DiffType>().Select(type => new StatusOption(type, StatusLabel(type))));
      statusBox.SelectedIndex = 0;
    }

    public void Configure(IWizard wizard)
    {
      _wizard = wizard;
      wizard.NextEnabled = false;
      wizard.Message = "查看两侧的差异，或选择方向生成补丁。";
      if (_view != null)
      {
        wizard.InstallScript = _right;
        return;
      }

      _right = wizard.InstallScript;
      var rows = InstallItemDiff.GetDiffs(BaseInstall, _right)
        .Select(diff => new DiffRow(diff, DisplayName(diff), StatusLabel(diff.DiffType))).ToArray();
      _view = CollectionViewSource.GetDefaultView(rows);
      _view.Filter = item =>
      {
        var row = (DiffRow)item;
        var selectedStatus = (statusBox.SelectedItem as StatusOption)?.Type;
        return (!selectedStatus.HasValue || row.Diff.DiffType == selectedStatus)
          && row.Name.Contains(filterText.Text, StringComparison.OrdinalIgnoreCase);
      };
      diffGrid.ItemsSource = _view;
    }

    public void GoNext() { }

    private static string StatusLabel(DiffType type) => type switch
    {
      DiffType.LeftOnly => "仅左侧有",
      DiffType.RightOnly => "仅右侧有",
      DiffType.Identical => "相同",
      DiffType.Different => "不同",
      _ => type.ToString()
    };

    private static string DisplayName(InstallItemDiff diff) => diff.Name switch
    {
      var name when name == "Install of " + diff.Reference => "安装 " + diff.Reference,
      var name when name == "Check of Dependency " + diff.Reference => "检查依赖 " + diff.Reference,
      var name => name ?? string.Empty
    };

    private void Filter_Changed(object sender, RoutedEventArgs e) => _view?.Refresh();

    private void Details_Click(object sender, RoutedEventArgs e)
    {
      if (((FrameworkElement)sender).DataContext is DiffRow row)
        ShowDetails(row);
    }

    private void Diff_DoubleClick(object sender, MouseButtonEventArgs e)
    {
      if (e.Handled || e.ChangedButton != MouseButton.Left || e.OriginalSource is not DependencyObject source)
        return;

      if (ItemsControl.ContainerFromElement(diffGrid, source) is DataGridRow { Item: DiffRow row })
      {
        ShowDetails(row);
        e.Handled = true;
      }
    }

    private void Diff_KeyDown(object sender, KeyEventArgs e)
    {
      if (e.Key == Key.Enter && diffGrid.SelectedItem is DiffRow row)
      {
        ShowDetails(row);
        e.Handled = true;
      }
    }

    private void ShowDetails(DiffRow row)
    {
      try
      {
        ModalWindow.Show(new CompareDetails(row.Diff, row.Name), ModalWindow.OwnerHandle(this));
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void Patch_Click(object sender, RoutedEventArgs e)
    {
      try
      {
        var basePackage = sender == leftToRight ? BaseInstall : _right;
        var destination = sender == leftToRight ? _right : BaseInstall;
        InstallScript patch = null;
        ProgressDialog.Display(ModalWindow.OwnerHandle(this), "生成补丁", "正在比较包…", progress =>
        {
          var processor = new DiffProcessor();
          processor.ProgressChanged += (_, update) => progress.SetProgress(update.Progress, update.Message);
          patch = processor.Diff(basePackage, destination);
        });
        _wizard.InstallScript = patch;
        _wizard.GoToStep(new ExportOptions());
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }
  }
}
