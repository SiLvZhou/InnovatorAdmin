using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace InnovatorAdmin.Dialog
{
  public partial class ColumnSelect : Window
  {
    private readonly List<ColumnSetting> _columns;

    internal ColumnSelect(IEnumerable<ColumnSetting> columns)
    {
      InitializeComponent();
      _columns = columns.OrderBy(column => column.Order).ToList();
      var view = (ListCollectionView)CollectionViewSource.GetDefaultView(_columns.ToList());
      view.IsLiveSorting = true;
      view.SortDescriptions.Add(new SortDescription(nameof(ColumnSetting.HeaderText), ListSortDirection.Ascending));
      columnsGrid.ItemsSource = view;
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e)
    {
      MoveSelection(-1);
    }

    private void MoveDown_Click(object sender, RoutedEventArgs e)
    {
      MoveSelection(1);
    }

    private void MoveSelection(int direction)
    {
      if (!CommitEdits())
        return;

      var selection = columnsGrid.SelectedItems.Cast<ColumnSetting>().ToHashSet();
      var order = direction < 0 ? _columns.ToArray() : _columns.AsEnumerable().Reverse().ToArray();
      foreach (var column in order.Where(selection.Contains))
      {
        var index = _columns.IndexOf(column);
        var neighbor = index + direction;
        if (neighbor >= 0 && neighbor < _columns.Count && !selection.Contains(_columns[neighbor]))
          (_columns[index], _columns[neighbor]) = (_columns[neighbor], _columns[index]);
      }
      UpdateOrder();
    }

    private void UpdateOrder()
    {
      for (var i = 0; i < _columns.Count; i++)
        _columns[i].Order = i + 1;
    }

    private bool CommitEdits()
    {
      return columnsGrid.CommitEdit(DataGridEditingUnit.Cell, true)
        && columnsGrid.CommitEdit(DataGridEditingUnit.Row, true);
    }

    private void Grid_PreparingCellForEdit(object sender, DataGridPreparingCellForEditEventArgs e)
    {
      validationMessage.Text = string.Empty;
    }

    private void Grid_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
    {
      if (e.Column != displayOrderColumn || e.EditingElement is not TextBox input)
        return;
      if (e.EditAction == DataGridEditAction.Cancel)
      {
        validationMessage.Text = string.Empty;
        return;
      }
      if (!int.TryParse(input.Text, out var newOrder) || newOrder < 1 || newOrder > _columns.Count)
      {
        validationMessage.Text = $"请输入 1 至 {_columns.Count} 之间的列顺序。";
        e.Cancel = true;
        return;
      }

      var column = (ColumnSetting)e.Row.Item;
      _columns.Remove(column);
      _columns.Insert(newOrder - 1, column);
      UpdateOrder();
      validationMessage.Text = string.Empty;
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
      Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
      e.Cancel = !CommitEdits();
      base.OnClosing(e);
    }

    internal sealed class ColumnSetting : INotifyPropertyChanged
    {
      private int _order;

      internal ColumnSetting(int sourceIndex, string headerText, string propertyName, bool visible, int order)
      {
        SourceIndex = sourceIndex;
        HeaderText = headerText;
        PropertyName = propertyName;
        Visible = visible;
        _order = order;
      }

      internal int SourceIndex { get; }
      public string HeaderText { get; }
      public string PropertyName { get; set; }
      public bool Visible { get; set; }
      public int Order
      {
        get { return _order; }
        set
        {
          if (_order == value)
            return;
          _order = value;
          PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Order)));
        }
      }

      public event PropertyChangedEventHandler PropertyChanged;
    }
  }
}
