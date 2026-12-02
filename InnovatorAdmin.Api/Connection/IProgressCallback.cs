namespace InnovatorAdmin
{
  public interface IProgressCallback
  {
    void ReportProgress(int currentStep, int totalSteps);
  }
}
