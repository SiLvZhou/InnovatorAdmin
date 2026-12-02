using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace InnovatorAdmin
{
  internal static class WorkspaceMotion
  {
    internal static bool IsEnabled => !Properties.Settings.Default.ReduceWelcomeMotion
      && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;

    internal static void SetReduced(bool reduce)
    {
      var settings = Properties.Settings.Default;
      if (settings.ReduceWelcomeMotion == reduce)
        return;

      settings.ReduceWelcomeMotion = reduce;
      settings.Save();
    }

    internal static void Enter(UIElement content, TranslateTransform offset = null, double x = 0, double y = 0)
    {
      Reset(content, offset);
      if (!IsEnabled)
        return;

      var duration = TimeSpan.FromMilliseconds(180);
      content.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0.72, 1, duration)
      {
        FillBehavior = FillBehavior.Stop
      });
      if (offset != null && x != 0)
        offset.BeginAnimation(TranslateTransform.XProperty, Slide(x, duration));
      if (offset != null && y != 0)
        offset.BeginAnimation(TranslateTransform.YProperty, Slide(y, duration));
    }

    internal static void Reset(UIElement content, TranslateTransform offset = null)
    {
      content.BeginAnimation(UIElement.OpacityProperty, null);
      offset?.BeginAnimation(TranslateTransform.XProperty, null);
      offset?.BeginAnimation(TranslateTransform.YProperty, null);
    }

    private static DoubleAnimation Slide(double from, TimeSpan duration) => new DoubleAnimation(from, 0, duration)
    {
      EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
      FillBehavior = FillBehavior.Stop
    };
  }
}
