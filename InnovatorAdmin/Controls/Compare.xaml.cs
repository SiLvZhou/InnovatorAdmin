using InnovatorAdmin.Dialog;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace InnovatorAdmin.Controls
{
  public partial class Compare : UserControl, IWizardStep
  {
    private sealed record StatusOption(DiffType? Type, string Label, int Count)
    {
      public string AccessibleName => $"{Label}，{Count:N0} 项";
    }
    private sealed record DiffRow(InstallItemDiff Diff, string Name, string Status);

    private IWizard _wizard;
    private InstallScript _right;
    private ListCollectionView _view;
    private int _totalCount;

    public InstallScript BaseInstall { get; set; }

    public Compare()
    {
      InitializeComponent();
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
      _totalCount = rows.Length;
      var counts = rows.GroupBy(row => row.Diff.DiffType).ToDictionary(group => group.Key, group => group.Count());
      var kinds = new[] { DiffType.Different, DiffType.LeftOnly, DiffType.RightOnly, DiffType.Identical };
      categoryList.ItemsSource = new[] { new StatusOption(null, "全部", _totalCount) }
        .Concat(kinds.Select(type => new StatusOption(type, StatusLabel(type), counts.TryGetValue(type, out var count) ? count : 0))).ToArray();
      categoryList.SelectedIndex = 0;
      _view = new ListCollectionView(rows);
      diffGrid.ItemsSource = _view;
      RefreshFilter();
    }

    public void GoNext() { }

    private static string StatusLabel(DiffType type) => type switch
    {
      DiffType.LeftOnly => "仅左侧有",
      DiffType.RightOnly => "仅右侧有",
      DiffType.Identical => "相同",
      DiffType.Different => "内容不同",
      _ => type.ToString()
    };

    private static string DisplayName(InstallItemDiff diff) => diff.Name switch
    {
      var name when name == "Install of " + diff.Reference => "安装 " + diff.Reference,
      var name when name == "Check of Dependency " + diff.Reference => "检查依赖 " + diff.Reference,
      var name => name ?? string.Empty
    };

    private void Filter_Changed(object sender, RoutedEventArgs e)
    {
      if (sender == categoryList && categoryList.SelectedIndex < 0 && categoryList.HasItems)
      {
        categoryList.SelectedIndex = 0;
        return;
      }

      RefreshFilter();
    }

    private void RefreshFilter()
    {
      if (_view == null)
        return;

      var search = filterText.Text.Trim();
      var status = (categoryList.SelectedItem as StatusOption)?.Type;
      _view.Filter = item => item is DiffRow row && (!status.HasValue || row.Diff.DiffType == status)
        && row.Name.Contains(search, StringComparison.OrdinalIgnoreCase);
      filteredCount.Text = $"显示 {_view.Count:N0} / {_totalCount:N0} 项";
      clearFilters.IsEnabled = categoryList.SelectedIndex > 0 || filterText.Text.Length > 0;
      emptyMessage.Text = _totalCount == 0 ? "两个包里都没有可比较的项。" : "没有符合筛选条件的项。";
      emptyMessage.Visibility = _view.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ClearFilters_Click(object sender, RoutedEventArgs e)
    {
      categoryList.SelectedIndex = 0;
      filterText.Clear();
      filterText.Focus();
    }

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
