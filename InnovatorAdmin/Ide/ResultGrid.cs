using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace InnovatorAdmin
{
  internal sealed partial class ResultGrid : DataGrid
  {
    internal DataTable Table { get; }
    private readonly DataView _view;
    internal bool SupportsEditing { get; }
    private readonly ArasMetadataProvider _metadata;
    private static readonly Style NumericText = CreateNumericTextStyle();

    internal ResultGrid(DataTable table, ArasMetadataProvider metadata, bool selectRows, bool editable)
    {
      SetResourceReference(StyleProperty, "WorkspaceResultGrid");
      Table = table;
      _view = new DataView(table);
      SupportsEditing = editable;
      _metadata = metadata;
      AutoGenerateColumns = false;
      CanUserReorderColumns = true;
      EnableColumnVirtualization = true;
      SelectionMode = DataGridSelectionMode.Extended;
      SelectionUnit = selectRows ? DataGridSelectionUnit.FullRow : DataGridSelectionUnit.CellOrRowHeader;
      ClipboardCopyMode = DataGridClipboardCopyMode.ExcludeHeader;
      MaxColumnWidth = 520;
      HeadersVisibility = DataGridHeadersVisibility.All;
      System.Windows.Automation.AutomationProperties.SetName(this, "查询结果");

      var columns = table.Columns.Cast<DataColumn>().ToList();
      var hasVisibleColumns = columns.Any(column => column.IsUiVisible());
      var checkBoxDisplay = Application.Current?.TryFindResource("WorkspaceResultCheckBoxDisplay") as Style;
      var checkBoxEditing = Application.Current?.TryFindResource("WorkspaceResultCheckBox") as Style;
      foreach (var column in columns)
      {
        var viewColumn = column.DataType == typeof(bool)
          ? (DataGridBoundColumn)new DataGridCheckBoxColumn
          {
            IsThreeState = column.AllowDBNull,
            ElementStyle = checkBoxDisplay ?? DataGridCheckBoxColumn.DefaultElementStyle,
            EditingElementStyle = checkBoxEditing ?? DataGridCheckBoxColumn.DefaultEditingElementStyle
          }
          : new ResultTextColumn();
        viewColumn.Header = column.Caption;
        viewColumn.Visibility = !hasVisibleColumns || column.IsUiVisible()
          ? Visibility.Visible : Visibility.Collapsed;
        Columns.Add(viewColumn);
        BindColumn(viewColumn, column.ColumnName);
      }

      var displayOrder = columns.OrderBy(column => column.PropMetadata()?.SortOrder ?? column.Ordinal)
        .ThenBy(column => column.Caption).ToList();
      for (var i = 0; i < displayOrder.Count; i++)
        Columns[displayOrder[i].Ordinal].DisplayIndex = i;

      ItemsSource = _view;
      SetSaving(false);
      if (editable)
      {
        InitializingNewItem += (_, e) => AssignMissingId(((DataRowView)e.NewItem).Row);
        CommandBindings.Add(new CommandBinding(ApplicationCommands.Paste, PasteFromClipboard, CanPasteFromClipboard));
      }
    }

    internal void SetSaving(bool saving)
    {
      IsReadOnly = !SupportsEditing || saving;
      CanUserAddRows = !IsReadOnly;
      CanUserDeleteRows = !IsReadOnly;
    }

    internal bool CommitPendingEdits()
    {
      return CommitEdit(DataGridEditingUnit.Cell, true) && CommitEdit(DataGridEditingUnit.Row, true);
    }

    internal void CancelPendingEdits()
    {
      CancelEdit(DataGridEditingUnit.Cell);
      CancelEdit(DataGridEditingUnit.Row);
    }

    internal void BindColumn(DataGridBoundColumn viewColumn, string propertyName)
    {
      viewColumn.SortMemberPath = propertyName;
      var dataColumn = Table.Columns.Contains(propertyName) ? Table.Columns[propertyName] : null;
      viewColumn.CanUserSort = dataColumn != null;
      viewColumn.IsReadOnly = dataColumn == null || dataColumn.ReadOnly;
      if (viewColumn is DataGridTextColumn textColumn)
        textColumn.ElementStyle = dataColumn != null && IsNumeric(dataColumn.DataType)
          ? NumericText : DataGridTextColumn.DefaultElementStyle;

      var cell = new ResultCell(dataColumn, viewColumn is DataGridCheckBoxColumn);
      var binding = CreateBinding(cell);
      viewColumn.Binding = binding;
      var property = dataColumn?.PropMetadata();
      if (_metadata != null && string.Equals(property?.TypeName, "list", StringComparison.OrdinalIgnoreCase))
      {
        _metadata.ListValues(property.DataSource).Done(values =>
        {
          var choices = values.ToList();
          Dispatcher.BeginInvoke(new Action(() =>
          {
            if (viewColumn.Binding != binding)
              return;

            cell.SetChoices(choices);
            if (CurrentItem != null && viewColumn.GetCellContent(CurrentItem) is ComboBox editor)
            {
              var text = editor.Text;
              editor.ItemsSource = cell.Labels;
              editor.Text = text;
            }
            else if (CurrentItem == null || viewColumn.GetCellContent(CurrentItem) is not TextBox)
            {
              viewColumn.Binding = CreateBinding(cell);
            }
          }));
        });
      }
    }

    private Binding CreateBinding(ResultCell cell)
    {
      var binding = new Binding { Converter = cell, Mode = BindingMode.OneWay };
      if (cell.Column == null)
        return binding;

      var property = ((ITypedList)_view).GetItemProperties(null).Find(cell.Column.ColumnName, false);
      binding.Path = new PropertyPath("(0)", property);
      if (SupportsEditing && !cell.Column.ReadOnly)
      {
        binding.Mode = BindingMode.TwoWay;
        binding.UpdateSourceTrigger = UpdateSourceTrigger.LostFocus;
        binding.ValidatesOnExceptions = true;
        binding.ValidationRules.Add(new ResultCellValidation(cell));
      }
      return binding;
    }

    internal bool IsResultRow(DependencyObject source)
    {
      return source != null && ContainerFromElement(this, source) is DataGridRow;
    }

    internal IEnumerable<DataRow> SelectedResultRows()
    {
      var items = SelectionUnit == DataGridSelectionUnit.FullRow
        ? SelectedItems.OfType<DataRowView>()
        : SelectedCells.Select(cell => cell.Item).OfType<DataRowView>().Distinct();
      return items.Select(row => row.Row);
    }

    internal string SelectedPropertyName()
    {
      if (SelectedItems.Count > 0)
        return null;

      var columns = SelectedCells.Select(cell => cell.Column).Distinct().Take(2).ToList();
      return columns.Count == 1 ? columns[0].SortMemberPath : null;
    }

    internal void CopySelection(bool includeHeader)
    {
      if (SelectedCells.Count == 0)
        return;

      var previous = ClipboardCopyMode;
      try
      {
        ClipboardCopyMode = includeHeader ? DataGridClipboardCopyMode.IncludeHeader : DataGridClipboardCopyMode.ExcludeHeader;
        ApplicationCommands.Copy.Execute(null, this);
      }
      finally
      {
        ClipboardCopyMode = previous;
      }
    }

    internal void WriteTsv(TextWriter writer)
    {
      var columns = Columns.ToArray();
      foreach (var column in columns)
      {
        writer.Write(column.Header);
        writer.Write('\t');
      }
      writer.WriteLine();

      foreach (var row in Items.OfType<DataRowView>())
      {
        foreach (var column in columns)
        {
          if (Table.Columns.Contains(column.SortMemberPath))
            writer.Write(row[column.SortMemberPath]);
          writer.Write('\t');
        }
        writer.WriteLine();
      }
    }

    protected override void OnPreviewMouseRightButtonDown(MouseButtonEventArgs e)
    {
      if (e.OriginalSource is DependencyObject source
        && ContainerFromElement(this, source) is DataGridRow row)
      {
        var cell = FindCell(source);
        if (SelectionUnit == DataGridSelectionUnit.FullRow || cell == null)
        {
          if (!row.IsSelected)
          {
            UnselectAllCells();
            row.IsSelected = true;
          }
        }
        else if (!cell.IsSelected)
        {
          UnselectAllCells();
          CurrentCell = new DataGridCellInfo(row.Item, cell.Column);
          SelectedCells.Add(CurrentCell);
        }
      }

      base.OnPreviewMouseRightButtonDown(e);
    }

    private static DataGridCell FindCell(DependencyObject source)
    {
      for (var current = source; current is Visual; current = VisualTreeHelper.GetParent(current))
      {
        if (current is DataGridCell cell)
          return cell;
        if (current is DataGridRow)
          break;
      }
      return null;
    }

    private static Style CreateNumericTextStyle()
    {
      var style = new Style(typeof(TextBlock), DataGridTextColumn.DefaultElementStyle);
      style.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, TextAlignment.Right));
      return style;
    }

    private static bool IsNumeric(Type type)
    {
      return Type.GetTypeCode(type) >= TypeCode.SByte && Type.GetTypeCode(type) <= TypeCode.Decimal;
    }
  }
}
