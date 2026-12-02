using ICSharpCode.AvalonEdit.Highlighting;
using Innovator.Client;
using System.Linq;
using System.Windows.Documents;
using System.Windows.Media;

namespace InnovatorAdmin.Editor
{
  public class StringLiteralHelper : PlainTextEditorHelper
  {
    public override ICSharpCode.AvalonEdit.Highlighting.IHighlightingDefinition GetHighlighting()
    {
      return _highlighter;
    }

    public override void HandleTextEntered(StudioTextEditor control, string insertText)
    {
      switch (insertText)
      {
        case "\\":
          ShowCompletions(control);
          break;
      }
    }

    private static string[][] _completionInfo = new string[][] {
      new string[] { "\\", "反斜杠"},
      new string[] { "\'", "单引号"},
      new string[] { "\"", "双引号"},
      new string[] { "0", "空字符 (\\u0000)"},
      new string[] { "b", "退格（在字符组中） (\\u0008)"},
      new string[] { "t", "制表符 (\\u0009)"},
      new string[] { "r", "回车符 (\\u000d)"},
      new string[] { "v", "垂直制表符 (\\u000b)"},
      new string[] { "f", "换页符 (\\u000c)"},
      new string[] { "n", "换行符 (\\u000a)"},
      new string[] { "x", "十六进制代码（例如 '\\x20')"},
      new string[] { "u", "Unicode 十六进制代码（例如 '\\u0020')"},
      new string[] { "U", "Unicode 十六进制代码（例如 '\\U00000020')"},
    };

    public override Innovator.Client.IPromise<CompletionContext> ShowCompletions(StudioTextEditor control)
    {
      var length = control.Editor.Document.TextLength;
      var caret = control.Editor.CaretOffset;
      var data = new CompletionContext();

      if (caret > 0)
      {
        string[][] completions = null;
        if (control.Editor.Document.GetCharAt(caret - 1) == '\\')
          completions = _completionInfo;

        if (completions != null)
        {
          data.Items = completions
            .OrderBy(i => i[0].ToLowerInvariant())
            .ThenBy(i => i[1])
            .Select(i => new BasicCompletionData() {
              Content = GetSpan(new Run(i[0] + " "), new Run(i[1])
              {
                Foreground = Brushes.Gray
              }),
              Text = i[0],
              Action = () => i[0]
            });
        }
      }

      if (data.Items.Any())
      {
        var items = data.Items.ToArray();
        var contextItems = items.OfType<IContextCompletions>();
        foreach (var contextItem in contextItems)
        {
          contextItem.SetContext(this, control);
        }

        control.ShowCompletionWindow(items, data.Overlap);
      }

      return Promises.Resolved(data);
    }

    private static Span GetSpan(params Run[] runs)
    {
      var result = new Span();
      result.Inlines.AddRange(runs);
      return result;
    }

    internal static IHighlightingDefinition _highlighter;

    static StringLiteralHelper()
    {
      using (var stream = System.Reflection.Assembly.GetExecutingAssembly()
        .GetManifestResourceStream("InnovatorAdmin.resources.StringLiteral.xshd"))
      {
        using (var reader = new System.Xml.XmlTextReader(stream))
        {
          _highlighter =
              ICSharpCode.AvalonEdit.Highlighting.Xshd.HighlightingLoader.Load(reader,
              ICSharpCode.AvalonEdit.Highlighting.HighlightingManager.Instance);
        }
      }
    }

  }
}
