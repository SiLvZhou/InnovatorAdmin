using Innovator.Client;
using InnovatorAdmin.Connections;
using InnovatorAdmin.Dialog;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace InnovatorAdmin.Scripts
{
  public partial class ScriptWindow : Window
  {
    private readonly Func<ConnectionData, Task<IAsyncConnection>> _login;
    private IAsyncScript _script;
    private ConnectionData _connectionData;
    private IAsyncConnection _connection;
    private CancellationTokenSource _runCancellation;
    private Task<string> _completion;
    private int _loginVersion;
    private bool _connecting;
    private bool _running;
    private bool _cancelRequested;
    private bool _closed;

    public ScriptWindow() : this(data => data.ArasLogin(true))
    {
    }

    internal ScriptWindow(Func<ConnectionData, Task<IAsyncConnection>> login)
    {
      _login = login;
      InitializeComponent();
      ContentRendered += (_, _) => WorkspaceMotion.Enter(scriptBody);
      RefreshActions();
    }

    internal static void Open(IntPtr owner)
    {
      var script = ScriptManager.Instance.PromptForScript(owner);
      if (script != null)
        new ScriptWindow().WithScript(script).Show();
    }

    public ScriptWindow WithScript(IAsyncScript script)
    {
      ArgumentNullException.ThrowIfNull(script);
      _script = script;
      scriptName.Text = ScriptManager.Instance.GetName(script);
      Title = "脚本 — " + scriptName.Text;
      parameters.SetSource(script);
      RefreshActions();
      return this;
    }

    public async Task SetConnection(ConnectionData data)
    {
      Dispatcher.VerifyAccess();
      ArgumentNullException.ThrowIfNull(data);
      if (_closed || _running)
        return;
      if (data.Type != ConnectionType.Innovator)
      {
        statusText.Text = "仅支持 Innovator 连接。";
        return;
      }

      var version = ++_loginVersion;
      _connecting = true;
      statusText.Text = "正在连接…";
      RefreshActions();

      IAsyncConnection connection;
      try
      {
        connection = await _login(data).ConfigureAwait(false);
      }
      catch (Exception ex)
      {
        await Dispatcher.InvokeAsync(() =>
        {
          if (_closed || version != _loginVersion)
            return;

          _connecting = false;
          statusText.Text = "连接失败。" + ex.Message;
          RefreshActions();
        });
        return;
      }

      await Dispatcher.InvokeAsync(() =>
      {
        if (_closed || version != _loginVersion)
        {
          if (!ReferenceEquals(connection, _connection))
            ReleaseConnection(connection);
          return;
        }

        var previous = _connection;
        _connection = connection;
        _connectionData = data;
        _connecting = false;
        var color = data.Color;
        if (color.IsEmpty)
          connectionAccent.SetResourceReference(Border.BackgroundProperty, "WorkspaceAccentBrush");
        else
          connectionAccent.Background = new SolidColorBrush(Color.FromArgb(color.A, color.R, color.G, color.B));
        statusText.Text = "已连接。";
        RefreshActions();
        if (!ReferenceEquals(previous, connection))
          ReleaseConnection(previous);
      });
    }

    private async void Connection_Click(object sender, RoutedEventArgs e)
    {
      try
      {
        var dialog = new ConnectionEditorForm();
        if (_connectionData != null)
          dialog.SetSelected(_connectionData);
        if (ModalWindow.Show(dialog, ModalWindow.OwnerHandle(this)) == true)
          await SetConnection(dialog.SelectedConnections.First());
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private async void Run_Click(object sender, RoutedEventArgs e)
    {
      if (_running)
      {
        RequestCancellation();
        return;
      }
      if (_script == null || _connection == null || _connecting)
        return;
      if (!parameters.TryApply(out var error))
      {
        statusText.Text = error;
        return;
      }

      _running = true;
      _cancelRequested = false;
      outputEditor.Text = string.Empty;
      statusText.Text = "正在运行…";
      RefreshActions();

      string result = null;
      Exception failure = null;
      using var cancellation = new CancellationTokenSource();
      _runCancellation = cancellation;
      try
      {
        _completion = _script is ICancellableScript script
          ? script.ExecuteAsync(_connection, cancellation.Token)
          : ExecutePromise(_script.Execute(_connection), cancellation.Token);
        RefreshActions();
        result = await _completion.ConfigureAwait(false);
      }
      catch (Exception ex)
      {
        failure = ex;
      }
      finally
      {
        await Dispatcher.InvokeAsync(() => CompleteRun(result, failure));
      }
    }

    private static async Task<string> ExecutePromise(IPromise<string> promise, CancellationToken cancellation)
    {
      var result = promise.ToTask().WaitAsync(cancellation);
      using var registration = cancellation.Register(promise.Cancel);
      return await result.ConfigureAwait(false);
    }

    private void CompleteRun(string result, Exception failure)
    {
      _runCancellation = null;
      _completion = null;
      _running = false;
      if (_closed)
      {
        ReleaseConnection(_connection);
        _connection = null;
        return;
      }

      if (_cancelRequested || failure is OperationCanceledException)
      {
        statusText.Text = "已取消等待脚本结果。";
      }
      else if (failure != null)
      {
        statusText.Text = "脚本运行失败。";
        outputEditor.Text = failure.ToString();
      }
      else
      {
        statusText.Text = "脚本运行完成。";
        outputEditor.Text = result ?? string.Empty;
      }
      RefreshActions();
    }

    private void RequestCancellation()
    {
      if (_runCancellation == null || _completion?.IsCompleted == true || _cancelRequested)
        return;

      _cancelRequested = true;
      try
      {
        _runCancellation.Cancel();
        if (!_closed)
          statusText.Text = "正在取消…";
      }
      catch (Exception ex)
      {
        _cancelRequested = false;
        if (!_closed)
          statusText.Text = "无法取消脚本。" + ex.Message;
      }
      if (!_closed)
        RefreshActions();
    }

    private void RefreshActions()
    {
      connectionButton.Content = _connecting ? "正在连接…" : _connectionData?.ConnectionName ?? "选择连接…";
      connectionButton.IsEnabled = !_connecting && !_running;
      parameters.IsEnabled = !_running;
      outputEditor.IsReadOnly = _running;
      runButton.Content = _running ? "取消(_R)" : "运行(_R)";
      runButton.SetResourceReference(StyleProperty, _running ? "WorkspaceStopButton" : "WorkspacePrimaryButton");
      runButton.IsEnabled = _running ? _completion != null && !_cancelRequested
        : _connection != null && _script != null && !_connecting;
      UpdateSave();
    }

    private void Output_TextChanged(object sender, EventArgs e) => UpdateSave();

    private void UpdateSave()
    {
      if (saveButton == null || outputEditor == null)
        return;

      saveMenuItem.IsEnabled = saveButton.IsEnabled = !_running && outputEditor.Document is { TextLength: > 0 };
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
      try
      {
        var dialog = new SaveFileDialog
        {
          Title = "保存脚本输出",
          Filter = "文本文件（.txt）|*.txt|SQL 脚本（.sql）|*.sql|所有文件|*.*",
          DefaultExt = ".txt",
          FileName = "脚本输出"
        };
        if (dialog.ShowDialog(this) == true)
        {
          SaveOutput(dialog.FileName);
          statusText.Text = "已保存脚本输出。";
        }
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void SaveOutput(string path) => File.WriteAllText(path, outputEditor.Text, Encoding.UTF8);

    private void OtherScripts_Click(object sender, RoutedEventArgs e)
    {
      try { Open(ModalWindow.OwnerHandle(this)); }
      catch (Exception ex) { Utils.HandleError(ex); }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosed(EventArgs e)
    {
      _closed = true;
      _loginVersion++;
      RequestCancellation();
      if (!_running)
      {
        ReleaseConnection(_connection);
        _connection = null;
      }
      base.OnClosed(e);
    }

    private static void ReleaseConnection(IAsyncConnection connection)
    {
      if (connection is not IDisposable disposable)
        return;

      try { disposable.Dispose(); }
      catch (Exception ex) { Utils.Logger?.LogError(ex, "无法释放脚本连接。"); }
    }
  }
}
