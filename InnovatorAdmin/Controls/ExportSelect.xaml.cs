using Innovator.Client;
using InnovatorAdmin.Dialog;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using WpfDataGrid = System.Windows.Controls.DataGrid;

namespace InnovatorAdmin.Controls
{
  public partial class ExportSelect : UserControl, IWizardStep
  {
    private readonly ObservableCollection<ItemReference> _available = new ObservableCollection<ItemReference>();
    private readonly ObservableCollection<ItemReference> _selected = new ObservableCollection<ItemReference>();
    private readonly ListCollectionView _availableView;
    private InstallScript _existingScript;
    private List<ItemReference> _itemTypes;
    private string _searchType;
    private string _lastQuery;
    private IWizard _wizard;
    private IAsyncConnection _connection;

    public ExportSelect()
    {
      InitializeComponent();
      _availableView = (ListCollectionView)CollectionViewSource.GetDefaultView(_available);
      availableGrid.ItemsSource = _availableView;
      selectedGrid.ItemsSource = _selected;
      _selected.CollectionChanged += (_, _) => UpdateSelection();
    }

    public void Configure(IWizard wizard)
    {
      _wizard = wizard;
      if (!ReferenceEquals(_connection, wizard.Connection))
        _itemTypes = null;
      _connection = wizard.Connection;
      wizard.NextLabel = "导出(&E)";
      wizard.Message = "请选择要包含在包中的项。";
      UpdateSelection();
    }

    private void UpdateSelection()
    {
      if (_wizard != null)
        _wizard.NextEnabled = _selected.Count > 0;
      checkDependencies.Visibility = _selected.Count > 100 ? Visibility.Visible : Visibility.Collapsed;
    }

    public void GoNext()
    {
      if (_selected.Count == 0)
      {
        MessageDialog.Show(resources.Messages.SelectItemsExport, owner: ModalWindow.OwnerHandle(this));
        return;
      }

      var wizard = _wizard;
      var connection = wizard.ConnectionInfo.First();
      var draft = ExportDraft.Create(_existingScript);
      draft.ExportUri = new Uri(connection.Url);
      draft.ExportDb = connection.Database;
      var references = _selected.Select(ExportDraft.CopyReference).ToArray();
      var includeDependencies = checkDependencies.IsChecked == true;
      var progress = new ProgressStep<ExportProcessor>(wizard.ExportProcessor)
      {
        MethodInvoke = processor => processor.Export(draft, references, includeDependencies),
        GoNextAction = () =>
        {
          wizard.InstallScript = draft;
          wizard.GoToStep(new ExportResolve());
        }
      };
      wizard.GoToStep(progress);
    }

    private List<ItemReference> ItemTypes()
    {
      return _itemTypes ??= _connection.Apply("<Item type='ItemType' action='get' select='id' />").Items()
        .Select(item => ItemReference.FromFullItem(item, true)).ToList();
    }

    private void FindType_Click(object sender, RoutedEventArgs e)
    {
      Run(() =>
      {
        var type = FilterSelect.Show(ItemTypes(), resources.Messages.ItemTypeSelect,
          ModalWindow.OwnerHandle(this), item => item.KeyedName);
        if (type == null)
          return;

        ResetSearch();
        ReadTypeResults(type.KeyedName, string.Empty);
        findText.Focus();
      });
    }

    private void ReadTypeResults(string type, string term)
    {
      const int limit = 1000;
      var items = (term.Length == 0
          ? _connection.Apply("<Item type='@0' action='get' maxRecords='1000' orderBy='keyed_name' select='id,source_id,related_id' />", type)
          : _connection.Apply(@"<Item type='@0' action='get' maxRecords='1000' orderBy='keyed_name' select='id,source_id,related_id'>
                                <keyed_name condition='like'>@1</keyed_name></Item>", type, "*" + term + "*"))
        .Items().ToArray();

      var limited = items.Length >= limit;
      if (limited)
        _searchType = type;
      _lastQuery = limited ? null : term;
      searchNotice.Text = limited ? "结果过多，请缩小搜索范围，然后点击“查找”。" : string.Empty;
      searchNotice.Visibility = limited ? Visibility.Visible : Visibility.Collapsed;
      ReplaceAvailable(limited ? Array.Empty<ItemReference>() : items.Select(item => ItemReference.FromFullItem(item, true)));
    }

    private void ResetSearch()
    {
      _searchType = null;
      _lastQuery = null;
      searchNotice.Text = string.Empty;
      searchNotice.Visibility = Visibility.Collapsed;
      findText.Clear();
    }

    private void ReplaceAvailable(IEnumerable<ItemReference> items)
    {
      var references = items.Where(item => item != null && !_selected.Contains(item)).Distinct().ToArray();
      _available.Clear();
      foreach (var item in references)
        _available.Add(item);
      RefreshFind();
    }

    private void RefreshFind()
    {
      var text = findText.Text;
      using (_availableView.DeferRefresh())
      {
        _availableView.Filter = text.Length == 0 ? null :
          item => DisplayName((ItemReference)item).Contains(text, StringComparison.OrdinalIgnoreCase);
        _availableView.CustomSort = text.Length == 0 ? null : Comparer<ItemReference>.Create((left, right) =>
        {
          var leftName = DisplayName(left);
          var rightName = DisplayName(right);
          var prefix = rightName.StartsWith(text, StringComparison.OrdinalIgnoreCase)
            .CompareTo(leftName.StartsWith(text, StringComparison.OrdinalIgnoreCase));
          return prefix == 0 ? StringComparer.CurrentCultureIgnoreCase.Compare(leftName, rightName) : prefix;
        });
      }
    }

    private static string DisplayName(ItemReference item)
    {
      return string.IsNullOrEmpty(item.KeyedName) ? item.Unique ?? string.Empty : item.KeyedName;
    }

    private void Find()
    {
      if (_searchType != null
        && (_lastQuery == null || !findText.Text.StartsWith(_lastQuery, StringComparison.OrdinalIgnoreCase)))
      {
        ReadTypeResults(_searchType, findText.Text);
      }
      else
      {
        RefreshFind();
      }
    }

    private void DatabasePackage_Click(object sender, RoutedEventArgs e)
    {
      Run(() =>
      {
        var packages = _connection.Apply("<Item type='PackageDefinition' action='get' select='id' />").Items()
          .Select(item => ItemReference.FromFullItem(item, true)).ToArray();
        var package = FilterSelect.Show(packages, resources.Messages.PackageSelect,
          ModalWindow.OwnerHandle(this), item => item.KeyedName);
        if (package == null)
          return;

        var results = _connection.Apply(@"<Item type='PackageElement' action='get' select='element_id,element_type,name' orderBy='element_type,name,element_id'>
                               <source_id condition='in'>(select id from innovator.PACKAGEGROUP where SOURCE_ID = @0)</source_id>
                             </Item>", package.Unique).Items();
        ResetSearch();
        ReplaceAvailable(Array.Empty<ItemReference>());
        AddSelected(results.Select(item => new ItemReference(
          item.Property("element_type").AsString(""), item.Property("element_id").AsString(""))
        {
          KeyedName = item.Property("name").AsString("")
        }));
        _existingScript ??= new InstallScript();
        _existingScript.Title = package.KeyedName;
      });
    }

    private void PackageFile_Click(object sender, RoutedEventArgs e)
    {
      Run(() =>
      {
        var dialog = new OpenFileDialog
        {
          Title = "打开 Innovator 包",
          Filter = "Innovator 包（.innpkg）|*.innpkg|清单文件（.mf）|*.mf"
        };
        var owner = Window.GetWindow(this);
        if ((owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner)) == true)
          LoadPackage(dialog.FileName);
      });
    }

    private void LoadPackage(string path)
    {
      switch (Path.GetExtension(path).ToLowerInvariant())
      {
        case ".innpkg":
          using (var package = Package.Create(path).Single())
          {
            var script = package.Read();
            AddSelected(script.Lines.Where(item => item.Type == InstallType.Create).Select(item => item.Reference));
            ResetSearch();
            ReplaceAvailable(Array.Empty<ItemReference>());
            _existingScript = script;
          }
          break;
        case ".mf":
          var document = new ManifestFolder(path).Read(out var title);
          AddSelected(ItemReference.FromFullItems(document.DocumentElement, true));
          _existingScript ??= new InstallScript();
          _existingScript.Title = title;
          break;
        default:
          throw new InvalidDataException("请选择 .innpkg 安装包或 .mf 清单文件。");
      }
    }

    private void RecentlyModified_Click(object sender, RoutedEventArgs e)
    {
      Run(() =>
      {
        var dialog = new RecentlyModifiedSearch(_connection, ItemTypes());
        if (ModalWindow.Show(dialog, ModalWindow.OwnerHandle(this)) != true)
          return;

        ResetSearch();
        ReplaceAvailable(dialog.Results);
        findText.Focus();
      });
    }

    private void AdvancedSearch_Click(object sender, RoutedEventArgs e)
    {
      Run(() =>
      {
        var owner = ModalWindow.OwnerHandle(this);
        AddSelected(EditorWindow.GetItems(dialog => dialog.SetConnection(_connection,
          _wizard.ConnectionInfo.First().ConnectionName), owner));
      });
    }


    private void AddSelected(IEnumerable<ItemReference> items)
    {
      foreach (var item in items.ToArray())
      {
        if (item != null && !_selected.Contains(item))
          _selected.Add(item);
        if (item != null)
          _available.Remove(item);
      }
    }

    private void RemoveSelected(IEnumerable<ItemReference> items)
    {
      foreach (var item in items.ToArray())
      {
        _selected.Remove(item);
        if (!_available.Contains(item))
          _available.Add(item);
      }
    }

    private void Add_Click(object sender, RoutedEventArgs e) => AddSelected(availableGrid.SelectedItems.Cast<ItemReference>());
    private void AddAll_Click(object sender, RoutedEventArgs e) => AddSelected(availableGrid.Items.Cast<ItemReference>());
    private void Remove_Click(object sender, RoutedEventArgs e) => RemoveSelected(selectedGrid.SelectedItems.Cast<ItemReference>());
    private void RemoveAll_Click(object sender, RoutedEventArgs e) => RemoveSelected(_selected);

    private void Find_Click(object sender, RoutedEventArgs e) => Run(Find);

    private void Find_TextChanged(object sender, TextChangedEventArgs e)
    {
      if (_availableView == null)
        return;

      Run(_lastQuery == null ? RefreshFind : Find);
    }

    private void Find_PreviewKeyDown(object sender, KeyEventArgs e)
    {
      if (e.Key == Key.Enter)
      {
        Run(() =>
        {
          var first = availableGrid.Items.Count > 0 ? availableGrid.Items[0] as ItemReference : null;
          Find();
          if (first != null && availableGrid.Items.Count > 0 && ReferenceEquals(first, availableGrid.Items[0]))
            AddSelected(new[] { first });
        });
        e.Handled = true;
      }
      else if (e.Key == Key.Down && availableGrid.Items.Count > 0)
      {
        availableGrid.SelectedIndex = 0;
        availableGrid.ScrollIntoView(availableGrid.SelectedItem);
        availableGrid.Focus();
        e.Handled = true;
      }
    }

    private void Available_DoubleClick(object sender, MouseButtonEventArgs e)
    {
      if (e.ChangedButton == MouseButton.Left && RowAt(availableGrid, e.OriginalSource) != null)
        AddSelected(availableGrid.SelectedItems.Cast<ItemReference>());
    }

    private void Selected_DoubleClick(object sender, MouseButtonEventArgs e)
    {
      if (e.ChangedButton == MouseButton.Left && RowAt(selectedGrid, e.OriginalSource) != null)
        RemoveSelected(selectedGrid.SelectedItems.Cast<ItemReference>());
    }

    private void Available_PreviewKeyDown(object sender, KeyEventArgs e)
    {
      if (e.Key != Key.Enter)
        return;

      AddSelected(availableGrid.SelectedItems.Cast<ItemReference>());
      findText.Focus();
      e.Handled = true;
    }

    private void Selected_PreviewKeyDown(object sender, KeyEventArgs e)
    {
      if (e.Key != Key.Enter && e.Key != Key.Delete)
        return;

      RemoveSelected(selectedGrid.SelectedItems.Cast<ItemReference>());
      e.Handled = true;
    }

    private static DataGridRow RowAt(WpfDataGrid grid, object source)
    {
      return source is DependencyObject visual ? ItemsControl.ContainerFromElement(grid, visual) as DataGridRow : null;
    }

    private void Grid_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
      var grid = (WpfDataGrid)sender;
      var row = RowAt(grid, e.OriginalSource);
      if (row != null && !row.IsSelected)
      {
        grid.UnselectAll();
        row.IsSelected = true;
      }
    }

    private void Grid_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
      var grid = (WpfDataGrid)sender;
      var selected = grid.SelectedItems.Cast<ItemReference>().ToArray();
      if (selected.Length == 0)
      {
        e.Handled = true;
        return;
      }

      Run(() => FillMenu(grid.ContextMenu, selected, grid == selectedGrid));
      e.Handled = grid.ContextMenu.Items.Count == 0;
    }

    private void Options_Click(object sender, RoutedEventArgs e)
    {
      var selected = selectedGrid.SelectedItems.Cast<ItemReference>().ToArray();
      if (selected.Length == 0)
        return;

      Run(() =>
      {
        var menu = new ContextMenu { PlacementTarget = advancedButton, Placement = PlacementMode.Bottom };
        FillMenu(menu, selected, includeOptions: true);
        menu.IsOpen = true;
      });
    }

    private void FillMenu(ContextMenu menu, ItemReference[] selected, bool includeOptions)
    {
      menu.Items.Clear();
      if (includeOptions)
      {
        var levels = new MenuItem { Header = "层级" };
        foreach (var level in Enumerable.Range(0, 9))
        {
          var item = new MenuItem
          {
            Header = level.ToString(),
            IsCheckable = true,
            IsChecked = selected.All(reference => (reference.Levels < 0 ? 1 : reference.Levels) == level)
          };
          item.Click += (_, _) =>
          {
            foreach (var reference in selected)
              reference.Levels = level;
          };
          levels.Items.Add(item);
        }

        menu.Items.Add(levels);
        AddSystemProperty(menu, selected, "包含历史数据", SystemPropertyGroup.History);
        AddSystemProperty(menu, selected, "包含权限数据", SystemPropertyGroup.Permission);
        AddSystemProperty(menu, selected, "包含状态数据", SystemPropertyGroup.State);
        AddSystemProperty(menu, selected, "包含版本数据", SystemPropertyGroup.Versioning);
      }

      var generator = new Editor.ScriptMenuGenerator { Conn = _connection, ConnData = _wizard.ConnectionInfo.FirstOrDefault() };
      generator.SetItems(selected);
      var scripts = generator.GetScripts().ToArray();
      if (includeOptions && scripts.Length > 0)
        menu.Items.Add(new Separator());
      AddScriptMenuItems(menu.Items, scripts);
    }

    private static void AddSystemProperty(ContextMenu menu, ItemReference[] selected, string caption, SystemPropertyGroup property)
    {
      var item = new MenuItem
      {
        Header = caption,
        IsCheckable = true,
        IsChecked = selected.All(reference => (reference.SystemProps & property) == property)
      };
      item.Click += (_, _) =>
      {
        foreach (var reference in selected)
          reference.SystemProps = item.IsChecked ? reference.SystemProps | property : reference.SystemProps & ~property;
      };
      menu.Items.Add(item);
    }

    private void AddScriptMenuItems(ItemCollection items, IEnumerable<IEditorScript> scripts)
    {
      foreach (var script in scripts)
      {
        if (script.Name.StartsWith("----", StringComparison.Ordinal))
        {
          items.Add(new Separator());
          continue;
        }

        var item = new MenuItem { Header = new TextBlock { Text = script.Name } };
        var children = script.Children.ToArray();
        if (children.Length > 0)
          AddScriptMenuItems(item.Items, children);
        else
          item.Click += async (_, _) =>
          {
            try
            {
              if (string.IsNullOrEmpty(await script.GetScript()))
                return;

              var studio = new EditorWindow();
              try
              {
                studio.SetConnection(_connection, _wizard.ConnectionInfo.First().ConnectionName);
                studio.Show();
              }
              catch
              {
                studio.Close();
                throw;
              }
              await studio.Execute(script);
            }
            catch (Exception ex)
            {
              Utils.HandleError(ex);
            }
          };
        items.Add(item);
      }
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
