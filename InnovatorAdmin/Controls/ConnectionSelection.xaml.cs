using Microsoft.Extensions.Logging;
using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace InnovatorAdmin.Controls
{
  public partial class ConnectionSelection : UserControl, IWizardStep
  {
    private IWizard _wizard;
    private bool _advancing;

    public bool MultiSelect
    {
      get { return connectionEditor.MultiSelect; }
      set { connectionEditor.MultiSelect = value; }
    }

    public Action GoNextAction { get; set; }
    internal Func<Task> GoNextAsyncAction { get; set; }
    internal string NextLabel { get; set; }

    public ConnectionSelection()
    {
      InitializeComponent();
    }

    public void Configure(IWizard wizard)
    {
      _wizard = wizard;
      connectionEditor.LoadConnectionLibrary(ConnectionManager.Current.Library);
      wizard.Message = "请选择要使用的连接";
      if (NextLabel != null)
        wizard.NextLabel = NextLabel;
      UpdateNext();
    }

    public async void GoNext()
    {
      if (_advancing)
        return;

      try
      {
        ConnectionManager.Current.Save();
        var selected = connectionEditor.SelectedConnections.ToArray();
        if (selected.Length == 0)
        {
          Dialog.MessageDialog.Show(resources.Messages.NoConnectionSelected, owner: Dialog.ModalWindow.OwnerHandle(this));
          return;
        }

        _advancing = true;
        connectionEditor.IsEnabled = false;
        UpdateNext();
        _wizard.ConnectionInfo = selected;
        _wizard.Connection = selected[0].ArasLogin();
        if (GoNextAsyncAction != null)
          await GoNextAsyncAction().ConfigureAwait(false);
        else
          GoNextAction?.Invoke();
      }
      catch (Exception ex)
      {
        Dispatcher.Invoke(() =>
        {
          if (PresentationSource.FromVisual(this) != null)
            Utils.HandleError(ex);
          else
            Utils.Logger.LogError(ex, null);
        });
      }
      finally
      {
        Dispatcher.Invoke(() =>
        {
          _advancing = false;
          connectionEditor.IsEnabled = true;
          if (PresentationSource.FromVisual(this) != null)
            UpdateNext();
        });
      }
    }

    private void UpdateNext()
    {
      if (_wizard != null)
        _wizard.NextEnabled = !_advancing && connectionEditor.SelectedConnections.Any();
    }

    private void ConnectionEditor_SelectionChanged(object sender, EventArgs e)
    {
      UpdateNext();
    }

    private void ConnectionEditor_ConnectionSelected(object sender, EventArgs e)
    {
      GoNext();
    }
  }
}
