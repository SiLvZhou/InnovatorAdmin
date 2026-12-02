using Innovator.Client;
using InnovatorAdmin.Connections;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Controls;

namespace InnovatorAdmin.Controls
{
  public class InstallProgress : UserControl, IWizardStep, IProgessStep
  {
    private readonly ProgressView _view = new ProgressView();
    private readonly Func<ConnectionData, IAsyncConnection> _login;
    private bool _started;
    private volatile bool _disposed;

    public InstallProgress() : this(connection => connection.ArasLogin())
    {
    }

    internal InstallProgress(Func<ConnectionData, IAsyncConnection> login)
    {
      _login = login;
      Content = _view;
    }

    public void Configure(IWizard wizard)
    {
      wizard.NextEnabled = false;
      if (_started || _disposed)
        return;

      _started = true;
      Dispatcher.InvokeAsync(() => { _ = RunAsync(wizard); });
    }

    private async Task RunAsync(IWizard wizard)
    {
      if (_disposed)
        return;

      _view.Start("正在准备安装…");
      try
      {
        var targets = wizard.ConnectionInfo.ToArray();
        if (targets.Length == 0)
          throw new InvalidOperationException("请至少选择一个安装目标。");

        var script = wizard.InstallScript;
        var connection = wizard.Connection;
        var processor = wizard.InstallProcessor;
        for (var index = 0; index < targets.Length && !_disposed; index++)
        {
          var target = targets[index];
          var label = $"{target.ConnectionName}（{index + 1}/{targets.Length}）";
          Dispatcher.Invoke(() =>
          {
            if (!_disposed)
              _view.Report(0, $"正在准备安装到 {label}…");
          });

          if (index > 0)
          {
            connection = await Task.Run(() => _login(target)).ConfigureAwait(false);
            processor = Dispatcher.Invoke(() =>
            {
              if (_disposed)
                return null;

              wizard.Connection = connection;
              return wizard.InstallProcessor;
            });
            if (processor == null)
              return;
          }

          var outcome = await Task.Run(() => InstallTargetAsync(processor, connection, script, label)).ConfigureAwait(false);
          if (outcome.Aborted)
          {
            Dispatcher.Invoke(() =>
            {
              if (!_disposed)
                _view.Stop($"已中止安装到 {label}。");
            });
            return;
          }

          if (outcome.Error != null)
            throw new InvalidOperationException($"安装到 {label} 失败。", outcome.Error);
        }

        Dispatcher.Invoke(() =>
        {
          if (_disposed)
            return;

          _view.Report(100, "安装完成。");
          _view.Stop();
          wizard.GoToStep(new InstallComplete());
        });
      }
      catch (Exception ex)
      {
        Dispatcher.Invoke(() =>
        {
          if (_disposed)
            return;

          _view.Stop($"安装失败。{ex.Message}", failed: true);
          Utils.HandleError(ex);
        });
      }
    }

    private async Task<(Exception Error, bool Aborted)> InstallTargetAsync(
      InstallProcessor processor, IAsyncConnection connection, InstallScript script, string label)
    {
      Exception error = null;
      var aborted = false;

      void Complete(object sender, ActionCompleteEventArgs e) => error = e.Exception;
      void Report(object sender, ProgressChangedEventArgs e) => Dispatcher.Invoke(() =>
      {
        if (!_disposed)
          _view.Report(e.Progress, e.Message == null ? null : $"{label}　{e.Message}");
      });
      void Recover(object sender, RecoverableErrorEventArgs e) => Dispatcher.Invoke(() =>
      {
        if (_disposed)
        {
          e.RecoveryOption = RecoveryOption.Abort;
        }
        else
        {
          _view.SetTaskbarError(true);
          try
          {
            ErrorWindow.HandleEvent(e, connection, Dialog.ModalWindow.OwnerHandle(this));
          }
          finally
          {
            _view.SetTaskbarError(false);
          }
        }
        aborted = e.RecoveryOption == RecoveryOption.Abort;
      });

      processor.ActionComplete += Complete;
      processor.ProgressChanged += Report;
      processor.ErrorRaised += Recover;
      try
      {
        await processor.Initialize(script).ConfigureAwait(false);
        if (!_disposed)
          processor.Install();
        return (error, aborted);
      }
      finally
      {
        processor.ActionComplete -= Complete;
        processor.ProgressChanged -= Report;
        processor.ErrorRaised -= Recover;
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
