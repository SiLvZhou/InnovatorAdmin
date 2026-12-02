using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace InnovatorAdmin.Dialog
{
  internal static class ModalWindow
  {
    internal static IntPtr OwnerHandle(Visual visual)
    {
      return Window.GetWindow(visual) is Window window
        ? new WindowInteropHelper(window).Handle
        : IntPtr.Zero;
    }

    internal static bool? Show(Window dialog, IntPtr owner)
    {
      if (owner != IntPtr.Zero)
        new WindowInteropHelper(dialog).Owner = owner;

      void EnterContent(object sender, EventArgs e)
      {
        dialog.ContentRendered -= EnterContent;
        var body = dialog.Template?.FindName("dialogBody", dialog) as UIElement ?? dialog.Content as UIElement;
        if (body != null)
          WorkspaceMotion.Enter(body);
      }

      dialog.ContentRendered += EnterContent;
      try
      {
        return dialog.ShowDialog();
      }
      finally
      {
        dialog.ContentRendered -= EnterContent;
      }
    }
  }
}
