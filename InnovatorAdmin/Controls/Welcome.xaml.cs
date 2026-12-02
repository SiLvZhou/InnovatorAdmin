using System;
using System.Windows;
using System.Windows.Controls;

namespace InnovatorAdmin.Controls
{
  public partial class Welcome : UserControl, IWizardStep
  {
    private IWizard _wizard;

    public Welcome()
    {
      InitializeComponent();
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
