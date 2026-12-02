using ICSharpCode.AvalonEdit.CodeCompletion;

namespace InnovatorAdmin.Editor
{
  public interface IMutableCompletionData : ICompletionData
  {
    new string Text { get; set; }
    new object Description { get; set; }
  }
}
