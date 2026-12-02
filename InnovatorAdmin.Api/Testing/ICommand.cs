namespace InnovatorAdmin.Testing
{
  /// <summary>
  /// Command which can occur during initialization, cleanup, or a test
  /// </summary>
  public interface ICommand : ITestCommand
  {
    /// <summary>
    /// Comment preceding the command in the script
    /// </summary>
    string Comment { get; }
  }
}
