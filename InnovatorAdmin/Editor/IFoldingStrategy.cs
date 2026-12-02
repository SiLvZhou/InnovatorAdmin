using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Folding;

namespace InnovatorAdmin.Editor
{
  public interface IFoldingStrategy
  {
    void UpdateFoldings(FoldingManager manager, TextDocument document);
  }
}
