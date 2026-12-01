using InnovatorAdmin.Dialog;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace InnovatorAdmin.Controls
{
  public partial class FilterSelect : Window
  {
    private sealed record Option(object Value, string Text);

    private readonly IReadOnlyList<Option> _options;

    private FilterSelect(IReadOnlyList<Option> options, string message)
    {
      _options = options;
      InitializeComponent();
      promptText.Text = message;
      optionsList.SelectionChanged += (_, _) => selectButton.IsEnabled = optionsList.SelectedIndex >= 0;
      FilterOptions();
    }

    internal static T Show<T>(IEnumerable<T> values, string message, IntPtr owner = default,
      Func<T, string> displayText = null) where T : class
    {
      var options = values.Where(value => value != null)
        .Select(value => new Option(value, displayText == null ? value.ToString() : displayText(value) ?? string.Empty))
        .ToList();
      var dialog = new FilterSelect(options, message);
      return ModalWindow.Show(dialog, owner) == true ? (T)((Option)dialog.optionsList.SelectedItem).Value : null;
    }

    private void FilterOptions()
    {
      var search = searchText.Text;
      var matches = _options.Where(option => option.Text.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0)
        .OrderByDescending(option => option.Text.StartsWith(search, StringComparison.OrdinalIgnoreCase))
        .ThenBy(option => option.Text, StringComparer.CurrentCulture)
        .ToList();
      optionsList.ItemsSource = matches;
      optionsList.SelectedIndex = matches.Count > 0 ? 0 : -1;
      selectButton.IsEnabled = matches.Count > 0;
      if (optionsList.SelectedItem != null)
        optionsList.ScrollIntoView(optionsList.SelectedItem);
    }

    private void Search_TextChanged(object sender, TextChangedEventArgs e)
    {
      FilterOptions();
    }

    private void Search_PreviewKeyDown(object sender, KeyEventArgs e)
    {
      if (optionsList.Items.Count == 0)
        return;

      var pageSize = 1;
      if (optionsList.ItemContainerGenerator.ContainerFromIndex(optionsList.SelectedIndex) is ListBoxItem item
        && item.ActualHeight > 0)
        pageSize = Math.Max(1, (int)(optionsList.ActualHeight / item.ActualHeight));

      var offset = e.Key switch
      {
        Key.Down => 1,
        Key.Up => -1,
        Key.PageDown => pageSize,
        Key.PageUp => -pageSize,
        _ => 0
      };
      if (offset == 0)
        return;

      optionsList.SelectedIndex = Math.Clamp(optionsList.SelectedIndex + offset, 0, optionsList.Items.Count - 1);
      optionsList.ScrollIntoView(optionsList.SelectedItem);
      e.Handled = true;
    }

    private void Accept_Click(object sender, RoutedEventArgs e)
    {
      if (optionsList.SelectedItem != null)
        DialogResult = true;
    }

    private void Options_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
      if (e.OriginalSource is DependencyObject source
        && ItemsControl.ContainerFromElement(optionsList, source) is ListBoxItem)
        Accept_Click(sender, e);
    }
  }
}
