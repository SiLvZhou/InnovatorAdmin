using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using DrawingRectangle = System.Drawing.Rectangle;

namespace InnovatorAdmin.Dialog
{
  internal static class WindowPlacement
  {
    internal static bool TryGetBounds(Window window, out DrawingRectangle bounds)
    {
      var handle = new WindowInteropHelper(window).Handle;
      if (handle != IntPtr.Zero && GetWindowRect(new HandleRef(window, handle), out var rect))
      {
        bounds = DrawingRectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
        return true;
      }

      bounds = DrawingRectangle.Empty;
      return false;
    }

    internal static void Restore(Window window, DrawingRectangle bounds, int minimumSize)
    {
      var handle = new WindowInteropHelper(window).Handle;
      if (handle == IntPtr.Zero || bounds.Width < minimumSize || bounds.Height < minimumSize)
        return;

      var requested = new NativeRectangle
      {
        Left = bounds.Left, Top = bounds.Top, Right = bounds.Right, Bottom = bounds.Bottom
      };
      var monitor = MonitorFromRect(ref requested, 0);
      var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
      if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info))
        return;

      var width = Math.Min(bounds.Width, info.Work.Right - info.Work.Left);
      var height = Math.Min(bounds.Height, info.Work.Bottom - info.Work.Top);
      var left = Math.Clamp(bounds.Left, info.Work.Left, info.Work.Right - width);
      var top = Math.Clamp(bounds.Top, info.Work.Top, info.Work.Bottom - height);
      SetWindowPos(new HandleRef(window, handle), IntPtr.Zero, left, top, width, height,
        SetWindowPositionOptions.NoZOrder | SetWindowPositionOptions.NoActivate);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(HandleRef window, out NativeRectangle rect);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(HandleRef window, IntPtr insertAfter, int x, int y,
      int width, int height, SetWindowPositionOptions options);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromRect(ref NativeRectangle rectangle, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    [Flags]
    private enum SetWindowPositionOptions : uint
    {
      NoZOrder = 0x0004,
      NoActivate = 0x0010
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativeRectangle
    {
      internal int Left;
      internal int Top;
      internal int Right;
      internal int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
      internal int Size;
      internal NativeRectangle Screen;
      internal NativeRectangle Work;
      internal uint Flags;
    }
  }
}
