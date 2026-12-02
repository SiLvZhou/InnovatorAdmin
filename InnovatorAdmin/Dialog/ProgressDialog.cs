using InnovatorAdmin.Controls;
using InnovatorAdmin.Dialog;
using System;
using System.Runtime.ExceptionServices;
using System.Threading.Tasks;
using System.Windows;

namespace InnovatorAdmin
{
  internal sealed class ProgressDialog : Window
  {
    private readonly ProgressView _progress = new ProgressView();
    private bool _pending = true;

    private ProgressDialog(string title)
    {
      Title = title;
      SetResourceReference(StyleProperty, "WorkspaceDialog");
      Width = 390;
      SizeToContent = SizeToContent.Height;
      ResizeMode = ResizeMode.NoResize;
      WindowStartupLocation = WindowStartupLocation.CenterOwner;
      ShowInTaskbar = false;
      Content = _progress;
      Closing += (_, args) => args.Cancel = _pending;
    }

    internal static void Display(IntPtr owner, string title, string message, Action<ProgressDialog> worker)
    {
      var dialog = new ProgressDialog(title);
      ExceptionDispatchInfo failure = null;
      dialog.Loaded += async (_, _) =>
      {
        dialog._progress.Start(message, indeterminate: true);
        try
        {
          await Task.Run(() => worker(dialog)).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
          failure = ExceptionDispatchInfo.Capture(ex);
        }
        finally
        {
          dialog.Dispatcher.Invoke(() =>
          {
            dialog._pending = false;
            dialog._progress.Stop();
            dialog.Close();
          });
        }
      };
      ModalWindow.Show(dialog, owner);
      failure?.Throw();
    }

    internal void SetProgress(int value, string message = null)
    {
      Dispatcher.Invoke(() => _progress.Report(value, message));
    }
  }
}
