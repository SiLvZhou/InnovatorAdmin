using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace InnovatorAdmin
{
  internal sealed partial class ResultGrid
  {
    private sealed class ResultTextColumn : DataGridTextColumn
    {
      protected override FrameworkElement GenerateEditingElement(DataGridCell cell, object dataItem)
      {
        var value = (ResultCell)((Binding)Binding).Converter;
        if (value.Column.DataType == typeof(DateTime))
        {
          var picker = new DatePicker();
          BindingOperations.SetBinding(picker, DatePicker.SelectedDateProperty, Binding);
          return picker;
        }

        if (value.IsList)
        {
          var picker = new ComboBox { IsEditable = true, ItemsSource = value.Labels };
          BindingOperations.SetBinding(picker, ComboBox.TextProperty, Binding);
          return picker;
        }

        return base.GenerateEditingElement(cell, dataItem);
      }

      protected override object PrepareCellForEdit(FrameworkElement editingElement, RoutedEventArgs editingEventArgs)
      {
        if (editingElement is DatePicker date)
        {
          date.Focus();
          return date.SelectedDate;
        }
        if (editingElement is ComboBox list)
        {
          list.Focus();
          return list.Text;
        }
        return base.PrepareCellForEdit(editingElement, editingEventArgs);
      }
    }

    private sealed class ResultCell : IValueConverter
    {
      private readonly bool _checkBox;
      private List<ListValue> _choices = new List<ListValue>();
      private Dictionary<string, string> _labels = new Dictionary<string, string>();

      internal ResultCell(DataColumn column, bool checkBox)
      {
        Column = column;
        _checkBox = checkBox;
      }

      internal DataColumn Column { get; }
      internal bool IsList => string.Equals(Column?.PropMetadata()?.TypeName, "list", StringComparison.OrdinalIgnoreCase);
      internal IEnumerable<string> Labels => _choices.Select(option => option.Label ?? option.Value).Distinct();

      internal void SetChoices(List<ListValue> choices)
      {
        _choices = choices.Where(option => option.Value != null).ToList();
        _labels = _choices.GroupBy(option => option.Value, StringComparer.OrdinalIgnoreCase)
          .ToDictionary(group => group.Key, group => group.First().Label, StringComparer.OrdinalIgnoreCase);
      }

      public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
      {
        if (Column == null)
          return _checkBox ? null : string.Empty;
        if (_checkBox)
          return value as bool?;
        if (targetType == typeof(DateTime?) || targetType == typeof(DateTime))
          return value as DateTime?;
        if (value is DateTime date)
          return date.ToString("g", CultureInfo.CurrentCulture);
        if (value is string key && _labels.TryGetValue(key, out var label))
          return label ?? key;
        return System.Convert.ToString(value, CultureInfo.CurrentCulture);
      }

      public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
      {
        return TryParse(value, out var result) ? result : DependencyProperty.UnsetValue;
      }

      internal bool TryParse(object input, out object value)
      {
        value = DBNull.Value;
        if (input == null || input == DBNull.Value || (input is string empty && empty.Length == 0 && Column.DataType != typeof(string)))
          return Column.AllowDBNull;

        if (input is not string text)
        {
          if (!Column.DataType.IsInstanceOfType(input))
            return false;
          value = input;
          return true;
        }

        if (Column.DataType == typeof(string))
        {
          var option = _choices.FirstOrDefault(choice => string.Equals(choice.Label, text, StringComparison.OrdinalIgnoreCase));
          value = option?.Value ?? text;
          return true;
        }

        if (Column.DataType == typeof(bool) && (text == "1" || text == "0"))
        {
          value = text == "1";
          return true;
        }

        try
        {
          value = TypeDescriptor.GetConverter(Column.DataType).ConvertFrom(null, CultureInfo.CurrentCulture, text);
          return value != null;
        }
        catch (Exception ex) when (ex is FormatException || ex is ArgumentException || ex is NotSupportedException || ex is OverflowException)
        {
          return false;
        }
      }
    }

    private sealed class ResultCellValidation : ValidationRule
    {
      private readonly ResultCell _cell;

      internal ResultCellValidation(ResultCell cell)
      {
        _cell = cell;
      }

      public override ValidationResult Validate(object value, CultureInfo cultureInfo)
      {
        return _cell.TryParse(value, out _) ? ValidationResult.ValidResult
          : new ValidationResult(false, $"“{_cell.Column.Caption}”的值无效。");
      }
    }

    private void CanPasteFromClipboard(object sender, CanExecuteRoutedEventArgs e)
    {
      e.CanExecute = !IsReadOnly && (SelectedCells.Count > 0 || CurrentCell.IsValid);
      e.Handled = true;
    }

    private void PasteFromClipboard(object sender, ExecutedRoutedEventArgs e)
    {
      e.Handled = true;
      try
      {
        var errors = PasteText(Clipboard.GetText());
        if (!string.IsNullOrEmpty(errors))
          Dialog.MessageDialog.Show(errors, "粘贴结果");
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    internal static void AssignMissingId(DataRow row)
    {
      var column = row.Table.Columns["id"];
      if (column == null || !string.IsNullOrEmpty(System.Convert.ToString(row[column])))
        return;

      var readOnly = column.ReadOnly;
      try
      {
        column.ReadOnly = false;
        row[column] = Guid.NewGuid().ToString("N").ToUpperInvariant();
      }
      finally
      {
        column.ReadOnly = readOnly;
      }
    }

    internal string PasteText(string text)
    {
      if (IsReadOnly || string.IsNullOrEmpty(text) || !CommitPendingEdits())
        return string.Empty;

      var lines = text.TrimEnd('\r', '\n').Replace("\r\n", "\n").Replace('\r', '\n')
        .Split('\n').Select(line => line.Split('\t')).ToArray();
      var visibleColumns = Columns.Where(column => column.Visibility == Visibility.Visible)
        .OrderBy(column => column.DisplayIndex).Cast<DataGridBoundColumn>().ToList();
      var rows = Items.OfType<DataRowView>().ToList();
      var rowIndices = rows.Select((row, index) => (Item: (object)row, index)).ToDictionary(pair => pair.Item, pair => pair.index);
      rowIndices[CollectionView.NewItemPlaceholder] = rows.Count;
      var selected = SelectedCells.Count == 0 ? Enumerable.Repeat(CurrentCell, 1) : SelectedCells;
      var anchors = selected.Where(cell => cell.IsValid && rowIndices.ContainsKey(cell.Item))
        .Select(cell => (Row: rowIndices[cell.Item], Column: visibleColumns.IndexOf((DataGridBoundColumn)cell.Column)))
        .Where(anchor => anchor.Column >= 0)
        .OrderBy(anchor => anchor.Row).ThenBy(anchor => anchor.Column).ToList();

      var covered = new HashSet<(int Row, int Column)>();
      var updates = new SortedDictionary<int, List<(DataColumn Column, object Value)>>();
      var errors = new List<string>();
      foreach (var anchor in anchors)
      {
        if (covered.Contains(anchor))
          continue;

        for (var rowOffset = 0; rowOffset < lines.Length; rowOffset++)
        {
          var rowIndex = anchor.Row + rowOffset;
          var input = lines[rowOffset];
          for (var colOffset = 0; colOffset < input.Length && anchor.Column + colOffset < visibleColumns.Count; colOffset++)
          {
            var columnIndex = anchor.Column + colOffset;
            if (!covered.Add((rowIndex, columnIndex)))
              continue;

            var column = visibleColumns[columnIndex];
            if (column.IsReadOnly)
              continue;

            var cell = (ResultCell)((Binding)column.Binding).Converter;
            if (!cell.TryParse(input[colOffset], out var value))
            {
              errors.Add($"无法将“{input[colOffset]}”粘贴到列“{column.Header}”。");
              continue;
            }

            if (!updates.TryGetValue(rowIndex, out var changes))
            {
              changes = new List<(DataColumn, object)>();
              updates.Add(rowIndex, changes);
            }
            changes.Add((cell.Column, value));
          }
        }
      }

      foreach (var update in updates)
      {
        var isNew = update.Key >= rows.Count;
        var row = isNew ? Table.NewRow() : rows[update.Key].Row;
        row.BeginEdit();
        try
        {
          foreach (var change in update.Value)
            row[change.Column] = change.Value;
          if (isNew)
            AssignMissingId(row);
          row.EndEdit();

          if (isNew)
            Table.Rows.Add(row);
        }
        catch (DataException ex)
        {
          row.CancelEdit();
          errors.Add($"无法粘贴到第 {update.Key + 1} 行：{ex.Message}");
        }
      }

      return errors.Count == 0 ? string.Empty
        : $"有 {errors.Count} 处无法粘贴。{Environment.NewLine}{string.Join(Environment.NewLine, errors.Take(3))}";
    }
  }
}
