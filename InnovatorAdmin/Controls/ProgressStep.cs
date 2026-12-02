using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace InnovatorAdmin.Controls
{
  public class ProgressStep<T> : UserControl, IWizardStep, IProgessStep where T : IProgressReporter
  {
    private readonly T _progress;
    private readonly ProgressView _view = new ProgressView();
    private readonly ICancelableProgressReporter _cancelable;
    private bool _started;
    private bool _cancelRequested;
    private bool _disposed;

    public Func<T, Task> MethodInvoke { get; set; }
    public Action GoNextAction { get; set; }

    public ProgressStep(T progress)
    {
      _progress = progress;
      _cancelable = progress as ICancelableProgressReporter;
      _view.CancelRequested += Cancel;
      Content = _view;
    }

    public void Configure(IWizard wizard)
    {
      wizard.NextEnabled = false;
      if (_started || _disposed)
        return;

      _started = true;
      Dispatcher.InvokeAsync(() => { _ = RunAsync(); });
    }

    private async Task RunAsync()
    {
      if (_disposed)
        return;

      _view.Start("处理中…", _cancelable != null);
      Exception error = null;
      void Completed(object sender, ActionCompleteEventArgs e)
      {
        if (e.Exception != null)
          Interlocked.CompareExchange(ref error, e.Exception, null);
      }

      _progress.ActionComplete += Completed;
      _progress.ProgressChanged += Report;
      try
      {
        await Task.Run(() => MethodInvoke(_progress)).ConfigureAwait(false);
      }
      catch (Exception ex)
      {
        Interlocked.CompareExchange(ref error, ex, null);
      }
      finally
      {
        _progress.ActionComplete -= Completed;
        _progress.ProgressChanged -= Report;
      }

      Dispatcher.Invoke(() =>
      {
        if (_disposed)
          return;

        if (_cancelRequested && (error == null || error is OperationCanceledException))
        {
          _view.Stop("操作已取消。");
          return;
        }

        try
        {
          if (error != null)
            throw error;

          _view.Report(100, "处理完成。");
          _view.Stop();
          GoNextAction();
        }
        catch (Exception ex)
        {
          _view.Stop($"处理失败。{ex.Message}", failed: true);
          Utils.HandleError(ex);
        }
      });
    }

    private void Report(object sender, ProgressChangedEventArgs e) => Dispatcher.Invoke(() =>
    {
      if (!_disposed && !_cancelRequested)
        _view.Report(e.Progress, e.Message);
    });

    private void Cancel(object sender, EventArgs e)
    {
      if (_cancelable == null || _cancelRequested)
        return;

      try
      {
        _cancelable.Cancel = true;
        _cancelRequested = true;
        _view.Report((int)_view.progressBar.Value, "正在取消…");
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    public void GoNext() => throw new NotSupportedException("无法手动进入下一步。");

    public void Dispose()
    {
      if (_disposed)
        return;

      _disposed = true;
      _view.Stop();
    }
  }
}
