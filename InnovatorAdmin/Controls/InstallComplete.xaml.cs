using Innovator.Client;
using System;
using System.Windows;
using System.Windows.Controls;

namespace InnovatorAdmin.Controls
{
  public partial class InstallComplete : UserControl, IWizardStep
  {
    public InstallComplete()
    {
      InitializeComponent();
    }

    public void Configure(IWizard wizard)
    {
      wizard.NextEnabled = false;
    }

    public void GoNext()
    {
    }

    private void ResetServerCache_Click(object sender, RoutedEventArgs e)
    {
      try
      {
        var dialog = new ConnectionEditorForm();
        if (Dialog.ModalWindow.Show(dialog, Dialog.ModalWindow.OwnerHandle(this)) == true)
        {
          foreach (var connection in dialog.SelectedConnections)
          {
            var arasConnection = connection.ArasLogin();
            arasConnection.Process(new Command("<Item/>").WithAction("ResetServerCache"));
          }
        }
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }
  }
}
