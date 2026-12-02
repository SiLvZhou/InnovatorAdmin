using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace InnovatorAdmin.Controls
{
  public partial class Welcome : UserControl, IWizardStep
  {
    private IWizard _wizard;
    private Window _hostWindow;
    private bool _motionRunning;

    public Welcome()
    {
      InitializeComponent();
      Loaded += Welcome_Loaded;
      Unloaded += Welcome_Unloaded;
      IsVisibleChanged += (_, _) => UpdateMotion();
    }

    private void Welcome_Loaded(object sender, RoutedEventArgs e)
    {
      _hostWindow = Window.GetWindow(this);
      if (_hostWindow != null)
        _hostWindow.StateChanged += HostWindow_StateChanged;
      SystemParameters.StaticPropertyChanged += SystemParameters_Changed;
      Properties.Settings.Default.PropertyChanged += MotionSettings_Changed;
      UpdateMotion();
    }

    private void Welcome_Unloaded(object sender, RoutedEventArgs e)
    {
      if (_hostWindow != null)
        _hostWindow.StateChanged -= HostWindow_StateChanged;
      _hostWindow = null;
      SystemParameters.StaticPropertyChanged -= SystemParameters_Changed;
      Properties.Settings.Default.PropertyChanged -= MotionSettings_Changed;
      StopMotion();
    }

    private void HostWindow_StateChanged(object sender, EventArgs e) => UpdateMotion();

    private void SystemParameters_Changed(object sender, PropertyChangedEventArgs e)
    {
      if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation) || e.PropertyName == nameof(SystemParameters.HighContrast))
        RefreshMotionOnDispatcher();
    }

    private void MotionSettings_Changed(object sender, PropertyChangedEventArgs e)
    {
      if (e.PropertyName == nameof(Properties.Settings.ReduceWelcomeMotion))
        RefreshMotionOnDispatcher();
    }

    private void RefreshMotionOnDispatcher()
    {
      if (Dispatcher.CheckAccess())
        UpdateMotion();
      else
        Dispatcher.InvokeAsync(UpdateMotion);
    }

    private void ReduceMotion_Changed(object sender, RoutedEventArgs e)
    {
      if (IsLoaded)
        Run(() => WorkspaceMotion.SetReduced(reduceMotion.IsChecked == true));
    }

    private void UpdateMotion()
    {
      var reduce = Properties.Settings.Default.ReduceWelcomeMotion;
      reduceMotion.IsChecked = reduce;

      if (!WorkspaceMotion.IsEnabled || !IsLoaded || !IsVisible || _hostWindow?.WindowState == WindowState.Minimized)
      {
        StopMotion();
        return;
      }

      if (_motionRunning)
        return;

      _motionRunning = true;
      StartDrift(auroraDrift, TranslateTransform.XProperty, 66, 9, reverse: true);
      StartDrift(gridDrift, TranslateTransform.XProperty, 24, 11, reverse: false);
      StartDrift(gridDrift, TranslateTransform.YProperty, 24, 11, reverse: false);
      StartDrift(packageDrift, TranslateTransform.YProperty, -5, 3.5, reverse: true);
      StartDrift(particleDrift, TranslateTransform.YProperty, 10, 5, reverse: true);
      StartDrift(particleDrift, TranslateTransform.XProperty, -9, 7, reverse: true);
    }

    private static void StartDrift(TranslateTransform transform, DependencyProperty axis, double to,
      double seconds, bool reverse)
    {
      var animation = new DoubleAnimation(0, to, TimeSpan.FromSeconds(seconds))
      {
        RepeatBehavior = RepeatBehavior.Forever,
        AutoReverse = reverse
      };
      if (reverse)
        animation.EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut };

      transform.BeginAnimation(axis, animation);
    }

    private void StopMotion()
    {
      if (!_motionRunning)
        return;

      _motionRunning = false;
      auroraDrift.BeginAnimation(TranslateTransform.XProperty, null);
      gridDrift.BeginAnimation(TranslateTransform.XProperty, null);
      gridDrift.BeginAnimation(TranslateTransform.YProperty, null);
      packageDrift.BeginAnimation(TranslateTransform.YProperty, null);
      particleDrift.BeginAnimation(TranslateTransform.XProperty, null);
      particleDrift.BeginAnimation(TranslateTransform.YProperty, null);

      foreach (var button in new[] { installButton, createButton, compareButton, studioButton, scriptsButton })
      {
        if (GetCardContent(button)?.RenderTransform is TranslateTransform offset)
          ResetOffset(offset, false);
      }
    }

    private void Card_MouseMove(object sender, MouseEventArgs e)
    {
      if (!_motionRunning || sender is not Button button || button.ActualWidth <= 0 || button.ActualHeight <= 0
        || GetCardContent(button) is not FrameworkElement content)
        return;

      if (content.RenderTransform is not TranslateTransform offset)
      {
        offset = new TranslateTransform();
        content.RenderTransform = offset;
      }
      else if (offset.HasAnimatedProperties)
      {
        ResetOffset(offset, false);
      }

      var position = e.GetPosition(button);
      offset.X = Math.Clamp(position.X / button.ActualWidth - 0.5, -0.5, 0.5) * 7;
      offset.Y = Math.Clamp(position.Y / button.ActualHeight - 0.5, -0.5, 0.5) * 5;
    }

    private void Card_MouseLeave(object sender, MouseEventArgs e)
    {
      if (sender is Button button && GetCardContent(button)?.RenderTransform is TranslateTransform offset)
        ResetOffset(offset, _motionRunning);
    }

    private static FrameworkElement GetCardContent(Button button)
      => button.Template?.FindName("buttonContent", button) as FrameworkElement;

    private static void ResetOffset(TranslateTransform offset, bool animate)
    {
      var x = offset.X;
      var y = offset.Y;
      offset.BeginAnimation(TranslateTransform.XProperty, null);
      offset.BeginAnimation(TranslateTransform.YProperty, null);
      offset.X = 0;
      offset.Y = 0;
      if (!animate)
        return;

      var duration = TimeSpan.FromMilliseconds(160);
      offset.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(x, 0, duration) { FillBehavior = FillBehavior.Stop });
      offset.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(y, 0, duration) { FillBehavior = FillBehavior.Stop });
    }

    public void Configure(IWizard wizard)
    {
      _wizard = wizard;
      wizard.Message = "请选择一项操作。";
      wizard.NextEnabled = false;
    }

    public void GoNext() => throw new NotSupportedException("请先选择一项操作。");

    private void Install_Click(object sender, RoutedEventArgs e) => Run(() => _wizard.GoToStep(new InstallSource()));
    private void Compare_Click(object sender, RoutedEventArgs e) => Run(() => _wizard.GoToStep(new CompareSelect()));

    private void Create_Click(object sender, RoutedEventArgs e) => Run(() =>
    {
      var wizard = _wizard;
      wizard.GoToStep(new ConnectionSelection
      {
        MultiSelect = false,
        GoNextAction = () => wizard.GoToStep(new ExportSelect())
      });
    });

    private void Studio_Click(object sender, RoutedEventArgs e) => Run(() => new EditorWindow().Show());
    private void Scripts_Click(object sender, RoutedEventArgs e) => Run(() =>
      Scripts.ScriptWindow.Open(Dialog.ModalWindow.OwnerHandle(this)));

    private static void Run(Action action)
    {
      try
      {
        action();
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }
  }
}
