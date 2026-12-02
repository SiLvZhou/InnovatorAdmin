namespace InnovatorAdmin
{
  public interface IWizardStep
  {
    void Configure(IWizard wizard);
    void GoNext();
  }
}
