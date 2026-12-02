using Innovator.Client;
using InnovatorAdmin.Dialog;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;

namespace InnovatorAdmin.Controls
{
  public partial class RecentlyModifiedSearch : Window
  {
    private static readonly HashSet<string> CoreTypes = new HashSet<string>(StringComparer.Ordinal)
    {
      "ItemType", "RelationshipType", "Action", "Report", "Identity", "List", "Team", "Method", "Permission",
      "Sequence", "UserMessage", "Workflow Promotion", "Grid", "User", "Preference", "Form", "Life Cycle Map", "Workflow Map"
    };

    private readonly IAsyncConnection _connection;
    private readonly string _currentUserName;
    private readonly List<ItemReference> _available = new List<ItemReference>();
    private readonly ObservableCollection<ItemReference> _selected = new ObservableCollection<ItemReference>();

    internal IReadOnlyList<ItemReference> Results { get; private set; } = Array.Empty<ItemReference>();

    public RecentlyModifiedSearch(IAsyncConnection connection, IEnumerable<ItemReference> itemTypes)
    {
      InitializeComponent();
      _connection = connection;
      _currentUserName = connection.ItemById("User", connection.UserId).KeyedName().Value;
      modifiedBy.Text = _currentUserName;

      foreach (var itemType in itemTypes)
      {
        if (CoreTypes.Contains(itemType.KeyedName))
          _selected.Add(itemType);
        else
          _available.Add(itemType);
      }
      selectedTypes.ItemsSource = _selected;
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
      var selection = FilterSelect.Show(_available, resources.Messages.ItemTypeSelect,
        ModalWindow.OwnerHandle(this), item => item.KeyedName);
      if (selection != null)
      {
        _available.Remove(selection);
        _selected.Add(selection);
      }
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
      foreach (var selection in selectedTypes.SelectedItems.Cast<ItemReference>().ToArray())
      {
        _selected.Remove(selection);
        _available.Add(selection);
      }
    }

    private void Accept_Click(object sender, RoutedEventArgs e)
    {
      if (!int.TryParse(daysText.Text, out var days) || days < 1 || days > 1000)
      {
        validationText.Text = "请输入 1 至 1000 天之间的整数。";
        daysText.Focus();
        return;
      }

      try
      {
        var results = new List<ItemReference>();
        var modifiedSince = DateTime.Today.AddDays(-days);
        foreach (var itemType in _selected)
        {
          var items = string.Equals(modifiedBy.Text, _currentUserName, StringComparison.Ordinal)
            ? _connection.Apply(@"<Item type='@0' action='get'>
                                    <modified_by_id>@1</modified_by_id>
                                    <modified_on condition='gt'>@2</modified_on>
                                  </Item>", itemType.KeyedName, _connection.UserId, modifiedSince).Items()
            : _connection.Apply(@"<Item type='@0' action='get'>
                                    <modified_by_id><Item type='User' action='get'>
                                      <keyed_name condition='like'>@1</keyed_name>
                                    </Item></modified_by_id>
                                    <modified_on condition='gt'>@2</modified_on>
                                  </Item>", itemType.KeyedName, "*" + modifiedBy.Text + "*", modifiedSince).Items();

          results.AddRange(items.Select(item => ItemReference.FromFullItem(item, true)));
        }

        Results = results;
        DialogResult = true;
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }
  }
}
