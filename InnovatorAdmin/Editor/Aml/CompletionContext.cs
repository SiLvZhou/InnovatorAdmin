using ICSharpCode.AvalonEdit.CodeCompletion;
using System.Collections.Generic;
using System.Linq;

namespace InnovatorAdmin.Editor
{
  public class CompletionContext
  {
    public IEnumerable<ICompletionData> Items { get; set; }
    public bool IsXmlTag { get; set; }
    public int Overlap { get; set; }

    public CompletionContext()
    {
      Items = Enumerable.Empty<ICompletionData>();
      Overlap = 0;
    }
  }
}
