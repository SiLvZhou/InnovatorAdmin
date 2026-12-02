using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace InnovatorAdmin.Controls
{
  public partial class ProgressView : UserControl
  {
    private readonly Stopwatch _elapsed = new Stopwatch();
    private readonly DispatcherTimer _clock;
    private bool _taskbarActive;

    internal event EventHandler CancelRequested;

    public ProgressView()
    {
      InitializeComponent();
      _clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
      _clock.Tick += (_, _) => UpdateTime();
    }

    internal void Start(string message, bool canCancel = false, bool indeterminate = false)
    {
      statusText.Text = message;
      cancelButton.Visibility = canCancel ? Visibility.Visible : Visibility.Collapsed;
      _elapsed.Restart();
      _clock.Start();
      progressBar.IsIndeterminate = indeterminate;
      if (indeterminate)
        GlobalProgress.Instance.Marquee();
      else
        GlobalProgress.Instance.Start().Value(0);
      _taskbarActive = true;
    }

    internal void Report(int progress, string message)
    {
      if (progressBar.IsIndeterminate)
      {
        progressBar.IsIndeterminate = false;
        GlobalProgress.Instance.Start();
      }
      progressBar.Value = Math.Clamp(progress, 0, 100);
      if (message != null)
        statusText.Text = message;
      GlobalProgress.Instance.Value((int)progressBar.Value);
    }

    internal void Stop(string message = null, bool failed = false)
    {
      _clock.Stop();
      _elapsed.Stop();
      progressBar.IsIndeterminate = false;
      UpdateTime();
      if (message != null)
        statusText.Text = message;
      cancelButton.IsEnabled = false;
      if (_taskbarActive && failed)
      {
        GlobalProgress.Instance.Error();
      }
      else if (_taskbarActive)
      {
        GlobalProgress.Instance.Stop();
        _taskbarActive = false;
      }
    }

    private void UpdateTime() => elapsedText.Text = _elapsed.Elapsed.ToString(@"hh\:mm\:ss");

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
      CancelRequested?.Invoke(this, EventArgs.Empty);
    }
  }
}
