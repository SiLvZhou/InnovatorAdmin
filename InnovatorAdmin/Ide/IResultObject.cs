using ICSharpCode.AvalonEdit.Document;
using System.Data;

namespace InnovatorAdmin
{
  public interface IResultObject
  {
    OutputType PreferredMode { get; }
    int ItemCount { get; }
    ITextSource GetTextSource();
    DataSet GetDataSet();
    string Title { get; }
    string Html { get; }
  }
}
