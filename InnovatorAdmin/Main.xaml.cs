using Innovator.Client;
using InnovatorAdmin.Connections;
using InnovatorAdmin.Controls;
using InnovatorAdmin.Dialog;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using DrawColor = System.Drawing.Color;
using DrawRectangle = System.Drawing.Rectangle;

namespace InnovatorAdmin
{
  public partial class Main : Window, IWizard
  {
    private const string DefaultNextLabel = "下一步(&N)";
    private readonly Stack<IWizardStep> _history = new Stack<IWizardStep>();
    private IWizardStep _current;
    private IAsyncConnection _connection;
    private DrawRectangle _normalBounds;
    private DrawColor _connectionColor;
    private string _nextLabel = DefaultNextLabel;
    private bool _started;

    public Main()
    {
      InitializeComponent();
      Icon = brandImage.Source = Logo.Neutral;
      versionText.Text = "v" + typeof(Main).Assembly.GetName().Version;
      Loaded += Main_Loaded;
      LocationChanged += (_, _) => RememberBounds();
      SizeChanged += (_, _) => RememberBounds();
    }

    public IAsyncConnection Connection
    {
      get => _connection;
      set
      {
        _connection = value;
        ExportProcessor = value == null ? null : new ExportProcessor(value, Utils.Logger);
        InstallProcessor = value == null ? null : new InstallProcessor(value, Utils.Logger);
        var connectionInfo = ConnectionInfo?.Take(2).ToArray();
        SetConnectionColor(value != null && connectionInfo?.Length == 1 ? connectionInfo[0].Color : DrawColor.Empty);
      }
    }

    public IEnumerable<ConnectionData> ConnectionInfo { get; set; } = Array.Empty<ConnectionData>();
    public ExportProcessor ExportProcessor { get; private set; }
    public InstallProcessor InstallProcessor { get; private set; }
    public InstallScript InstallScript { get; set; }

    public string Message
    {
      get => stepMessage.Text;
      set => stepMessage.Text = value;
    }

    public bool NextEnabled
    {
      get => nextButton.IsEnabled;
      set => nextButton.IsEnabled = value;
    }

    public string NextLabel
    {
      get => _nextLabel;
      set
      {
        _nextLabel = value;
        nextButton.Content = MessageDialog.AccessText(value, "下一步(_N)");
      }
    }

    private void Main_Loaded(object sender, RoutedEventArgs e)
    {
      if (_started)
        return;

      try
      {
        WindowPlacement.Restore(this, Properties.Settings.Default.Main_Bounds, minimumSize: 100);
        if (_current == null)
          GoToStep(new Welcome());
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
      finally
      {
        _started = true;
        RememberBounds();
      }
    }

    public void GoToStep(IWizardStep step)
    {
      var previous = _current;
      ShowStep(step, backwards: step is Welcome);
      if (step is Welcome)
        _history.Clear();
      else if (previous != null && previous is not IProgessStep && !ReferenceEquals(previous, step))
        _history.Push(previous);
      previousButton.IsEnabled = _history.Count > 0;
    }

    private void ShowStep(IWizardStep step, bool backwards = false)
    {
      if (step is not UIElement content)
        throw new ArgumentException("向导步骤必须是 WPF 控件。", nameof(step));

      var previousMessage = Message;
      var previousLabel = NextLabel;
      var previousNextEnabled = NextEnabled;
      var previousScript = InstallScript;
      try
      {
        Message = string.Empty;
        NextLabel = DefaultNextLabel;
        NextEnabled = false;
        step.Configure(this);
      }
      catch
      {
        Message = previousMessage;
        NextLabel = previousLabel;
        NextEnabled = previousNextEnabled;
        InstallScript = previousScript;
        throw;
      }

      var transitioning = _current != null && !ReferenceEquals(_current, step);
      if (transitioning && _current is IProgessStep progress)
        progress.Dispose();
      _current = step;
      stepContent.Content = content;
      homeButton.IsEnabled = step is not Welcome;

      if (transitioning && _started && IsVisible && WindowState != WindowState.Minimized)
        WorkspaceMotion.Enter(stepContent, stepOffset, x: backwards ? -16 : 16);
      else
        WorkspaceMotion.Reset(stepContent, stepOffset);
    }

    private void Previous_Click(object sender, RoutedEventArgs e)
    {
      try
      {
        if (_history.TryPeek(out var previous))
        {
          ShowStep(previous, backwards: true);
          _history.Pop();
          previousButton.IsEnabled = _history.Count > 0;
        }
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void Next_Click(object sender, RoutedEventArgs e)
    {
      try
      {
        if (NextEnabled)
          _current?.GoNext();
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void Home_Click(object sender, RoutedEventArgs e)
    {
      try
      {
        GoToStep(new Welcome());
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void SetConnectionColor(DrawColor color)
    {
      if (color == _connectionColor)
        return;

      _connectionColor = color;
      if (color.IsEmpty)
      {
        connectionAccent.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "WorkspaceAccentBrush");
        Icon = brandImage.Source = Logo.Neutral;
        return;
      }

      connectionAccent.Background = new SolidColorBrush(Color.FromArgb(color.A, color.R, color.G, color.B));
      Icon = brandImage.Source = Logo.Tint(color);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
      base.OnClosing(e);
      if (e.Cancel)
        return;

      WorkspaceMotion.Reset(stepContent, stepOffset);
      RememberBounds();
      if (_current is IProgessStep progress)
        progress.Dispose();
    }

    protected override void OnClosed(EventArgs e)
    {
      try
      {
        if (!_normalBounds.IsEmpty)
        {
          Properties.Settings.Default.Main_Bounds = _normalBounds;
          Properties.Settings.Default.Save();
        }
      }
      catch (Exception ex)
      {
        Utils.Logger?.LogError(ex, "无法保存向导窗口位置。");
      }
      finally
      {
        base.OnClosed(e);
      }
    }

    private void RememberBounds()
    {
      if (_started && WindowState == WindowState.Normal && WindowPlacement.TryGetBounds(this, out var bounds))
        _normalBounds = bounds;
    }
  }
}
