using System.Windows.Controls;

namespace InnovatorAdmin.Controls
{
  public partial class InstallOptions : UserControl, IWizardStep
  {
    private IWizard _wizard;

    public InstallOptions()
    {
      InitializeComponent();
    }

    public void Configure(IWizard wizard)
    {
      _wizard = wizard;
      wizard.Message = "配置安装选项";
      wizard.NextEnabled = true;
    }

    public void GoNext()
    {
      var wizard = _wizard;
      wizard.GoToStep(new ConnectionSelection
      {
        MultiSelect = true,
        NextLabel = "安装(&I)",
        GoNextAction = () => wizard.GoToStep(new InstallProgress())
      });
    }
  }
}
