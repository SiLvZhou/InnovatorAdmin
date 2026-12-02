using ICSharpCode.AvalonEdit.Utils;
using System.IO;
using System.Text;

namespace InnovatorAdmin.Editor
{
  public class RopeWriter : TextWriter
  {
    private Encoding _encoding;
    private Rope<char> _rope;

    public Rope<char> Rope
    {
      get { return _rope; }
    }
    public override Encoding Encoding
    {
      get
      {
        if (_encoding == null)
        {
          _encoding = new UnicodeEncoding(false, false);
        }
        return _encoding;
      }
    }

    public RopeWriter()
    {
      _rope = new Rope<char>();
    }
    public RopeWriter(Rope<char> rope)
    {
      _rope = rope;
    }

    public override void Write(char value)
    {
      _rope.Add(value);
    }

    public override void Write(char[] buffer, int index, int count)
    {
      _rope.AddRange(buffer, index, count);
    }

    public override void Write(string value)
    {
      _rope.AddText(value);
    }
  }
}
