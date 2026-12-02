using Innovator.Client;
using InnovatorAdmin.Connections;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Authentication = InnovatorAdmin.Connections.Authentication;

namespace InnovatorAdmin
{
  public partial class ConnectionEditor : UserControl
  {
    private sealed record AuthenticationChoice(Authentication Value, string Label);

    private readonly ObservableCollection<ConnectionRow> _rows = new ObservableCollection<ConnectionRow>();
    private readonly Dictionary<string, string[]> _databaseLists = new Dictionary<string, string[]>(StringComparer.Ordinal);
    private readonly HashSet<string> _databaseRequests = new HashSet<string>(StringComparer.Ordinal);
    private ConnectionLibrary _library;
    private bool _loadingPassword;
    private bool _testing;
    private static int _newConnectionNumber;

    public event EventHandler SelectionChanged;
    public event EventHandler ConnectionSelected;

    public static readonly DependencyProperty MultiSelectProperty = DependencyProperty.Register(
      nameof(MultiSelect), typeof(bool), typeof(ConnectionEditor),
      new PropertyMetadata(false, (sender, _) => ((ConnectionEditor)sender).NotifySelectionChanged()));

    public bool MultiSelect
    {
      get { return (bool)GetValue(MultiSelectProperty); }
      set { SetValue(MultiSelectProperty, value); }
    }

    public IEnumerable<ConnectionData> SelectedConnections
    {
      get
      {
        if (MultiSelect)
          return _rows.Where(row => row.IsChecked).Select(row => row.Data);
        return CurrentRow == null ? Enumerable.Empty<ConnectionData>() : new[] { CurrentRow.Data };
      }
      set
      {
        var selected = value?.ToHashSet() ?? new HashSet<ConnectionData>();
        if (selected.Count > 1)
          MultiSelect = true;
        foreach (var row in _rows)
          row.IsChecked = selected.Contains(row.Data);
        if (_rows.FirstOrDefault(row => selected.Contains(row.Data)) is ConnectionRow current)
          connectionsList.SelectedItem = current;
      }
    }

    private ConnectionRow CurrentRow => connectionsList.SelectedItem as ConnectionRow;

    public ConnectionEditor()
    {
      InitializeComponent();
      connectionsList.ItemsSource = _rows;
      authenticationBox.ItemsSource = new[]
      {
        new AuthenticationChoice(Authentication.Explicit, "使用密码登录"),
        new AuthenticationChoice(Authentication.Windows, "使用 Windows 身份登录"),
        new AuthenticationChoice(Authentication.Anonymous, "匿名登录")
      };
      UpdateActions();
    }

    public void LoadConnectionLibrary(ConnectionLibrary library)
    {
      ArgumentNullException.ThrowIfNull(library);
      if (ReferenceEquals(_library, library) && _rows.Select(row => row.Data).SequenceEqual(library.Connections))
        return;
      foreach (var row in _rows)
        row.PropertyChanged -= Row_Changed;
      _rows.Clear();
      _library = library;
      foreach (var connection in library.Connections)
        _rows.Add(CreateRow(connection));
      connectionsList.SelectedIndex = _rows.Count == 0 ? -1 : 0;
      UpdateActions();
    }

    public void InitializeFocus()
    {
      connectionsList.Focus();
      if (connectionsList.ItemContainerGenerator.ContainerFromItem(CurrentRow) is ListBoxItem item)
        item.Focus();
    }

    private ConnectionRow CreateRow(ConnectionData connection)
    {
      var row = new ConnectionRow(connection);
      row.PropertyChanged += Row_Changed;
      return row;
    }

    private void Row_Changed(object sender, PropertyChangedEventArgs e)
    {
      if (e.PropertyName == nameof(ConnectionRow.IsChecked) && MultiSelect)
        NotifySelectionChanged();
    }

    private void NotifySelectionChanged()
    {
      SelectionChanged?.Invoke(this, EventArgs.Empty);
    }

    private void Connection_Changed(object sender, SelectionChangedEventArgs e)
    {
      var row = CurrentRow;
      connectionFields.DataContext = row;
      _loadingPassword = true;
      try
      {
        passwordBox.Password = row?.Data.Password ?? string.Empty;
      }
      finally
      {
        _loadingPassword = false;
      }

      statusText.Text = string.Empty;
      RefreshDatabaseOptions();
      UpdateColor();
      UpdateActions();
      NotifySelectionChanged();
    }

    private void Password_Changed(object sender, RoutedEventArgs e)
    {
      if (!_loadingPassword && CurrentRow != null)
        CurrentRow.Data.Password = passwordBox.Password;
    }

    private void Connection_DoubleClick(object sender, MouseButtonEventArgs e)
    {
      if (!MultiSelect && e.ChangedButton == MouseButton.Left
        && e.OriginalSource is DependencyObject source
        && ItemsControl.ContainerFromElement(connectionsList, source) is ListBoxItem)
        ConnectionSelected?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateActions()
    {
      var index = connectionsList.SelectedIndex;
      connectionFields.IsEnabled = index >= 0;
      addConnection.IsEnabled = _library != null;
      removeConnection.IsEnabled = index >= 0;
      copyConnection.IsEnabled = index >= 0;
      moveUp.IsEnabled = index > 0;
      moveDown.IsEnabled = index >= 0 && index < _rows.Count - 1;
      testButton.IsEnabled = !_testing && index >= 0;
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
      AddConnection(new ConnectionData { ConnectionName = "新建连接 " + _newConnectionNumber++ });
    }

    private void Copy_Click(object sender, RoutedEventArgs e)
    {
      if (CurrentRow != null)
        AddConnection(CurrentRow.Data.Clone());
    }

    private void AddConnection(ConnectionData connection)
    {
      _library.Connections.Add(connection);
      var row = CreateRow(connection);
      _rows.Add(row);
      connectionsList.SelectedItem = row;
      connectionsList.ScrollIntoView(row);
      nameText.Focus();
      nameText.SelectAll();
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
      var index = connectionsList.SelectedIndex;
      if (index < 0)
        return;

      _rows[index].PropertyChanged -= Row_Changed;
      _library.Connections.RemoveAt(index);
      _rows.RemoveAt(index);
      connectionsList.SelectedIndex = Math.Min(index, _rows.Count - 1);
      UpdateActions();
      NotifySelectionChanged();
    }

    private void MoveUp_Click(object sender, RoutedEventArgs e)
    {
      MoveConnection(-1);
    }

    private void MoveDown_Click(object sender, RoutedEventArgs e)
    {
      MoveConnection(1);
    }

    private void MoveConnection(int offset)
    {
      var index = connectionsList.SelectedIndex;
      var destination = index + offset;
      if (index < 0 || destination < 0 || destination >= _rows.Count)
        return;

      var connection = _library.Connections[index];
      _library.Connections.RemoveAt(index);
      _library.Connections.Insert(destination, connection);
      _rows.Move(index, destination);
      UpdateActions();
    }

    private async void Database_Opened(object sender, EventArgs e)
    {
      var row = CurrentRow;
      var url = row?.Data.Url;
      if (row?.Data.Type != ConnectionType.Innovator || string.IsNullOrWhiteSpace(url))
        return;

      if (_databaseLists.ContainsKey(url))
      {
        RefreshDatabaseOptions();
        return;
      }
      if (!_databaseRequests.Add(url))
        return;

      try
      {
        _databaseLists[url] = await Task.Run(() => Factory.GetConnection(url, "InnovatorAdmin").GetDatabases().ToArray());
        if (CurrentRow?.Data.Url == url)
          RefreshDatabaseOptions();
      }
      catch (Exception ex)
      {
        if (IsLoaded && CurrentRow?.Data.Url == url)
          Utils.HandleError(ex);
      }
      finally
      {
        _databaseRequests.Remove(url);
      }
    }

    private void RefreshDatabaseOptions()
    {
      var connection = CurrentRow?.Data;
      var database = connection?.Database;
      var choices = connection?.Url != null && _databaseLists.TryGetValue(connection.Url, out var databases)
        ? databases : Array.Empty<string>();
      databaseBox.ItemsSource = !string.IsNullOrEmpty(database) && !choices.Contains(database)
        ? choices.Prepend(database).ToArray() : choices;
      databaseBox.SetCurrentValue(ComboBox.TextProperty, database ?? string.Empty);
      if (connection != null)
        connection.Database = database;
    }

    private async void Test_Click(object sender, RoutedEventArgs e)
    {
      var row = CurrentRow;
      if (row == null || _testing)
        return;

      var connection = row.Data.Clone();
      using var activity = SharedUtils.StartActivity("Testing Innovator connection " + connection.ConnectionName, null,
        new Dictionary<string, object> { ["url"] = connection.Url, ["database"] = connection.Database, ["username"] = connection.UserName });
      _testing = true;
      UpdateActions();
      statusText.Text = "正在测试…";
      try
      {
        await connection.ArasLogin(true);
        activity.SetStatus(ActivityStatusCode.Ok);
        if (CurrentRow == row)
          statusText.Text = "测试成功。";
      }
      catch (Exception ex)
      {
        activity.SetStatus(ActivityStatusCode.Error);
        if (IsLoaded && CurrentRow == row)
        {
          statusText.Text = "测试失败。";
          Utils.HandleError(ex);
        }
      }
      finally
      {
        _testing = false;
        UpdateActions();
      }
    }

    private void Explore_Click(object sender, RoutedEventArgs e)
    {
      try
      {
        CurrentRow?.Data.Explore();
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void Advanced_Click(object sender, RoutedEventArgs e)
    {
      try
      {
        if (CurrentRow != null)
        {
          var dialog = new Dialog.ConnectionAdvancedDialog(CurrentRow.Data);
          Dialog.ModalWindow.Show(dialog, Dialog.ModalWindow.OwnerHandle(this));
        }
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void Color_Click(object sender, RoutedEventArgs e)
    {
      try
      {
        var row = CurrentRow;
        if (row != null && Dialog.ColorDialog.Pick(row.Data.Color, Dialog.ModalWindow.OwnerHandle(this)) is System.Drawing.Color color)
        {
          row.Data.Color = color;
          UpdateColor();
        }
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void UpdateColor()
    {
      var color = CurrentRow?.Data.Color ?? System.Drawing.Color.Empty;
      colorButton.BorderBrush = new SolidColorBrush(color.IsEmpty ? Colors.Gray : Color.FromArgb(color.A, color.R, color.G, color.B));
    }

    private sealed class ConnectionRow : INotifyPropertyChanged
    {
      private bool _isChecked;
      public ConnectionData Data { get; }

      internal ConnectionRow(ConnectionData data)
      {
        Data = data;
      }

      public bool IsChecked
      {
        get { return _isChecked; }
        set
        {
          if (_isChecked == value)
            return;
          _isChecked = value;
          PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsChecked)));
        }
      }

      public string Name
      {
        get { return Data.ConnectionName; }
        set
        {
          Data.ConnectionName = value;
          PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
        }
      }

      public Authentication Authentication
      {
        get { return Data.Authentication; }
        set
        {
          Data.Authentication = value;
          PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanEditCredentials)));
        }
      }

      public bool CanEditCredentials => Authentication == Authentication.Explicit;
      public event PropertyChangedEventHandler PropertyChanged;
    }
  }
}
