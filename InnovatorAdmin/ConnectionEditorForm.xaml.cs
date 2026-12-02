using InnovatorAdmin.Connections;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace InnovatorAdmin
{
  public partial class ConnectionEditorForm : Window
  {
    private readonly ConnectionLibrary _library;
    private readonly ConnectionLibrary _draft;
    private readonly Action<ConnectionLibrary> _save;
    private readonly Dictionary<ConnectionData, ConnectionData> _originals;
    private ConnectionData[] _selected = Array.Empty<ConnectionData>();

    public bool Multiselect
    {
      get { return connectionEditor.MultiSelect; }
      set { connectionEditor.MultiSelect = value; }
    }

    public IEnumerable<ConnectionData> SelectedConnections => _selected;

    public ConnectionEditorForm() : this(ConnectionManager.Current.Library,
      draft => draft.Save(ConnectionManager.GetConnectionFilePath()))
    {
    }

    internal ConnectionEditorForm(ConnectionLibrary library, Action<ConnectionLibrary> save)
    {
      InitializeComponent();
      _library = library;
      _save = save;
      _originals = new Dictionary<ConnectionData, ConnectionData>();
      _draft = new ConnectionLibrary();
      foreach (var connection in library.Connections)
      {
        var draft = connection.Clone();
        _draft.Connections.Add(draft);
        _originals.Add(draft, connection);
      }

      connectionEditor.LoadConnectionLibrary(_draft);
      connectionEditor.SelectionChanged += (_, _) => UpdateSelection();
      connectionEditor.ConnectionSelected += (_, _) => Accept();
      Loaded += (_, _) => connectionEditor.InitializeFocus();
      UpdateSelection();
    }

    public void SetSelected(params ConnectionData[] connections)
    {
      if (connections == null || connections.Length == 0)
        return;

      var selected = connections.ToHashSet();
      connectionEditor.SelectedConnections = _originals
        .Where(entry => selected.Contains(entry.Value)).Select(entry => entry.Key);
    }

    private void UpdateSelection()
    {
      connectButton.IsEnabled = connectionEditor.SelectedConnections.Any();
    }

    private void Connect_Click(object sender, RoutedEventArgs e)
    {
      Accept();
    }

    private void Accept()
    {
      var selected = connectionEditor.SelectedConnections.ToArray();
      if (selected.Length == 0)
        return;

      try
      {
        _save(_draft);
        var connections = new Dictionary<ConnectionData, ConnectionData>();
        foreach (var draft in _draft.Connections)
        {
          if (_originals.TryGetValue(draft, out var original))
          {
            original.CopyFrom(draft);
            connections.Add(draft, original);
          }
          else
          {
            connections.Add(draft, draft);
          }
        }

        _library.Connections.Clear();
        _library.Connections.AddRange(_draft.Connections.Select(draft => connections[draft]));
        _selected = selected.Select(draft => connections[draft]).ToArray();
        DialogResult = true;
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }
  }
}
