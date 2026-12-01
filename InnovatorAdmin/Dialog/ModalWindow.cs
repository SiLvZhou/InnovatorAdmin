using System;
using System.Windows;
using System.Windows.Interop;

namespace InnovatorAdmin.Dialog
{
  internal static class ModalWindow
  {
    internal static bool? Show(Window dialog, IntPtr owner)
    {
      if (owner != IntPtr.Zero)
        new WindowInteropHelper(dialog).Owner = owner;

      return dialog.ShowDialog();
    }
  }
}
