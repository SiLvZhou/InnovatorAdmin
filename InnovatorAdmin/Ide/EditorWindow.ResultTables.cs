using InnovatorAdmin.Dialog;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Xml;

namespace InnovatorAdmin
{
  public partial class EditorWindow
  {
    private bool CanEditResultTable(DataTable table)
    {
      return !_isModal && !_selectResultItems && table.Columns.Contains("id") && table.Columns.Contains(Extensions.AmlTable_TypeName);
    }

    private static ResultGrid GetResultGrid(TabItem page)
    {
      return page?.Content as ResultGrid;
    }

    private void ShowResultTable(TabItem page, DataTable table)
    {
      page.Header = new TextBlock { Text = table.TableName };
      var metadata = _proxy is Editor.ArasEditorProxy arasProxy ? ArasMetadataProvider.Cached(arasProxy.Connection) : null;
      var grid = new ResultGrid(table, metadata, _isModal || _selectResultItems, CanEditResultTable(table));
      grid.ContextMenu = new ContextMenu();
      grid.ContextMenuOpening += (_, e) =>
      {
        var openedWithKeyboard = e.CursorLeft < 0 && e.CursorTop < 0;
        BuildResultMenu(grid, openedWithKeyboard || grid.IsResultRow(Mouse.DirectlyOver as DependencyObject));
      };
      grid.MouseDoubleClick += (_, e) =>
      {
        if (_isModal && e.ChangedButton == MouseButton.Left
          && grid.IsResultRow(e.OriginalSource as DependencyObject)
          && (!_selectResultItems || SelectableResultRows(grid).Any()))
        {
          DialogResult = true;
          e.Handled = true;
        }
      };
      if (_selectResultItems)
        grid.SelectionChanged += (_, _) => UpdateSelectionConfirmation();
      page.Content = grid;
      UpdateSelectionConfirmation();
    }

    private static IEnumerable<DataRow> SelectableResultRows(ResultGrid grid)
    {
      if (grid == null || !grid.Table.Columns.Contains(Extensions.AmlTable_TypeName)
        || !grid.Table.Columns.Contains("id"))
        return Enumerable.Empty<DataRow>();
      return grid.SelectedResultRows()
        .Where(row => row[Extensions.AmlTable_TypeName] is string && row["id"] is string);
    }

    private void UpdateSelectionConfirmation()
    {
      if (_selectResultItems)
        btnOk.IsEnabled = SelectableResultRows(GetResultGrid(tbcOutputView.SelectedItem as TabItem)).Any();
    }

    private void BuildResultMenu(ResultGrid grid, bool includeScripts)
    {
      var items = grid.ContextMenu.Items;
      items.Clear();
      if (includeScripts && _proxy != null && (!grid.SupportsEditing || !grid.IsReadOnly))
      {
        try
        {
          var scripts = _proxy.GetHelper().GetScripts(grid.SelectedResultRows().ToArray(), grid.SelectedPropertyName());
          AddResultScripts(items, scripts, grid);
        }
        catch (Exception ex)
        {
          Utils.HandleError(ex);
        }
      }

      if (items.Count > 0)
        items.Add(new Separator());

      items.Add(ResultMenuItem("列设置…", () => ConfigureResultColumns(grid)));
      var copy = new MenuItem { Header = "复制", IsEnabled = grid.SelectedCells.Count > 0 };
      copy.Items.Add(ResultMenuItem("不含表头", () => grid.CopySelection(false)));
      copy.Items.Add(ResultMenuItem("包含表头", () => grid.CopySelection(true)));
      items.Add(copy);
      items.Add(ResultMenuItem("将表格保存到文件", () =>
      {
        if (!grid.CommitPendingEdits())
          return;
        var dialog = new Microsoft.Win32.SaveFileDialog { Title = "保存表格" };
        if (dialog.ShowDialog(this) == true)
        {
          using var writer = new StreamWriter(dialog.FileName);
          grid.WriteTsv(writer);
        }
      }));

      if (grid.SupportsEditing)
        AddResultEditActions(items, grid);
    }

    private void AddResultEditActions(ItemCollection items, ResultGrid grid)
    {
      items.Add(new Separator());
      var save = ResultMenuItem("保存编辑", () => SaveResultChanges(grid));
      save.IsEnabled = _proxy != null && _currentQuery == null && _finishResultSave == null;
      items.Add(save);

      var export = new MenuItem { Header = "将编辑保存到" };
      export.Items.Add(ResultMenuItem("剪贴板", () =>
      {
        if (grid.CommitPendingEdits())
        {
          var aml = GetTableChangeAml(grid.Table);
          if (!string.IsNullOrEmpty(aml))
            Clipboard.SetText(aml);
        }
      }));
      export.Items.Add(ResultMenuItem("文件…", () =>
      {
        if (!grid.CommitPendingEdits())
          return;
        var dialog = new Microsoft.Win32.SaveFileDialog { Title = "保存表格编辑" };
        if (dialog.ShowDialog(this) == true)
          File.WriteAllText(dialog.FileName, GetTableChangeAml(grid.Table));
      }));
      export.Items.Add(ResultMenuItem("查询编辑器", () =>
      {
        if (!grid.CommitPendingEdits())
          return;
        var window = NewWindow();
        window.Script = GetTableChangeAml(grid.Table);
        window.SoapAction = SoapAction;
        window.Show();
      }));
      items.Add(export);

      var reset = ResultMenuItem("重置更改", ResetResultChanges);
      reset.IsEnabled = _finishResultSave == null;
      items.Add(reset);
    }

    private void ResetResultChanges()
    {
      if (_finishResultSave != null || _outputSet == null)
        return;

      foreach (var page in tbcOutputView.Items.Cast<TabItem>())
        GetResultGrid(page)?.CancelPendingEdits();

      _outputSet.RejectChanges();
    }

    private void SaveResultChanges(ResultGrid grid)
    {
      if (_proxy == null || _currentQuery != null || _finishResultSave != null
        || grid.IsReadOnly || !grid.CommitPendingEdits())
        return;

      foreach (var row in grid.Table.AsEnumerable().Where(row => row.RowState == DataRowState.Added))
        ResultGrid.AssignMissingId(row);
      var aml = GetTableChangeAml(grid.Table);
      if (string.IsNullOrEmpty(aml))
        return;

      grid.SetSaving(true);
      var finished = false;
      void Finish()
      {
        if (finished)
          return;
        finished = true;
        _finishResultSave = null;
        grid.SetSaving(false);
      }

      _finishResultSave = Finish;
      try
      {
        SoapAction = "ApplyAML";
        var request = Submit(aml, OutputType.None, afterResult: result =>
        {
          if (WriteSucceeded(result))
          {
            grid.Table.AcceptChanges();
            lblProgress.Text = "编辑已保存";
          }
          else
          {
            lblProgress.Text = "无法确认编辑已保存，本地更改已保留";
          }
        });
        if (request == null)
          Finish();
        else
          request.Always(Finish);
      }
      catch
      {
        Finish();
        throw;
      }
    }

    private static bool WriteSucceeded(IResultObject result)
    {
      try
      {
        using var reader = result.GetTextSource().CreateReader();
        using var xml = XmlReader.Create(reader, new XmlReaderSettings { ConformanceLevel = ConformanceLevel.Fragment });
        var hasResult = false;
        while (xml.Read())
        {
          if (xml.NodeType != XmlNodeType.Element)
            continue;
          if (xml.LocalName == "Fault" && (xml.Depth == 0
            || xml.NamespaceURI == "http://schemas.xmlsoap.org/soap/envelope/"
            || xml.NamespaceURI == "http://www.w3.org/2003/05/soap-envelope"))
            return false;
          hasResult |= xml.LocalName == "Result" || xml.LocalName == "Item";
        }
        return hasResult;
      }
      catch (XmlException)
      {
        return false;
      }
    }

    private void AddResultScripts(ItemCollection items, IEnumerable<IEditorScript> scripts, ResultGrid grid)
    {
      foreach (var script in scripts)
      {
        if (script.Name.StartsWith("----", StringComparison.Ordinal))
        {
          items.Add(new Separator());
        }
        else if (script.Children.Any())
        {
          var group = new MenuItem { Header = new TextBlock { Text = script.Name } };
          AddResultScripts(group.Items, script.Children, grid);
          items.Add(group);
        }
        else
        {
          var command = new MenuItem { Header = new TextBlock { Text = script.Name } };
          command.Click += async (_, _) =>
          {
            if (grid.SupportsEditing && grid.IsReadOnly)
              return;

            try
            {
              if (!string.IsNullOrEmpty(await script.GetScript()))
                await Execute(script);
            }
            catch (Exception ex)
            {
              Utils.HandleError(ex);
            }
          };
          items.Add(command);
        }
      }
    }

    private static MenuItem ResultMenuItem(string caption, Action action)
    {
      var item = new MenuItem { Header = caption };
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

    private void ConfigureResultColumns(ResultGrid grid)
    {
      var settings = grid.Columns.Select((column, index) =>
        new ColumnSelect.ColumnSetting(index, (string)column.Header, column.SortMemberPath,
          column.Visibility == Visibility.Visible, column.DisplayIndex + 1)).ToList();

      ModalWindow.Show(new ColumnSelect(settings), Handle);

      foreach (var setting in settings.OrderBy(column => column.Order))
      {
        var column = (DataGridBoundColumn)grid.Columns[setting.SourceIndex];
        if (column.SortMemberPath != setting.PropertyName)
          grid.BindColumn(column, setting.PropertyName);
        column.DisplayIndex = setting.Order - 1;
        column.Visibility = setting.Visible ? Visibility.Visible : Visibility.Collapsed;
      }
    }
  }
}
