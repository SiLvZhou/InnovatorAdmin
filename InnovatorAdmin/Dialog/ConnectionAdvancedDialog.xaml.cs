using InnovatorAdmin.Connections;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace InnovatorAdmin.Dialog
{
  public partial class ConnectionAdvancedDialog : Window
  {
    private const string LocaleHeader = "LOCALE";
    private const string TimeZoneHeader = "TIMEZONE_NAME";
    private static readonly string[] KnownHeaders = { LocaleHeader, TimeZoneHeader };
    private static readonly Lazy<HeaderChoices> LocaleChoices = new Lazy<HeaderChoices>(() =>
      new HeaderChoices(CultureInfo.GetCultures(CultureTypes.SpecificCultures)
        .OrderBy(culture => culture.DisplayName)
        .Select(culture => new HeaderOption(culture.Name, culture.DisplayName))));
    private static readonly Lazy<HeaderChoices> TimeZoneChoices = new Lazy<HeaderChoices>(() =>
      new HeaderChoices(TimeZoneInfo.GetSystemTimeZones()
        .OrderBy(zone => zone.BaseUtcOffset).ThenBy(zone => zone.DisplayName)
        .Select(zone => new HeaderOption(zone.Id, zone.DisplayName))));
    private static readonly HeaderChoices CustomHeaderChoices = new HeaderChoices(Array.Empty<HeaderOption>());

    private readonly ConnectionData _connection;
    private readonly ObservableCollection<HeaderDraft> _headers;

    public ConnectionAdvancedDialog(ConnectionData connection)
    {
      ArgumentNullException.ThrowIfNull(connection);
      InitializeComponent();

      _connection = connection;
      connectionName.Text = connection.ConnectionName ?? string.Empty;
      timeoutText.Text = connection.Timeout.ToString(CultureInfo.CurrentCulture);
      confirmQuery.IsChecked = connection.Confirm;
      _headers = new ObservableCollection<HeaderDraft>(connection.Params
        .Select(header => new HeaderDraft(header.Name, header.Value)));
      headerItems.ItemsSource = _headers;
      FocusManager.SetFocusedElement(this, confirmQuery);
    }

    private void Add_Click(object sender, RoutedEventArgs e)
    {
      _headers.Add(new HeaderDraft(string.Empty, string.Empty));
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
      if (sender is Button { DataContext: HeaderDraft header })
        _headers.Remove(header);
    }

    private void Done_Click(object sender, RoutedEventArgs e)
    {
      if (!int.TryParse(timeoutText.Text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var timeout))
      {
        ShowValidation("请输入有效的超时毫秒数。");
        timeoutText.Focus();
        timeoutText.SelectAll();
        return;
      }

      var headers = _headers.Where(header => !string.IsNullOrWhiteSpace(header.Name)
        || !string.IsNullOrEmpty(header.Value)).ToList();
      if (headers.Any(header => string.IsNullOrWhiteSpace(header.Name)))
      {
        ShowValidation("请为已填写值的请求头输入名称。");
        return;
      }

      _connection.Confirm = confirmQuery.IsChecked == true;
      _connection.Timeout = timeout;
      _connection.Params.Clear();
      foreach (var header in headers)
        _connection.Params.Add(new ConnectionParameter { Name = header.Name, Value = header.Value ?? string.Empty });

      DialogResult = true;
    }

    private void ShowValidation(string message)
    {
      validationMessage.Text = message;
      validationMessage.Visibility = Visibility.Visible;
    }

    private sealed record HeaderOption(string Value, string Name)
    {
      internal string Label => $"{Name} ({Value})";
    }

    private sealed class HeaderChoices
    {
      private readonly List<HeaderOption> _choices;

      internal HeaderChoices(IEnumerable<HeaderOption> options)
      {
        _choices = options.ToList();
        Labels = _choices.Select(choice => choice.Label).ToArray();
      }

      internal IReadOnlyList<string> Labels { get; }

      internal string Display(string value) => _choices
        .FirstOrDefault(choice => string.Equals(choice.Value, value, StringComparison.OrdinalIgnoreCase))?.Label ?? value;

      internal string Parse(string text) => _choices
        .FirstOrDefault(choice => string.Equals(choice.Label, text, StringComparison.OrdinalIgnoreCase)
          || string.Equals(choice.Name, text, StringComparison.OrdinalIgnoreCase))?.Value ?? text;
    }

    private sealed class HeaderDraft : INotifyPropertyChanged
    {
      private string _name;
      private string _value;

      internal HeaderDraft(string name, string value)
      {
        _name = name;
        _value = value;
      }

      public IReadOnlyList<string> HeaderNames => KnownHeaders;
      public IReadOnlyList<string> ValueOptions => Choices.Labels;
      internal string Value => _value;

      private HeaderChoices Choices => Name switch
      {
        LocaleHeader => LocaleChoices.Value,
        TimeZoneHeader => TimeZoneChoices.Value,
        _ => CustomHeaderChoices
      };

      public string Name
      {
        get { return _name; }
        set
        {
          if (_name == value)
            return;

          _name = value;
          PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Name)));
          PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ValueOptions)));
          PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DisplayValue)));
        }
      }

      public string DisplayValue
      {
        get { return Choices.Display(_value); }
        set { _value = Choices.Parse(value); }
      }

      public event PropertyChangedEventHandler PropertyChanged;
    }
  }
}
