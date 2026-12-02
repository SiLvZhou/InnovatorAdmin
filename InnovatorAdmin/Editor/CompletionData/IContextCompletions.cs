using ICSharpCode.AvalonEdit.CodeCompletion;

namespace InnovatorAdmin.Editor
{
  public interface IContextCompletions : ICompletionData
  {
    void SetContext(IEditorHelper parent, StudioTextEditor control);
  }
}
