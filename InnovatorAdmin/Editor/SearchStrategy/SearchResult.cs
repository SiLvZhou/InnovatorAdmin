using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Search;
using System.Text.RegularExpressions;

namespace InnovatorAdmin.Editor
{
  public class SearchResult : TextSegment, ISearchResult, ISegment
  {
    public Match Data { get; set; }

    public string ReplaceWith(string replacement)
    {
      return this.Data.Result(replacement);
    }
  }
}
