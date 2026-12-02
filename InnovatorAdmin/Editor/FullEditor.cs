using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using ICSharpCode.AvalonEdit.Search;
using ICSharpCode.AvalonEdit.Utils;
using System;
using System.Collections.Generic;
using System.Data;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace InnovatorAdmin.Editor
{
  public partial class FullEditor : UserControl, IDisposable
  {

    private enum FindReplaceState
    {
      None,
      Find,
      Replace
    }

    public event EventHandler<RunRequestedEventArgs> RunRequested;
    public event EventHandler<SelectionChangedEventArgs> SelectionChanged;

    private TextDocument _currentDoc;
    private SearchResultBackgroundRenderer _renderer;
    private ISearchStrategy _strategy;
    private SearchMode _mode = SearchMode.Normal;
    private FindReplaceState _findReplaceMode;
    public event EventHandler TextChanged;

    public Action<IResultObject> FindAllAction { get; set; }
    public IList<VisualLineElementGenerator> ElementGenerators
    {
      get { return editor.ElementGenerators; }
    }
    public IEditorHelper Helper
    {
      get { return editor.Helper; }
      set { editor.Helper = value; }
    }
    public TextEditor Editor { get { return editor.Editor; } }
    public TextDocument Document
    {
      get { return editor.Document; }
      set { editor.Document = value; }
    }
    public bool ReadOnly
    {
      get { return editor.ReadOnly; }
      set { editor.ReadOnly = value; }
    }
    public string Text
    {
      get { return editor.Text; }
      set { editor.Text = value; }
    }

    private FindReplaceState FindReplaceMode
    {
      get => _findReplaceMode;
      set
      {
        if (_currentDoc != null)
        {
          _currentDoc.TextChanged -= new EventHandler(this.textArea_Document_TextChanged);
        }

        _findReplaceMode = value;
        btnFindAll.Visibility = FindAllAction == null ? Visibility.Collapsed : Visibility.Visible;
        findReplacePanel.Visibility = value == FindReplaceState.None ? Visibility.Collapsed : Visibility.Visible;
        replaceRow.Visibility = value == FindReplaceState.Replace ? Visibility.Visible : Visibility.Collapsed;

        if (value == FindReplaceState.None)
        {
          _currentDoc = null;
          editor.Focus();
          _renderer.CurrentResults.Clear();
          Editor.TextArea.TextView.InvalidateLayer(KnownLayer.Selection);
        }
        else
        {
          _currentDoc = editor.Document;
          if (_currentDoc != null)
          {
            _currentDoc.TextChanged += new EventHandler(this.textArea_Document_TextChanged);
            this.DoSearch(false);
          }

          SearchMode newMode;
          if (Enum.TryParse<SearchMode>(Properties.Settings.Default.FindReplace_LastMode, out newMode))
          {
            SetMode(newMode);
          }

          txtFind.Focus();
          var selection = editor.Editor.SelectedText;
          if (!string.IsNullOrEmpty(selection))
          {
            txtFind.Text = selection;
            txtFind.Editor.SelectionStart = 0;
            txtFind.Editor.SelectionLength = selection.Length;
          }
        }
      }
    }

    public FullEditor()
    {
      InitializeComponent();

      _renderer = new SearchResultBackgroundRenderer();
      editor.Editor.TextArea.TextView.BackgroundRenderers.Add(_renderer);
      editor.FileOpening += async (_, e) =>
      {
        try { await OpenFile(e.Path); }
        catch (Exception ex) { Utils.HandleError(ex); }
      };

      Editor.DocumentChanged += textArea_DocumentChanged;
      editor.RunRequested += editor_RunRequested;
      editor.SelectionChanged += editor_SelectionChanged;
      editor.TextChanged += editor_TextChanged;

      txtFind.SingleLine = true;
      txtFind.TextChanged += txtFind_TextChanged;
      txtFind.RunRequested += txtFind_RunRequested;
      txtReplace.SingleLine = true;
      txtReplace.RunRequested += txtReplace_RunRequested;

      findReplacePanel.Visibility = Visibility.Collapsed;
    }

    public void NewFile()
    {
      Document.FileName = string.Empty;
      Document.Text = string.Empty;
    }

    public async Task OpenFile(string path)
    {
      Document.FileName = path;
      using (var stream = File.OpenRead(path))
      {
        await OpenFile(stream);
      }
    }

    public async Task OpenFile(Stream stream)
    {
      var rope = new Rope<char>();
      using (var reader = new StreamReader(stream))
      using (var writer = new Editor.RopeWriter(rope))
      {
        await reader.CopyToAsync(writer);
      }
      Document.Replace(0, Document.TextLength, new RopeTextSource(rope));
    }

    public async Task<bool> Save(bool forceFilePrompt)
    {
      if (forceFilePrompt || string.IsNullOrWhiteSpace(Document.FileName))
      {
        var dialog = new Microsoft.Win32.SaveFileDialog { Title = "保存文档" };
        if (dialog.ShowDialog(Window.GetWindow(this)) != true)
          return false;
        Document.FileName = dialog.FileName;
      }

      using (var stream = new FileStream(Document.FileName, FileMode.Create, FileAccess.Write))
      using (var writer = new StreamWriter(stream))
      using (var reader = Document.CreateReader())
      {
        await reader.CopyToAsync(writer);
      }
      return true;
    }

    public void Find()
    {
      FindReplaceMode = FindReplaceState.Find;
    }
    public void Replace()
    {
      if (!ReadOnly)
        FindReplaceMode = FindReplaceState.Replace;
    }

    private void textArea_Document_TextChanged(object sender, EventArgs e)
    {
      this.DoSearch(false);
    }

    private void textArea_DocumentChanged(object sender, EventArgs e)
    {
      if (FindReplaceMode == FindReplaceState.None)
        return;
      if (_currentDoc != null)
      {
        _currentDoc.TextChanged -= new EventHandler(this.textArea_Document_TextChanged);
      }
      _currentDoc = editor.Document;
      if (_currentDoc != null)
      {
        _currentDoc.TextChanged += new EventHandler(this.textArea_Document_TextChanged);
        this.DoSearch(false);
      }
    }

    public void CleanUndoStack()
    {
      Document.UndoStack.ClearAll();
    }
    public void CollapseAll() { editor.CollapseAll(); }
    public void ReplaceSelectionSegments(Func<string, string> insert) { editor.ReplaceSelectionSegments(insert); }
    public void MoveLineDown() { editor.MoveLineDown(); }
    public void MoveLineUp() { editor.MoveLineUp(); }
    public void TransformLowercase() { editor.TransformLowercase(); }
    public void TransformUppercase() { editor.TransformUppercase(); }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
      base.OnPreviewKeyDown(e);
      if (e.Handled)
        return;

      var modifiers = e.KeyboardDevice.Modifiers;
      if (e.Key == Key.F && modifiers == ModifierKeys.Control)
        Find();
      else if (e.Key == Key.H && modifiers == ModifierKeys.Control && !ReadOnly)
        Replace();
      else if (e.Key == Key.F3 && modifiers == ModifierKeys.Shift)
        FindPrevious();
      else if (e.Key == Key.F3 && modifiers == ModifierKeys.None)
        FindNext();
      else if (e.Key == Key.Escape && FindReplaceMode != FindReplaceState.None
        && (txtFind.IsKeyboardFocusWithin || txtReplace.IsKeyboardFocusWithin))
        FindReplaceMode = FindReplaceState.None;
      else
        return;
      e.Handled = true;
    }

    void txtReplace_RunRequested(object sender, RunRequestedEventArgs e)
    {
      ReplaceNext();
    }

    void txtFind_TextChanged(object sender, EventArgs e)
    {
      UpdateSearch();
    }

    void txtFind_RunRequested(object sender, RunRequestedEventArgs e)
    {
      FindNext();
    }

    void editor_RunRequested(object sender, RunRequestedEventArgs e)
    {
      if (RunRequested != null)
        RunRequested.Invoke(this, e);
    }

    void editor_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
      if (SelectionChanged != null)
        SelectionChanged.Invoke(this, e);
    }

    void editor_TextChanged(object sender, EventArgs e)
    {
      TextChanged?.Invoke(this, e);
    }

    private TextSegment GetSelectionSegment()
    {
      if (editor.Editor.SelectionLength < 1) return null;
      var segment = editor.Editor.TextArea.Selection.Segments.First();
      return _renderer.CurrentResults.FirstOrDefault(s => s.StartOffset == segment.StartOffset && s.EndOffset == segment.EndOffset);
    }

    public void FindNext()
    {
      var currResult = GetSelectionSegment();
      var searchResult = currResult != null
        ? _renderer.CurrentResults.GetNextSegment(currResult)
        : _renderer.CurrentResults.FindFirstSegmentWithStartAfter(editor.Editor.TextArea.Caret.Offset + 1);
      if (searchResult == null)
      {
        searchResult = _renderer.CurrentResults.FirstSegment;
      }
      if (searchResult != null)
      {
        this.SelectResult(searchResult);
      }
    }

    public void FindPrevious()
    {
      var currResult = GetSelectionSegment();
      var searchResult = currResult != null
        ? _renderer.CurrentResults.GetPreviousSegment(currResult)
        : _renderer.CurrentResults.FindFirstSegmentWithStartAfter(editor.Editor.TextArea.Caret.Offset + 1);
      if (searchResult == null)
      {
        searchResult = _renderer.CurrentResults.LastSegment;
      }
      if (searchResult != null)
      {
        this.SelectResult(searchResult);
      }
    }

    private void ReplaceNext()
    {
      var searchResult = _renderer.CurrentResults.FindFirstSegmentWithStartAfter(editor.Editor.TextArea.Caret.Offset) as ISearchResult;
      if (searchResult == null)
      {
        searchResult = _renderer.CurrentResults.FirstSegment as ISearchResult;
      }
      if (searchResult != null)
      {
        var newText = ReplacementText(searchResult);
        _currentDoc.Replace(searchResult, newText);
        this.SelectResult(new TextSegment() { StartOffset = searchResult.Offset, Length = newText.Length });
        _renderer.CurrentResults.Remove((TextSegment)searchResult);
      }
    }

    private string ReplacementText(ISearchResult result)
    {
      var replacement = txtReplace.Text;
      if (_mode == SearchMode.Extended || _mode == SearchMode.RegEx)
        replacement = StringHelper.StringFromCSharpLiteral(replacement);
      return result.ReplaceWith(replacement);
    }

    private void ReplaceAll()
    {
      using (_currentDoc.RunUpdate())
      {
        var offset = 0;
        string newText;
        foreach (var result in _renderer.CurrentResults.OfType<ISearchResult>().ToList())
        {
          newText = ReplacementText(result);
          _currentDoc.Replace(result.Offset + offset, result.Length, newText);
          offset += newText.Length - result.Length;
        }
      }
      _renderer.CurrentResults.Clear();
      editor.Editor.SelectionLength = 0;
    }

    private void UpdateSearch()
    {
      try
      {
        this._strategy = SearchFactory.Create(txtFind.Text ?? ""
          , !mniMatchCase.IsChecked, false, _mode);
        this.DoSearch(true);
      }
      catch (SearchPatternException)
      {
        // Eat any regex parse errors
      }
    }

    private void DoSearch(bool changeSelection)
    {
      if (_currentDoc == null || _strategy == null)
        return;

      _renderer.CurrentResults.Clear();
      if (!string.IsNullOrEmpty(txtFind.Text))
      {
        var offset = editor.Editor.TextArea.Caret.Offset;
        if (changeSelection)
          editor.Editor.TextArea.ClearSelection();

        foreach (var searchResult in _strategy.FindAll(_currentDoc, 0
          , _currentDoc.TextLength).OfType<TextSegment>())
        {
          if (changeSelection && searchResult.StartOffset >= offset)
          {
            this.SelectResult(searchResult);
            changeSelection = false;
          }
          _renderer.CurrentResults.Add(searchResult);
        }
      }
      editor.Editor.TextArea.TextView.InvalidateLayer(KnownLayer.Selection);
    }

    private void SelectResult(ISegment result)
    {
      editor.Editor.TextArea.Caret.Offset = result.Offset;
      editor.Editor.TextArea.Selection = Selection.Create(editor.Editor.TextArea, result.Offset, result.EndOffset);
      editor.Editor.TextArea.Caret.BringCaretToView();
      editor.Editor.TextArea.Caret.Show();
    }


    private void mniNormal_Click(object sender, EventArgs e)
    {
      SetMode(SearchMode.Normal);
    }

    private void mniExtended_Click(object sender, EventArgs e)
    {
      SetMode(SearchMode.Extended);
    }

    private void mniRegex_Click(object sender, EventArgs e)
    {
      SetMode(SearchMode.RegEx);
    }

    private void mniXpath_Click(object sender, EventArgs e)
    {
      SetMode(SearchMode.XPath);
    }

    private void SetMode(SearchMode mode)
    {
      mniNormal.IsChecked = mode == SearchMode.Normal;
      mniExtended.IsChecked = mode == SearchMode.Extended;
      mniRegex.IsChecked = mode == SearchMode.RegEx;
      mniXpath.IsChecked = mode == SearchMode.XPath;
      txtFind.Helper = mode switch
      {
        SearchMode.Extended => new StringLiteralHelper(),
        SearchMode.RegEx => new RegexHelper(),
        _ => null
      };
      txtReplace.Helper = mode switch
      {
        SearchMode.Extended => new StringLiteralHelper(),
        SearchMode.RegEx => new RegexReplacementHelper(),
        _ => null
      };
      _mode = mode;
      UpdateSearch();
    }

    private void btnFind_Click(object sender, EventArgs e)
    {
      try
      {
        FindNext();
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void btnReplaceNext_Click(object sender, EventArgs e)
    {
      try
      {
        ReplaceNext();
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void btnReplaceAll_Click(object sender, EventArgs e)
    {
      try
      {
        ReplaceAll();
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void btnClose_Click(object sender, EventArgs e)
    {
      try
      {
        FindReplaceMode = FindReplaceState.None;
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private class FindReplaceResult : IResultObject
    {
      private ITextSource _text;
      private DataSet _set;

      public FindReplaceResult(IDocument doc, IEnumerable<ISearchResult> results, Func<int, string> nameGetter)
      {
        var rope = new ICSharpCode.AvalonEdit.Utils.Rope<char>();
        var table = new DataTable();
        table.BeginLoadData();

        if (!results.Any())
          return;

        var regexResult = results.First() as SearchResult;
        if (regexResult == null)
        {
          table.Columns.Add("$0", typeof(string));
        }
        else
        {
          var i = 0;
          foreach (var group in regexResult.Data.Groups.OfType<Group>())
          {
            table.Columns.Add(nameGetter(i), typeof(string));
            i++;
          }
        }

        foreach (var result in results)
        {
          rope.AddRange(doc.GetText(result) + Environment.NewLine);

          regexResult = result as SearchResult;
          if (regexResult == null)
          {
            table.Rows.Add(doc.GetText(result));
          }
          else
          {
            table.Rows.Add(regexResult.Data.Groups.OfType<Group>().Select(g => g.Value).ToArray());
          }
        }

        table.EndLoadData();
        _set = new DataSet();
        _set.Tables.Add(table);
        _text = new RopeTextSource(rope);
      }

      public OutputType PreferredMode
      {
        get { return OutputType.Table; }
      }

      public int ItemCount
      {
        get { return _set == null ? 0 : _set.Tables[0].Rows.Count; }
      }

      public ITextSource GetTextSource()
      {
        return _text;
      }

      public System.Data.DataSet GetDataSet()
      {
        return _set;
      }

      public string Title
      {
        get { return "匹配项"; }
      }

      public string Html
      {
        get { return string.Empty; }
      }
    }

    private void btnOptions_Click(object sender, EventArgs e)
    {
      btnOptions.ContextMenu.PlacementTarget = btnOptions;
      btnOptions.ContextMenu.IsOpen = true;
    }

    private void SearchMode_Click(object sender, RoutedEventArgs e)
    {
      UpdateSearch();
    }

    public void Dispose()
    {
      if (_currentDoc != null)
        _currentDoc.TextChanged -= textArea_Document_TextChanged;
      Editor.DocumentChanged -= textArea_DocumentChanged;
      editor.Dispose();
      txtFind.Dispose();
      txtReplace.Dispose();
    }

    private void btnFindAll_Click(object sender, EventArgs e)
    {
      try
      {
        if (FindAllAction != null && _renderer.CurrentResults.Any())
        {
          var regexStrategy = _strategy as RegexSearchStrategy;
          Func<int, string> nameGetter;
          if (regexStrategy == null)
            nameGetter = i => string.Format("${0}", i);
          else
            nameGetter = i => string.IsNullOrEmpty(regexStrategy.Regex.GroupNameFromNumber(i))
              ? string.Format("${0}", i)
              : regexStrategy.Regex.GroupNameFromNumber(i);
          var result = new FindReplaceResult(_currentDoc, _renderer.CurrentResults.OfType<ISearchResult>(), nameGetter);
          FindAllAction.Invoke(result);
        }
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

  }
}
