using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace InnovatorAdmin.Dialog
{
  internal static class ModalWindow
  {
    private const uint RootAncestor = 2;

    [DllImport("user32.dll")]
    private static extern IntPtr GetAncestor(IntPtr window, uint flags);

    internal static IntPtr OwnerHandle(Visual visual)
    {
      if (Window.GetWindow(visual) is Window window)
        return new WindowInteropHelper(window).Handle;

      // An ElementHost provides a child HWND. Use the containing top-level window for modality.
      return PresentationSource.FromVisual(visual) is HwndSource source
        ? GetAncestor(source.Handle, RootAncestor)
        : IntPtr.Zero;
    }

    internal static bool? Show(Window dialog, IntPtr owner)
    {
      if (owner != IntPtr.Zero)
        new WindowInteropHelper(dialog).Owner = owner;

      return dialog.ShowDialog();
    }
  }
}
