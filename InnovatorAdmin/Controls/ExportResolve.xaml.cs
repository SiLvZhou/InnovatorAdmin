using InnovatorAdmin.Dialog;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;

namespace InnovatorAdmin.Controls
{
  public partial class ExportResolve : UserControl, IWizardStep
  {
    private readonly ObservableCollection<ResolveRow> _rows = new ObservableCollection<ResolveRow>();
    private readonly ICollectionView _view;
    private IWizard _wizard;
    private InstallScript _source;

    public ExportResolve()
    {
      InitializeComponent();
      _view = CollectionViewSource.GetDefaultView(_rows);
      _view.Filter = value => ((ResolveRow)value).Name.Contains(filterText.Text, StringComparison.OrdinalIgnoreCase);
      resolveGrid.ItemsSource = _view;
    }

    public void Configure(IWizard wizard)
    {
      _wizard = wizard;
      wizard.NextEnabled = true;
      wizard.Message = "请检查安装脚本，并按需修改。";
      if (!ReferenceEquals(_source, wizard.InstallScript))
      {
        _source = wizard.InstallScript;
        _rows.Clear();
        foreach (var item in _source.Lines ?? Enumerable.Empty<InstallItem>())
          _rows.Add(new ResolveRow(item));
      }
      UpdateNextLabel();
    }

    public void GoNext()
    {
      var wizard = _wizard;
      if (_rows.Any(row => row.HasChanges))
      {
        var draft = ExportDraft.Create(_source);
        var references = _rows.Where(row => row.Type == InstallType.Create
            && row.Item.Reference != null && row.Item.Reference.Type != "Member")
          .Select(row => ExportDraft.CopyReference(row.Item.Reference)).ToArray();
        var progress = new ProgressStep<ExportProcessor>(wizard.ExportProcessor)
        {
          MethodInvoke = processor => processor.Export(draft, processor.NormalizeRequest(references)),
          GoNextAction = () =>
          {
            wizard.InstallScript = draft;
            wizard.GoToStep(new ExportResolve());
          }
        };
        wizard.GoToStep(progress);
      }
      else
      {
        _source.Lines = _rows.Select(row => row.Item).ToList();
        wizard.GoToStep(new ExportOptions());
      }
    }

    private void UpdateNextLabel()
    {
      _wizard.NextLabel = _rows.Any(row => row.HasChanges) ? "重新扫描(&R)" : "下一步(&N)";
    }

    private void Grid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
      if (e.OriginalSource is DependencyObject source
        && ItemsControl.ContainerFromElement(resolveGrid, source) is DataGridRow row && !row.IsSelected)
      {
        resolveGrid.UnselectAll();
        row.IsSelected = true;
      }
    }

    private void Grid_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
      FillMenu(resolveGrid.ContextMenu);
      e.Handled = resolveGrid.ContextMenu.Items.Count == 0;
    }

    private void Actions_Click(object sender, RoutedEventArgs e)
    {
      var menu = new ContextMenu { PlacementTarget = actionsButton, Placement = PlacementMode.Bottom };
      FillMenu(menu);
      if (menu.Items.Count > 0)
        menu.IsOpen = true;
    }

    private void FillMenu(ContextMenu menu)
    {
      menu.Items.Clear();
      var selection = resolveGrid.SelectedItems.Cast<ResolveRow>()
        .OrderBy(row => resolveGrid.Items.IndexOf(row)).ToArray();
      if (selection.Length == 0)
        return;

      var canChange = selection.All(row => row.NeedsReview);
      menu.Items.Add(MenuAction("编辑", () => Edit(selection[0]), selection[0].Item.Script != null));
      menu.Items.Add(MenuAction("包含到包中", () => SetTypes(selection, include: true), canChange));
      menu.Items.Add(MenuAction("移除引用此对象的项", () => Remove(selection, removeParents: true)));
      menu.Items.Add(MenuAction("移除引用", () => Remove(selection, removeParents: false)));
      menu.Items.Add(MenuAction("重置操作", () => SetTypes(selection, include: false), canChange));
    }

    private static MenuItem MenuAction(string label, Action action, bool enabled = true)
    {
      var item = new MenuItem { Header = label, IsEnabled = enabled };
      item.Click += (_, _) =>
      {
        try
        {
          action();
        }
        catch (Exception ex)
        {
          Utils.HandleError(ex);
        }
      };
      return item;
    }

    private void SetTypes(ResolveRow[] rows, bool include)
    {
      foreach (var row in rows)
        row.Type = include ? InstallType.Create : row.Item.Type;
      UpdateNextLabel();
    }

    private void Edit(ResolveRow row)
    {
      using var editor = new EditorWindow { AllowRun = false, Script = Utils.FormatXml(row.Item.Script) };
      editor.SetConnection(_wizard.Connection, _wizard.ConnectionInfo.First().ConnectionName);
      var owner = new FileDialogControlBase.WindowWrapper(ModalWindow.OwnerHandle(this));
      if (editor.ShowDialog(owner) == System.Windows.Forms.DialogResult.OK)
        row.Item.SetScript(editor.Script);
    }

    private void Remove(ResolveRow[] rows, bool removeParents)
    {
      foreach (var row in rows)
      {
        var reference = row.Item.Reference;
        if (reference == null)
          continue;

        if (removeParents)
          _wizard.ExportProcessor.RemoveReferencingItems(_source, reference);
        else
          _wizard.ExportProcessor.RemoveReferences(_source, reference);
      }

      var remaining = _source.Lines.Except(rows.Select(row => row.Item)).ToHashSet();
      foreach (var row in _rows.Where(row => !remaining.Contains(row.Item)).ToArray())
        _rows.Remove(row);
      _source.Lines = _rows.Select(row => row.Item).ToList();
      UpdateNextLabel();
    }

    private void Filter_TextChanged(object sender, TextChangedEventArgs e) => _view?.Refresh();

    private sealed class ResolveRow : INotifyPropertyChanged
    {
      private InstallType _type;
      public InstallItem Item { get; }

      public ResolveRow(InstallItem item)
      {
        Item = item;
        _type = item.Type;
      }

      public string Name => Item.Name switch
      {
        var name when name == "Install of " + Item.Reference => "安装 " + Item.Reference,
        var name when name == "Check of Dependency " + Item.Reference => "检查依赖 " + Item.Reference,
        var name => name ?? string.Empty
      };
      public string Origin => Item.Reference?.Origin?.ToString() ?? string.Empty;
      public bool NeedsReview => Item.Type == InstallType.DependencyCheck || Item.Type == InstallType.Warning;
      public bool HasChanges => _type != Item.Type;
      public string TypeName => Type switch
      {
        InstallType.Create => "安装项",
        InstallType.DependencyCheck => "依赖检查",
        InstallType.Script => "脚本",
        InstallType.Warning => "警告",
        _ => Type.ToString()
      };

      public InstallType Type
      {
        get => _type;
        set
        {
          if (_type == value)
            return;

          _type = value;
          PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TypeName)));
        }
      }

      public event PropertyChangedEventHandler PropertyChanged;
    }
  }
}
