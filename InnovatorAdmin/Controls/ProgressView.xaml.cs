using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Shell;
using System.Windows.Threading;

namespace InnovatorAdmin.Controls
{
  public partial class ProgressView : UserControl
  {
    private readonly Stopwatch _elapsed = new Stopwatch();
    private readonly DispatcherTimer _clock;
    private TaskbarItemInfo _taskbar;
    private TaskbarItemProgressState _taskbarState;
    private bool _indeterminate;

    internal event EventHandler CancelRequested;

    public ProgressView()
    {
      InitializeComponent();
      _clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
      _clock.Tick += (_, _) =>
      {
        UpdateTime();
        if (_indeterminate)
          progressBar.IsIndeterminate = WorkspaceMotion.IsEnabled;
      };
      Loaded += (_, _) => UpdateTaskbar();
    }

    internal void Start(string message, bool canCancel = false, bool indeterminate = false)
    {
      statusText.Text = message;
      cancelButton.IsEnabled = true;
      cancelButton.Visibility = canCancel ? Visibility.Visible : Visibility.Collapsed;
      _elapsed.Restart();
      _clock.Start();
      progressBar.Value = 0;
      _indeterminate = indeterminate;
      progressBar.IsIndeterminate = indeterminate && WorkspaceMotion.IsEnabled;
      SetProgressCaption(indeterminate ? "处理中" : "0%");
      _taskbarState = indeterminate ? TaskbarItemProgressState.Indeterminate : TaskbarItemProgressState.Normal;
      UpdateTaskbar();
    }

    internal void Report(int progress, string message)
    {
      if (_indeterminate)
      {
        _indeterminate = false;
        progressBar.IsIndeterminate = false;
        _taskbarState = TaskbarItemProgressState.Normal;
      }
      progressBar.Value = Math.Clamp(progress, 0, 100);
      SetProgressCaption($"{progressBar.Value:0}%");
      if (message != null)
        statusText.Text = message;
      UpdateTaskbar();
    }

    internal void Stop(string message = null, bool failed = false)
    {
      _clock.Stop();
      _elapsed.Stop();
      SetProgressCaption(failed ? "失败" : _indeterminate ? "已结束" : $"{progressBar.Value:0}%", failed);
      _indeterminate = false;
      progressBar.IsIndeterminate = false;
      UpdateTime();
      if (message != null)
        statusText.Text = message;
      cancelButton.IsEnabled = false;
      _taskbarState = failed ? TaskbarItemProgressState.Error : TaskbarItemProgressState.None;
      UpdateTaskbar();
      if (!failed)
        _taskbar = null;
    }

    internal void SetTaskbarError(bool failed)
    {
      _taskbarState = failed ? TaskbarItemProgressState.Error : TaskbarItemProgressState.Normal;
      SetProgressCaption(failed ? "需处理" : _indeterminate ? "处理中" : $"{progressBar.Value:0}%", failed);
      UpdateTaskbar();
    }

    private void SetProgressCaption(string text, bool attention = false)
    {
      progressCaption.Text = text;
      progressBadge.SetResourceReference(Border.BackgroundProperty, attention ? "WorkspaceWarningSurface" : "WorkspaceBlueMuted");
      progressBadge.SetResourceReference(TextElement.ForegroundProperty, attention ? "WorkspaceWarningText" : "WorkspaceBluePressed");
    }

    private void UpdateTaskbar()
    {
      if (_taskbar == null && _taskbarState != TaskbarItemProgressState.None)
      {
        var window = Window.GetWindow(this);
        while (window != null && !window.ShowInTaskbar)
        {
          var owner = new WindowInteropHelper(window).Owner;
          window = window.Owner ?? (owner == IntPtr.Zero ? null : Application.Current?.Windows
            .OfType<Window>().FirstOrDefault(candidate => new WindowInteropHelper(candidate).Handle == owner));
        }

        if (window != null)
          _taskbar = window.TaskbarItemInfo ??= new TaskbarItemInfo();
      }

      if (_taskbar != null)
      {
        _taskbar.ProgressValue = progressBar.Value / progressBar.Maximum;
        _taskbar.ProgressState = _taskbarState;
      }
    }

    private void UpdateTime() => elapsedText.Text = "已用 " + _elapsed.Elapsed.ToString(@"hh\:mm\:ss");

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
      CancelRequested?.Invoke(this, EventArgs.Empty);
    }
  }
}
