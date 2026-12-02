using ICSharpCode.AvalonEdit.Document;
using Innovator.Client;
using InnovatorAdmin.Connections;
using InnovatorAdmin.Controls;
using InnovatorAdmin.Editor;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Data;
using System.Diagnostics;
using DrawingColor = System.Drawing.Color;
using DrawingRectangle = System.Drawing.Rectangle;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Documents;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using System.Xml;

namespace InnovatorAdmin
{
  public partial class EditorWindow : Window
  {
    private const string GeneratedPage = "__GeneratedPage_";

    private readonly DispatcherTimer _clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly Dictionary<(Key, ModifierKeys), Action> _shortcuts = new();
    private FullEditor _activeEditor;
    private bool _allowRun = true;
    private bool _isModal;
    private bool _closed;
    private bool _started;
    private DrawingRectangle _normalBounds;
    private IPromise<IResultObject> _currentQuery;
    private SharedProxy _ownedProxy;
    private Editor.AmlLinkElementGenerator _linkGenerator;
    private bool _loadingConnection = false;
    private DataSet _outputSet;
    private bool _selectResultItems;
    private Action _finishResultSave;
    private bool _outputTextSet = false;
    private bool _panelCollapsed;
    private bool _splitVertically;
    private GridLength _catalogWidth = new GridLength(220);
    private Dictionary<string, QueryParameter> _paramCache = new Dictionary<string, QueryParameter>();
    private IEditorProxy _proxy;
    private IResultObject _result;
    private string _soapAction;
    private DateTime _start = DateTime.UtcNow;
    private readonly string _reportId = CreateReportId();
    private readonly HttpClient _webService = new HttpClient();
    private ConnectionType _oldConnType = ConnectionType.Innovator;
    private WebBrowser _browser;
    internal ConnectionData StartupConnection { get; set; }
    internal static IEnumerable<EditorWindow> OpenWindows =>
      Application.Current?.Windows.OfType<EditorWindow>() ?? Enumerable.Empty<EditorWindow>();

    private IntPtr Handle => new WindowInteropHelper(this).Handle;

    public bool AllowRun
    {
      get => _allowRun;
      set
      {
        _allowRun = value;
        UpdateRunControls();
        ArrangeEditorPanes(_splitVertically);
      }
    }
    public OutputType PreferredMode { get; set; }
    public IEditorProxy Proxy
    {
      get { return _proxy; }
      set { SetProxy(value); }
    }

    public string Script
    {
      get { return inputEditor.Text; }
      set { inputEditor.Text = value; }
    }
    public string SoapAction
    {
      get { return _soapAction; }
      set
      {
        _soapAction = value;
        if (_proxy != null) _proxy.Action = value;
        btnSoapAction.Content = (string.IsNullOrEmpty(value) ? "操作" : value) + " ▾";
      }
    }
    internal string ReportId => _reportId;

    private void SetConnectionColor(DrawingColor color)
    {
      connectionAccent.Background = new SolidColorBrush(Color.FromArgb(color.A, color.R, color.G, color.B));
      Icon = brandImage.Source = Logo.Tint(color);
    }

    public FullEditor InputEditor { get { return inputEditor; } }
    public FullEditor OutputEditor { get { return outputEditor; } }

    public EditorWindow()
    {
      InitializeComponent();

      Icon = brandImage.Source = Logo.Neutral;
      PreferredMode = OutputType.Any;
      mniReduceMotion.SetBinding(MenuItem.IsCheckedProperty, new Binding(nameof(Properties.Settings.ReduceWelcomeMotion))
      {
        Source = Properties.Settings.Default,
        Mode = BindingMode.OneWay
      });
      lblVersion.Text = $"v{Assembly.GetExecutingAssembly().GetName().Version}";
      lblVersion.ToolTip = $"本地报表端口 {Program.PortNumber}";
      tbcOutputView.Tag = false;
      tbcOutputView.SelectedItem = pgTools;
      progQuery.Visibility = Visibility.Collapsed;
      UpdateRunControls();

      _clock.Tick += _clock_Tick;
      _panelCollapsed = Properties.Settings.Default.EditorWindowPanelCollapsed;
      UpdatePanelCollapsed();
      ArrangeEditorPanes(Properties.Settings.Default.LastEditorSplitOrientation == "Vertical");

      _linkGenerator = new Editor.AmlLinkElementGenerator();
      _linkGenerator.AmlLinkClicked += _linkGenerator_AmlLinkClicked;
      inputEditor.SelectionChanged += inputEditor_SelectionChanged;
      inputEditor.RunRequested += inputEditor_RunRequested;
      inputEditor.FindAllAction = res => SetResult(res, 0);
      _activeEditor = inputEditor;
      inputEditor.GotKeyboardFocus += (_, _) => SetActiveEditor(inputEditor);
      outputEditor.GotKeyboardFocus += (_, _) => SetActiveEditor(outputEditor);
      SetActiveEditor(inputEditor);
      UpdateTitle(null);

      if (_recentDocs.Count < 1 && !string.IsNullOrEmpty(Properties.Settings.Default.RecentDocument))
      {
        foreach (var path in Properties.Settings.Default.RecentDocument.Split('|', StringSplitOptions.RemoveEmptyEntries))
          _recentDocs.Add(path);
      }
      UpdateRecentDocsMenuState();

      Loaded += EditorWindow_Loaded;
      LocationChanged += (_, _) => RememberBounds();
      SizeChanged += (_, _) => RememberBounds();

      BindCommand(btnEditConnections, Key.Q, ModifierKeys.Control, ChangeConnection);
      BindCommand(btnSoapAction, Key.M, ModifierKeys.Control, ChangeSoapAction);
      BindEditorCommand(mniNewDocument, Key.N, ModifierKeys.Control, c =>
      {
        c.NewFile();
        UpdateTitle(null);
      });
      BindCommand(mniNewWindow, Key.N, ModifierKeys.Control | ModifierKeys.Shift, () => NewWindow().Show());
      BindEditorCommand(mniOpen, Key.O, ModifierKeys.Control, ChooseFile);
      BindCommand(btnQuickOpen, null, ModifierKeys.None, () => ChooseFile(inputEditor));
      BindCommand(btnQuickSave, null, ModifierKeys.None, () => Save(inputEditor, false));
      BindCommand(btnQuickFormat, null, ModifierKeys.None, () => FormatEditor(inputEditor));
      BindCommand(btnQuickFind, null, ModifierKeys.None, () => inputEditor.Find());
      BindEditorCommand(mniSave, Key.S, ModifierKeys.Control, c => Save(c, false));
      BindEditorCommand(mniSaveAs, Key.S, ModifierKeys.Control | ModifierKeys.Shift, c => Save(c, true));
      BindEditorCommand(mniFind, null, c => c.Find());
      BindEditorCommand(mniFindNext, null, c => c.FindNext());
      BindEditorCommand(mniFindPrevious, null, c => c.FindPrevious());
      BindEditorCommand(mniReplace, null, c => c.Replace());
      BindEditorCommand(mniGoTo, Key.G, ModifierKeys.Control, c =>
      {
        var dialog = new InputBox
        {
          Title = "跳转到行",
          Message = $"行号（1 至 {c.Editor.LineCount}）："
        };
        if (Dialog.ModalWindow.Show(dialog, Handle) == true
          && int.TryParse(dialog.Value, out var line)
          && line >= 1
          && line <= c.Editor.LineCount)
        {
          var targetLine = c.Editor.TextArea.TextView.GetOrConstructVisualLine(c.Editor.Document.GetLineByNumber(line));
          var docHeight = c.Editor.TextArea.TextView.DocumentHeight;
          var winHeight = c.Editor.TextArea.TextView.ActualHeight;
          var target = Math.Min(docHeight, Math.Max(0, (int)(targetLine.VisualTop - (winHeight - targetLine.Height) / 2.0)));
          c.Editor.ScrollToVerticalOffset(target);
          c.Editor.TextArea.Caret.Line = line;
        }
      });
      BindEditorCommand(mniTidy, Key.T, ModifierKeys.Control, FormatEditor);
      BindEditorCommand(mniMinify, null, c => TransformSelection(c, c.Helper.Minify));
      BindEditorCommand(mniMd5Encode, null, c => c.ReplaceSelectionSegments(t => ConnectionDataExtensions.CalcMD5(t)));
      BindEditorCommand(mniBase64Encode, null, c => c.ReplaceSelectionSegments(t => Convert.ToBase64String(Encoding.UTF8.GetBytes(t))));
      BindEditorCommand(mniBase64Decode, null, c => c.ReplaceSelectionSegments(t => Encoding.UTF8.GetString(Convert.FromBase64String(t))));
      BindEditorCommand(mniDoubleToSingleQuotes, null, c => c.ReplaceSelectionSegments(t => t.Replace('"', '\'')));
      BindEditorCommand(mniSingleToDoubleQuotes, null, c => c.ReplaceSelectionSegments(t => t.Replace('\'', '"')));
      BindEditorCommand(mniUppercase, null, c => c.TransformUppercase());
      BindEditorCommand(mniLowercase, null, c => c.TransformLowercase());
      BindEditorCommand(mniMoveUpCurrentLine, null, c => c.MoveLineUp());
      BindEditorCommand(mniMoveDownCurrentLine, null, c => c.MoveLineDown());
      BindEditorCommand(mniToggleSingleLineComment, null, LineToggleComment);
      BindEditorCommand(mniSingleLineComment, Key.K, ModifierKeys.Control, LineComment);
      BindEditorCommand(mniSingleLineUncomment, Key.K, ModifierKeys.Control | ModifierKeys.Shift, LineUncomment);
      BindEditorCommand(mniBlockComment, Key.Q, ModifierKeys.Control | ModifierKeys.Shift, BlockComment);
      BindEditorCommand(mniBlockUncomment, null, BlockUncomment);
      BindEditorCommand(mniInsertNewGuid, null, c => c.ReplaceSelectionSegments(t => Guid.NewGuid().ToString("N").ToUpperInvariant()));
      BindEditorCommand(mniRefreshIntellisense, null, c =>
      {
        if (_proxy is ArasEditorProxy proxy)
          ArasMetadataProvider.Cached(proxy.Connection).Reset();
      });
      BindEditorCommand(mniXmlToEntity, null, c => c.ReplaceSelectionSegments(t =>
      {
        try
        {
          var sb = new System.Text.StringBuilder();
          var settings = new XmlWriterSettings();
          settings.Indent = false;
          settings.OmitXmlDeclaration = true;
          using (var strWriter = new StringWriter(sb))
          using (var writer = XmlWriter.Create(strWriter, settings))
          {
            writer.WriteStartElement("a");
            writer.WriteValue(t);
            writer.WriteEndElement();
          }
          return sb.ToString(3, sb.Length - 7);
        }
        catch (XmlException)
        {
          return t.Replace("<", "&lt;").Replace(">", "&gt;").Replace("&", "&amp;");
        }
      }));
      BindEditorCommand(mniEntityToXml, null, c => c.ReplaceSelectionSegments(t =>
      {
        try
        {
          var xml = "<a>" + t + "</a>";
          using (var strReader = new StringReader(xml))
          using (var reader = XmlReader.Create(strReader))
          {
            while (reader.Read())
            {
              if (reader.NodeType == XmlNodeType.Text)
              {
                return reader.Value;
              }
            }
          }
        }
        catch (XmlException)
        {
          return t.Replace("&lt;", "<").Replace("&gt;", ">").Replace("&amp;", "&");
        }
        return t;
      }));
      BindCommand(mniPreferences, null, () =>
      {
        new Dialog.SettingsDialog().ShowDialog(Handle);
      });
      BindCommand(horizontalSplitToolStripMenuItem, null, () => SaveSplitOrientation(false));
      BindCommand(verticalSplitToolStripMenuItem, null, () => SaveSplitOrientation(true));

      var installCommand = new UiCommand("安装包", "将元数据包导入 Innovator 实例")
        .WithIcon(new IconInfo("install-package", @"<DrawingGroup xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>
  <DrawingGroup.Children>
    <GeometryDrawing Brush='#00FFFFFF' Geometry='F1M16,16L0,16 0,0 16,0z' />
    <GeometryDrawing Brush='#FFF6F6F6' Geometry='F1M14.6045,7C14.4485,5.978 13.6535,5.123 12.5745,4.939 12.4305,4.917 12.2925,4.906 12.1635,4.906 11.5165,4.906 10.9605,5.147 10.5005,5.627 10.0425,5.147 9.4875,4.906 8.8385,4.906 8.7905,4.906 8.7355,4.916 8.6855,4.918L9.2505,4.354 4.9135,0 4.1075,0 0.000500000000000611,4.083 0.000500000000000611,4.622 1.8615,6.473 3.0005,5.345 3.0005,9 5.0005,9 5.0005,16 16.0005,16 16.0005,7z' />
    <GeometryDrawing Brush='#FFEFEFF0' Geometry='F1M11,14L14,14 14,9 11,9z M7,9L10,9 10,14 7,14z' />
    <GeometryDrawing Brush='#FF424242' Geometry='F1M14,14L11,14 11,9 14,9z M11.668,7.432C11.952,6.863 12.111,6.888 12.246,6.913 12.498,6.955 12.668,7.194 12.625,7.446 12.617,7.492 12.594,7.632 12.341,7.804 12.261,7.858 12.137,7.928 12.002,8L11.409,8C11.525,7.739,11.627,7.512,11.668,7.432 M10,14L7,14 7,9 10,9z M8.754,6.913C8.89,6.889 9.048,6.863 9.333,7.434 9.373,7.513 9.475,7.739 9.592,8L8.999,8C8.864,7.928 8.74,7.858 8.66,7.805 8.406,7.632 8.383,7.492 8.375,7.445 8.332,7.194 8.502,6.955 8.754,6.913 M13.476,8C13.538,7.877 13.588,7.75 13.611,7.613 13.746,6.818 13.209,6.062 12.414,5.927 11.38,5.759 10.942,6.647 10.774,6.982 10.732,7.066 10.624,7.306 10.5,7.583 10.376,7.306 10.268,7.067 10.227,6.984 10.059,6.647 9.623,5.758 8.586,5.927 7.791,6.062 7.254,6.818 7.389,7.612 7.412,7.75 7.462,7.877 7.525,8L6,8 6,15 15,15 15,8z' />
    <GeometryDrawing Brush='#FF00529C' Geometry='F1M4,2.937L4,8 5,8 5,2.919 7.148,5.06 7.855,4.353 4.515,0.999999999999999 1.163,4.353 1.87,5.06z' />
  </DrawingGroup.Children>
</DrawingGroup>"))
        .Bind(mniInstall, () =>
        {
          var main = new Main();
          main.GoToStep(new InstallSource());
          main.Show();
        });
      var createCommand = new UiCommand("创建包", "从 Innovator 实例导出元数据包")
        .WithIcon(new IconInfo("create-package", @"<DrawingGroup xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>
  <DrawingGroup.Children>
    <GeometryDrawing Brush='#00FFFFFF' Geometry='F1M16,16L0,16 0,0 16,0z' />
    <GeometryDrawing Brush='#FFF6F6F6' Geometry='F1M16,7L16,16 5,16 5,9 3,9 3,8 1,8 1,6 0,6 0,3 1,3 1,1 3,1 3,0 6,0 6,1 8,1 8,3 9,3 9,4.921C9.578,4.959 10.082,5.188 10.501,5.626 10.96,5.147 11.516,4.906 12.163,4.906 12.293,4.906 12.431,4.917 12.574,4.939 13.653,5.123 14.448,5.978 14.604,7z' />
    <GeometryDrawing Brush='#FFEFEFF0' Geometry='F1M11,14L14,14 14,9 11,9z M7,9L10,9 10,14 7,14z' />
    <GeometryDrawing Brush='#FF424242' Geometry='F1M14,14L11,14 11,9 14,9z M11.668,7.432C11.952,6.863 12.111,6.888 12.246,6.913 12.498,6.955 12.668,7.194 12.625,7.446 12.617,7.492 12.594,7.632 12.341,7.804 12.261,7.858 12.137,7.928 12.002,8L11.409,8C11.525,7.739,11.627,7.512,11.668,7.432 M10,14L7,14 7,9 10,9z M8.754,6.913C8.89,6.889 9.048,6.863 9.333,7.434 9.373,7.513 9.475,7.739 9.592,8L8.999,8C8.864,7.928 8.74,7.858 8.66,7.805 8.406,7.632 8.383,7.492 8.375,7.445 8.332,7.194 8.502,6.955 8.754,6.913 M13.476,8C13.538,7.877 13.588,7.75 13.611,7.613 13.746,6.818 13.209,6.062 12.414,5.927 11.38,5.759 10.942,6.647 10.774,6.982 10.732,7.066 10.624,7.306 10.5,7.583 10.376,7.306 10.268,7.067 10.227,6.984 10.059,6.647 9.623,5.758 8.586,5.927 7.791,6.062 7.254,6.818 7.389,7.612 7.412,7.75 7.462,7.877 7.525,8L6,8 6,15 15,15 15,8z' />
    <GeometryDrawing Brush='#FFC17C1A' Geometry='F1M6,6L7,6 7,7 6,7z M2,6L3,6 3,7 2,7z M7,3L6,3 6,2 7,2z M3,3L2,3 2,2 3,2z M4,4L5,4 5,5 4,5z M8,5L8,4 6,4 6,3 5,3 5,1 4,1 4,3 3,3 3,4 1,4 1,5 3,5 3,6 4,6 4,8 5,8 5,6 6,6 6,5z' />
  </DrawingGroup.Children>
</DrawingGroup>"))
        .Bind(mniCreate, () =>
        {
          var main = new Main();
          main.GoToStep(new ConnectionSelection
          {
            MultiSelect = false,
            GoNextAction = () => main.GoToStep(new ExportSelect())
          });
          main.Show();
        });
      var compareCommand = new UiCommand("比较包", "比较两个元数据包")
        .WithIcon(new IconInfo("compare-package", @"<DrawingGroup xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>
  <DrawingGroup.Children>
    <GeometryDrawing Brush='#00FFFFFF' Geometry='F1M16,16L0,16 0,0 16,0z' />
    <GeometryDrawing Brush='#FFF6F6F6' Geometry='F1M11.3877,9L12.9707,9 12.9727,10.585z M8.0857,12L7.9997,12 7.9997,10 6.9997,10 6.9997,9 11.0847,9z M7.9997,3.88L7.9997,5 6.9997,5 6.9997,7 4.8797,7z M13.3267,13.984L13.4737,13.984C14.8527,13.984,15.9737,12.867,15.9737,11.493L15.9737,9 15.9997,9 15.9997,5 14.9997,5 14.9997,3 13.9997,3 13.9997,0 8.9997,0 8.9997,3 7.9997,3 7.9997,3.104 4.8857,0 4.4877,0 2.5637,1.924 2.6457,2.007 2.4997,2.007C1.1217,2.007,-0.000299999999999301,3.125,-0.000299999999999301,4.498L-0.000299999999999301,6.992 3.0037,6.992 3.0007,5.407 4.5947,7 1.9997,7 1.9997,10 0.999700000000001,10 0.999700000000001,12 -0.000299999999999301,12 -0.000299999999999301,16 8.9997,16 8.9997,13.912 11.0957,16 11.4777,16 13.4097,14.067z' />
    <GeometryDrawing Brush='#FF424242' Geometry='F1M14,6L14,4 12,4 12,3 13,3 13,1 10,1 10,3 11,3 11,4 9,4 9,6 8,6 8,8 11,8 11,6 10,6 10,5 13,5 13,6 12,6 12,8 15,8 15,6z M7,13L8,13 8,15 5,15 5,13 6,13 6,12 3,12 3,13 4,13 4,15 1,15 1,13 2,13 2,11 4,11 4,10 3,10 3,8 6,8 6,10 5,10 5,11 7,11z' />
    <GeometryDrawing Brush='#FF00539C' Geometry='F1M4.7368,5.7285L4.0288,5.0205 5.0368,4.0065 2.4998,3.9985C2.2248,3.9985,1.9998,4.2225,1.9998,4.4985L2.0018,5.9915 0.9998,5.9915 0.9998,4.4985C0.9998,3.6705,1.6728,3.0065,2.4998,3.0065L5.0538,3.0065 3.9768,1.9255 4.6878,1.2145 6.9738,3.4925z M11.2368,10.2625L11.9448,10.9715 10.9368,11.9845 13.4738,11.9935C13.7488,11.9935,13.9738,11.7685,13.9738,11.4935L13.9718,9.9995 14.9738,9.9995 14.9738,11.4935C14.9738,12.3205,14.3008,12.9845,13.4738,12.9845L10.9188,12.9845 11.9968,14.0665 11.2858,14.7775 8.9998,12.4995z' />
  </DrawingGroup.Children>
</DrawingGroup>"))
        .Bind(mniCompare, () =>
        {
          var main = new Main();
          main.GoToStep(new CompareSelect());
          main.Show();
        });

      _docViewer.AddTopic("快速入门", () =>
      {
        var document = _docViewer.CreateDocument();
        document.PagePadding = new Thickness(14);
        var guide = new Section { Padding = new Thickness(14, 10, 14, 12), BorderThickness = new Thickness(1) };
        guide.SetResourceReference(TextElement.BackgroundProperty, "WorkspaceTint");
        guide.SetResourceReference(Block.BorderBrushProperty, "WorkspaceOutline");
        guide.SetResourceReference(TextElement.ForegroundProperty, "WorkspaceText");
        guide.Blocks.Add(new Paragraph(new Run("运行第一条 AML 查询"))
        {
          FontSize = 18,
          FontWeight = FontWeights.SemiBold,
          Margin = new Thickness(0, 0, 0, 8)
        });
        guide.Blocks.Add(new System.Windows.Documents.List
        {
          Margin = new Thickness(0),
          Padding = new Thickness(20, 0, 0, 0),
          MarkerStyle = System.Windows.TextMarkerStyle.Decimal,
          ListItems =
          {
            new ListItem(new Paragraph(new Run("选择 Innovator 连接（Ctrl+Q）。"))),
            new ListItem(new Paragraph(new Run("在编辑器中输入 AML，或打开已有文件（Ctrl+O）。"))),
            new ListItem(new Paragraph(new Run("运行查询（F5），在此查看代码、表格或报表。")))
          }
        });
        document.Blocks.Add(guide);
        return document;
      });
      _docViewer.AddTopic("元数据包工具", () =>
      {
        var document = _docViewer.CreateDocument();
        document.Blocks.Add(new Paragraph(new Run("元数据包工具") { FontSize = document.FontSize * 1.5 }));
        document.Blocks.Add(new Paragraph(new Run("可使用以下工具在数据库之间迁移解决方案，例如从预发布环境迁移到生产环境。")));
        var grid = new System.Windows.Controls.Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        installCommand.AddToGrid(grid);
        createCommand.AddToGrid(grid);
        compareCommand.AddToGrid(grid);
        document.Blocks.Add(new BlockUIContainer()
        {
          Child = grid
        });
        return document;
      });
      _docViewer.TryNavigate("Help", "快速入门");
    }

    private void SetActiveEditor(FullEditor editor)
    {
      _activeEditor = editor;
      mniCut.CommandTarget = mniCopy.CommandTarget = mniPaste.CommandTarget =
        mniUndo.CommandTarget = mniRedo.CommandTarget = editor.Editor.TextArea;
    }

    private void BindEditorCommand(MenuItem item, Key? key, Action<FullEditor> action)
      => BindEditorCommand(item, key, ModifierKeys.None, action);

    private void BindEditorCommand(MenuItem item, Key? key, ModifierKeys modifiers, Action<FullEditor> action)
      => BindCommand(item, key, modifiers, () => action(_activeEditor));

    private void BindCommand(MenuItem item, Key? key, Action action)
      => BindCommand(item, key, ModifierKeys.None, action);

    private void BindCommand(Control item, Key? key, ModifierKeys modifiers, Action action)
    {
      if (item is MenuItem menu)
        menu.Click += (_, _) => RunUiAction(action);
      else if (item is Button button)
        button.Click += (_, _) => RunUiAction(action);

      if (key.HasValue)
        _shortcuts.Add((key.Value, modifiers), action);
    }

    private static void RunUiAction(Action action)
    {
      try { action(); }
      catch (Exception ex) { Utils.HandleError(ex); }
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
      base.OnPreviewKeyDown(e);
      if (e.Handled)
        return;

      var key = e.Key == Key.System ? e.SystemKey : e.Key;
      if (_shortcuts.TryGetValue((key, e.KeyboardDevice.Modifiers), out var action))
      {
        RunUiAction(action);
        e.Handled = true;
      }
    }

    private void ChooseFile(FullEditor editor)
    {
      var dialog = new Microsoft.Win32.OpenFileDialog { Title = "打开文档" };
      if (dialog.ShowDialog(this) == true)
        OpenFile(editor, dialog.FileName);
    }

    private void FormatEditor(FullEditor editor)
    {
      if (!editor.ReadOnly)
        TransformSelection(editor, (editor.Helper ?? new XmlEditorHelper()).Format);
    }

    private void Save(FullEditor editor, bool forceFilePrompt)
    {
      lblProgress.Text = "正在保存文件…";
      editor.Save(forceFilePrompt).ContinueWith(t =>
      {
        if (t.IsFaulted)
          lblProgress.Text = t.Exception.Message;
        else if (t.IsCanceled || !t.Result)
          lblProgress.Text = "";
        else
        {
          lblProgress.Text = "文件已保存";
          if (_proxy != null && _proxy.ConnData != null)
          {
            SnippetManager.Instance.SetLastQueryByConnection(_proxy.ConnData.ConnectionName, new Snippet()
            {
              Action = this.SoapAction,
              Text = editor.Text
            });
            Properties.Settings.Default.LastConnection = _proxy.ConnData.ConnectionName;
            Properties.Settings.Default.Save();
            Properties.Settings.Default.Reload();
          }
        }
        UpdateTitle(null);
      }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    public void SetConnection(IAsyncConnection conn, string name = null)
    {
      if (conn == null) throw new ArgumentNullException("conn");
      SetProxy(new ArasEditorProxy(conn, name ?? conn.Database), null);
      _oldConnType = ConnectionType.Innovator;
    }

    public async Task<bool> SetConnection(ConnectionData conn)
    {
      if (_closed || _loadingConnection || string.IsNullOrEmpty(conn?.Url))
        return false;

      _loadingConnection = true;
      UpdateRunControls();
      if (inputEditor.Document.TextLength == 0 || conn.Type != _oldConnType)
      {
        var lastQuery = SnippetManager.Instance.GetLastQueryByConnection(conn.ConnectionName);
        inputEditor.Text = lastQuery.Text;
        SoapAction = lastQuery.Action;
        inputEditor.CleanUndoStack();
      }
      _oldConnType = conn.Type;

      try
      {
        var proxy = await ProxyFactory.FromConn(conn);
        if (_closed)
        {
          proxy.Dispose();
          return false;
        }
        SetProxy(proxy);
        return true;
      }
      catch (Exception ex)
      {
        if (!_closed)
          lblProgress.Text = ex.Message;
        return false;
      }
      finally
      {
        _loadingConnection = false;
        if (!_closed)
          UpdateRunControls();
      }
    }

    public void SetProxy(IEditorProxy proxy)
    {
      if (!ReferenceEquals(_proxy, proxy))
        SetProxy(proxy, proxy == null ? null : new SharedProxy(proxy));
    }

    private void SetProxy(IEditorProxy proxy, SharedProxy ownership)
    {
      CancelCurrentQuery();
      DisposeProxy();

      _proxy = proxy;
      _ownedProxy = ownership;
      UpdateTitle(null);
      _docViewer.SetProxy(proxy as ArasEditorProxy);
      treeItems.Items.Clear();
      inputEditor.Helper = proxy?.GetHelper();
      outputEditor.Helper = proxy?.GetOutputHelper();
      catalogEmpty.Text = proxy == null ? "选择连接后可浏览对象目录。" : "正在加载对象目录…";

      if (proxy?.GetActions().Any() == true)
        proxy.Action = _soapAction;
      if (proxy?.ConnData != null)
        SetConnectionColor(proxy.ConnData.Color);
      else
      {
        connectionAccent.SetResourceReference(Border.BackgroundProperty, "WorkspaceAccentBrush");
        Icon = brandImage.Source = Logo.Neutral;
      }
      UpdateRunControls();
      InitializeUi(proxy as ArasEditorProxy);

      if (proxy != null)
      {
        proxy.GetNodes().UiPromise(this).Done(nodes =>
        {
          if (_closed || !ReferenceEquals(_proxy, proxy))
            return;
          foreach (var node in nodes)
            treeItems.Items.Add(CreateTreeItem(node));
          catalogEmpty.Text = "当前连接暂无可浏览对象";
        }).Fail(_ =>
        {
          if (!_closed && ReferenceEquals(_proxy, proxy))
            catalogEmpty.Text = "无法加载对象目录";
        });
      }
    }

    private void UpdateRunControls()
    {
      var connected = !_loadingConnection && _proxy != null;
      btnSoapAction.Visibility = ShowWhen(connected && _proxy.GetActions().Any());
      exploreButton.Visibility = ShowWhen(connected && _proxy is ArasEditorProxy && _proxy.ConnData != null);
      btnEditConnections.Content = _loadingConnection ? "正在连接…" : _proxy?.Name ?? "选择连接";
      btnEditConnections.Tag = _loadingConnection ? "Pending" : connected ? "Ready" : null;
      btnEditConnections.IsEnabled = !_loadingConnection;
      if (_proxy == null)
        catalogEmpty.Text = _loadingConnection ? "正在连接 Innovator…" : "选择连接后可浏览对象目录。";
      runTools.Visibility = ShowWhen(AllowRun);
      btnSubmit.IsEnabled = connected;
      btnSubmit.ToolTip = connected ? "运行查询 (F5)" : "选择连接后即可运行查询";
      runMore.IsEnabled = connected && _currentQuery == null;
    }

    private static Visibility ShowWhen(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public static IEnumerable<ItemReference> GetItems(IAsyncConnection conn, string query, int offset)
    {
      return GetItems(d =>
      {
        d.SetConnection(conn);
        d.Script = query;
        d.inputEditor.Editor.CaretOffset = offset;
      });
    }
    public static IEnumerable<ItemReference> GetItems(Connections.ConnectionData conn)
    {
      return GetItems(d => { _ = d.SetConnection(conn); });
    }
    public static IEnumerable<ItemReference> GetItems(Action<EditorWindow> setConn)
    {
      return GetItems(setConn, IntPtr.Zero);
    }

    internal static IEnumerable<ItemReference> GetItems(Action<EditorWindow> setConn, IntPtr owner)
    {
      var dialog = new EditorWindow { _selectResultItems = true, PreferredMode = OutputType.Table };
      dialog.tbcOutputView.SelectedItem = dialog.pgTableOutput;
      if (dialog.ShowEditorDialog(owner, setConn) == true
        && GetResultGrid(dialog.tbcOutputView.SelectedItem as TabItem) is ResultGrid grid)
      {
        return SelectableResultRows(grid)
          .Select(row => new ItemReference((string)row[Extensions.AmlTable_TypeName], (string)row["id"])
          {
            KeyedName = row.Table.Columns.Contains("keyed_name") ? row["keyed_name"] as string : null
          }).ToList();
      }
      return Enumerable.Empty<ItemReference>();
    }

    internal bool? ShowEditorDialog(IntPtr owner, Action<EditorWindow> configure = null)
    {
      _isModal = true;
      dialogActions.Visibility = Visibility.Visible;
      btnOk.IsEnabled = !_selectResultItems;
      if (owner != IntPtr.Zero)
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
      try
      {
        configure?.Invoke(this);
        return Dialog.ModalWindow.Show(this, owner);
      }
      finally
      {
        if (!_closed)
          Close();
      }
    }

    private void Accept_Click(object sender, RoutedEventArgs e) => DialogResult = true;

    protected override void OnContentRendered(EventArgs e)
    {
      base.OnContentRendered(e);
      if (!_isModal)
        WorkspaceMotion.Enter(studioHeaderDecoration, studioHeaderOffset, x: 10);
    }

    private async void EditorWindow_Loaded(object sender, RoutedEventArgs e)
    {
      if (_started)
        return;

      try
      {
        if (!_isModal)
          Dialog.WindowPlacement.Restore(this, Properties.Settings.Default.EditorWindow_Bounds, minimumSize: 200);
        _started = true;
        UpdateRecentDocsMenuState();
        RecentDocumentsChanged += UpdateRecentDocsMenuState;
        RememberBounds();
        inputEditor.Editor.Focus();

        if (_proxy == null && !_loadingConnection)
        {
          var connections = ConnectionManager.Current.Library.Connections;
          var conn = StartupConnection ?? connections.FirstOrDefault(c => c.ConnectionName == Properties.Settings.Default.LastConnection)
            ?? connections.FirstOrDefault();
          if (conn != null)
            await SetConnection(conn);
        }
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    protected override void OnClosed(EventArgs e)
    {
      _closed = true;
      RecentDocumentsChanged -= UpdateRecentDocsMenuState;
      _clock.Stop();
      _clock.Tick -= _clock_Tick;
      try
      {
        CancelCurrentQuery();
        if (!_isModal && !_normalBounds.IsEmpty)
        {
          Properties.Settings.Default.EditorWindow_Bounds = _normalBounds;
          Properties.Settings.Default.Save();
        }
      }
      catch (Exception ex)
      {
        Utils.Logger?.LogWarning(ex, "无法保存 AML Studio 窗口状态。");
      }
      finally
      {
        try
        {
          DisposeProxy();
        }
        catch (Exception ex)
        {
          Utils.Logger?.LogWarning(ex, "无法关闭 AML Studio 连接。");
        }

        _webService.Dispose();
        _browser?.Dispose();
        inputEditor.Dispose();
        outputEditor.Dispose();
        base.OnClosed(e);
      }
    }

    void inputEditor_SelectionChanged(object sender, Editor.SelectionChangedEventArgs e)
    {
      try
      {
        lblSelection.Text = e.SelectionLength == 0
          ? $"行 {e.CaretLine} · 列 {e.CaretColumn}"
          : $"行 {e.CaretLine} · 列 {e.CaretColumn} · 选中 {e.SelectionLength} 字符";
        var text = e.SelectionLength > 0 ? e.GetText(1) : null;
        lblSelection.ToolTip = string.IsNullOrEmpty(text) ? null : $"首个字符 · U+{(int)text[0]:X4} · 十进制 {(int)text[0]}";
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }


    void _linkGenerator_AmlLinkClicked(object sender, Editor.AmlLinkClickedEventArgs e)
    {
      try
      {
        var window = NewWindow();
        var query = "<Item type='" + e.Type + "' action='get' id='" + e.Id + "' levels='1' />";
        window.inputEditor.Text = query;
        window.SoapAction = "ApplyItem";
        window.Show();
        window.Submit(query);
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    void _clock_Tick(object sender, EventArgs e)
    {
      lblClock.Text = string.Format(@"[{0:hh\:mm\:ss}]", DateTime.UtcNow - _start);
    }
    private void DisposeProxy()
    {
      var ownership = _ownedProxy;
      _ownedProxy = null;
      ownership?.Release();
    }

    private sealed class SharedProxy
    {
      private readonly IEditorProxy _proxy;
      private int _references = 1;

      public SharedProxy(IEditorProxy proxy) => _proxy = proxy;

      public SharedProxy Retain()
      {
        _references++;
        return this;
      }

      public void Release()
      {
        if (--_references == 0)
          _proxy.Dispose();
      }
    }

    private class TableError
    {
      public string Message { get; set; }
      public string Table { get; set; }
    }

    private void EnsureDataTable()
    {
      if (_outputSet == null && _result != null && tbcOutputView.SelectedItem == pgTableOutput)
      {
        _outputSet = _result.GetDataSet();
        if (_outputSet.Tables.Count > 0)
        {
          var errors = _outputSet.Tables.OfType<DataTable>()
            .SelectMany(t => t.GetErrors().Select(r => new TableError()
            {
              Message = r.RowError,
              Table = t.TableName
            }))
            .GroupBy(e => e.Message)
            .Select(g => g.Key
              + "，涉及表格："
              + g.GroupBy(t => t.Table)
                .Select(t => t.Key + " (" + t.Count() + " 行)")
                .GroupConcat(", "));

          if (errors.Any())
          {
            Dialog.MessageDialog.Show(errors.GroupConcat(Environment.NewLine), "校验错误",
              "继续(&K)", captionColor: System.Windows.Media.Brushes.Red, owner: Handle);
          }

          ShowResultTable(pgTableOutput, _outputSet.Tables[0]);
          for (var i = 1; i < _outputSet.Tables.Count; i++)
          {
            var table = _outputSet.Tables[i];
            var page = new TabItem { Name = GeneratedPage + i };
            ShowResultTable(page, table);
            tbcOutputView.Items.Add(page);
          }
          if (_outputSet.Tables.Count > 1)
            tbcOutputView.Tag = true;
        }
      }
    }

    private void EnsureTextResult()
    {
      if (!_outputTextSet && _result != null && tbcOutputView.SelectedItem == pgTextOutput)
      {
        _outputTextSet = true;

        var text = _result.GetTextSource();
        outputEditor.Document.Replace(0, outputEditor.Document.TextLength, text);

        if (_result.ItemCount > 1 && outputEditor.Editor.LineCount > 100)
        {
          outputEditor.CollapseAll();
        }
      }
    }

    private static string CreateReportId()
    {
      return Convert.ToBase64String(Guid.NewGuid().ToByteArray()).Replace('+', '-').Replace('/', '_');
    }
    private void InitializeUi(ArasEditorProxy proxy)
    {
      if (proxy == null || proxy.Connection.AmlContext == null)
      {
        outputEditor.ElementGenerators.Remove(_linkGenerator);
        return;
      }

      if (!outputEditor.ElementGenerators.Contains(_linkGenerator))
        outputEditor.ElementGenerators.Add(_linkGenerator);

      var remote = proxy.Connection as IRemoteConnection;

      if (remote != null)
      {
        var connection = proxy.ConnData;
        if (connection != null)
        {
          remote.DefaultSettings(request =>
          {
            foreach (var param in connection.Params)
              request.SetHeader(param.Name, param.Value);
            request.Timeout = TimeSpan.FromMilliseconds(connection.Timeout);
          });
        }
      }
    }

    private void LineComment(Editor.FullEditor editor)
    {
      if (editor.Helper == null || editor.ReadOnly) return;
      if (string.IsNullOrWhiteSpace(editor.Helper.LineComment)
        && !string.IsNullOrWhiteSpace(editor.Helper.BlockCommentStart))
      {
        BlockComment(editor);
        return;
      }
      if (string.IsNullOrWhiteSpace(editor.Helper.LineComment))
        return;

      ActOnSelectedLines(editor, start => editor.Document.Insert(start, editor.Helper.LineComment + " "));
    }

    private void LineUncomment(Editor.FullEditor editor)
    {
      if (editor.Helper == null || editor.ReadOnly) return;
      if (string.IsNullOrWhiteSpace(editor.Helper.LineComment)
        && !string.IsNullOrWhiteSpace(editor.Helper.BlockCommentStart))
      {
        BlockUncomment(editor);
        return;
      }
      if (string.IsNullOrWhiteSpace(editor.Helper.LineComment))
        return;

      ActOnSelectedLines(editor, start =>
      {
        var length = editor.Helper.LineComment.Length;
        if (start + length < editor.Document.TextLength
          && editor.Document.GetText(start, length) == editor.Helper.LineComment)
        {
          if (start + length + 1 < editor.Document.TextLength
            && editor.Document.GetCharAt(start + length) == ' ')
            length++;
          editor.Document.Remove(start, length);
        }
      });
    }

    private void LineToggleComment(Editor.FullEditor editor)
    {
      if (editor.Helper == null || editor.ReadOnly) return;
      if (string.IsNullOrWhiteSpace(editor.Helper.LineComment))
        return;

      ActOnSelectedLines(editor, start =>
      {
        var length = editor.Helper.LineComment.Length;
        if (start + length < editor.Document.TextLength
          && editor.Document.GetText(start, length) == editor.Helper.LineComment)
        {
          if (start + length + 1 < editor.Document.TextLength
            && editor.Document.GetCharAt(start + length) == ' ')
            length++;
          editor.Document.Remove(start, length);
        }
        else
        {
          editor.Document.Insert(start, editor.Helper.LineComment + " ");
        }
      });
    }

    private void ActOnSelectedLines(Editor.FullEditor editor, Action<int> callback)
    {
      var firstLine = editor.Document.GetLineByOffset(editor.Editor.SelectionLength > 0
        ? editor.Editor.SelectionStart : editor.Editor.CaretOffset);
      var lastLine = editor.Editor.SelectionLength > 0
        ? editor.Document.GetLineByOffset(editor.Editor.SelectionStart + editor.Editor.SelectionLength)
        : firstLine;
      var curr = firstLine;
      int start;
      while (curr.LineNumber <= lastLine.LineNumber)
      {
        start = curr.Offset;
        while (start < curr.EndOffset && char.IsWhiteSpace(editor.Document.GetCharAt(start)))
          start++;
        callback(start);
        curr = curr.NextLine;
      }
    }

    private void BlockComment(Editor.FullEditor editor)
    {
      if (editor.Helper == null || editor.ReadOnly) return;
      if (string.IsNullOrWhiteSpace(editor.Helper.BlockCommentStart)
        && !string.IsNullOrWhiteSpace(editor.Helper.LineComment))
      {
        LineComment(editor);
        return;
      }
      if (string.IsNullOrWhiteSpace(editor.Helper.BlockCommentStart))
        return;

      var segment = SelectionSegment(editor);
      var text = editor.Helper.BlockCommentStart + " "
        + editor.Document.GetText(segment)
          .Replace(editor.Helper.BlockCommentEnd, NewBlockCommentEnd(editor.Helper.BlockCommentEnd))
        + " " + editor.Helper.BlockCommentEnd;
      editor.Document.Replace(segment, text);
    }

    private void BlockUncomment(Editor.FullEditor editor)
    {
      if (editor.Helper == null || editor.ReadOnly) return;
      if (string.IsNullOrWhiteSpace(editor.Helper.BlockCommentStart)
        && !string.IsNullOrWhiteSpace(editor.Helper.LineComment))
      {
        LineUncomment(editor);
        return;
      }
      if (string.IsNullOrWhiteSpace(editor.Helper.BlockCommentStart))
        return;

      var segment = SelectionSegment(editor);
      // If the selection is on the inside of the comment
      if (editor.Document.GetText(segment.Offset, editor.Helper.BlockCommentStart.Length) != editor.Helper.BlockCommentStart
        && segment.Offset > editor.Helper.BlockCommentStart.Length
        && editor.Document.GetText(segment.Offset - editor.Helper.BlockCommentStart.Length - 1, editor.Helper.BlockCommentStart.Length + 1)
          == (editor.Helper.BlockCommentStart + " "))
      {
        segment = new TextSegment()
        {
          StartOffset = segment.Offset - (editor.Helper.BlockCommentStart.Length + 1),
          EndOffset = segment.EndOffset + editor.Helper.BlockCommentEnd.Length + 1
        };
      }
      var text = editor.Document.GetText(segment);
      var output = new System.Text.StringBuilder();
      var newEnd = NewBlockCommentEnd(editor.Helper.BlockCommentEnd);
      var endWithSpace = " " + editor.Helper.BlockCommentEnd;
      bool inComment = false;

      for (var i = 0; i < text.Length; i++)
      {
        if (!inComment && IsNext(text, editor.Helper.BlockCommentStart, i))
        {
          inComment = true;
          i += editor.Helper.BlockCommentStart.Length - 1;
          if (IsNext(text, " ", i + 1)) i++;
        }
        else if (inComment && IsNext(text, newEnd, i))
        {
          output.Append(editor.Helper.BlockCommentEnd);
          i += newEnd.Length - 1;
        }
        else if (inComment && IsNext(text, endWithSpace, i))
        {
          inComment = false;
          i += endWithSpace.Length - 1;
        }
        else if (inComment && IsNext(text, editor.Helper.BlockCommentEnd, i))
        {
          inComment = false;
          i += editor.Helper.BlockCommentEnd.Length - 1;
        }
        else
        {
          output.Append(text[i]);
        }
      }

      editor.Document.Replace(segment, output.ToString());
    }

    private ISegment SelectionSegment(Editor.FullEditor editor)
    {
      if (editor.Editor.SelectionLength > 0)
      {
        return new TextSegment()
        {
          StartOffset = editor.Editor.SelectionStart,
          Length = editor.Editor.SelectionLength
        };
      }
      else
      {
        var line = editor.Document.GetLineByOffset(editor.Editor.CaretOffset);
        var start = line.Offset;
        while (start < line.EndOffset && char.IsWhiteSpace(editor.Document.GetCharAt(start)))
          start++;
        return new TextSegment()
        {
          StartOffset = start,
          EndOffset = line.EndOffset
        };
      }
    }

    private bool IsNext(string search, string value, int pos)
    {
      if (search.Length < (pos + value.Length)) return false;
      for (var i = 0; i < value.Length; i++)
      {
        if (search[pos + i] != value[i]) return false;
      }
      return true;
    }

    private string NewBlockCommentEnd(string oldEnd)
    {
      var newEnd = new char[oldEnd.Length + 1];
      oldEnd.CopyTo(0, newEnd, 0, oldEnd.Length);
      newEnd[newEnd.Length - 1] = newEnd[newEnd.Length - 2];
      newEnd[newEnd.Length - 2] = '`';
      return new string(newEnd);
    }

    private void TransformSelection(Editor.FullEditor editor, Action<TextReader, TextWriter> action)
    {
      if (editor.Editor.SelectionLength > 0)
      {
        using (var reader = new StringReader(editor.Editor.SelectedText))
        using (var writer = new StringWriter())
        {
          action.Invoke(reader, writer);
          writer.Flush();
          editor.Editor.SelectedText = writer.ToString();
        }
      }
      else
      {
        using (var reader = editor.Document.CreateReader())
        using (var writer = new RopeWriter())
        {
          action.Invoke(reader, writer);
          writer.Flush();
          editor.Document.Replace(0, editor.Document.TextLength,
            new ICSharpCode.AvalonEdit.Document.RopeTextSource(writer.Rope));
        }
      }
    }

    private void RememberBounds()
    {
      if (_started && !_isModal && WindowState == WindowState.Normal && Dialog.WindowPlacement.TryGetBounds(this, out var bounds))
        _normalBounds = bounds;
    }

    private void UpdatePanelCollapsed()
    {
      treeItems.Visibility = ShowWhen(!_panelCollapsed);
      catalogBody.Visibility = catalogSplitter.Visibility = treeItems.Visibility;
      catalogColumn.Width = _panelCollapsed ? new GridLength(52) : _catalogWidth;
      catalogColumn.MinWidth = _panelCollapsed ? 0 : 150;
      catalogTitle.Visibility = treeItems.Visibility;
      btnPanelToggle.Content = _panelCollapsed ? "\uE76C" : "\uE76B";
      btnPanelToggle.ToolTip = _panelCollapsed ? "展开对象目录" : "收起对象目录";
    }

    private void EditorHeader_SizeChanged(object sender, SizeChangedEventArgs e)
    {
      editorExtraActions.Visibility = ShowWhen(e.NewSize.Width >= 230);
      documentName.Visibility = ShowWhen(e.NewSize.Width >= 260);
    }

    private void RunMore_Click(object sender, RoutedEventArgs e)
    {
      runMore.ContextMenu.PlacementTarget = runMore;
      runMore.ContextMenu.IsOpen = true;
    }

    #region Run Query
    private void btnSubmit_Click(object sender, System.EventArgs e)
    {
      try
      {
        Submit(inputEditor.Text);
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }


    private void mniRunAll_Click(object sender, EventArgs e)
    {
      try
      {
        Submit(inputEditor.Editor.Text);
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void mniRunCurrent_Click(object sender, EventArgs e)
    {
      try
      {
        Submit(inputEditor.Helper.GetCurrentQuery(inputEditor.Document, inputEditor.Editor.CaretOffset)
          ?? inputEditor.Text);
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }


    private void mniRunCurrentNewWindow_Click(object sender, EventArgs e)
    {
      try
      {
        var window = NewWindow();
        var query = inputEditor.Helper.GetCurrentQuery(inputEditor.Document, inputEditor.Editor.CaretOffset)
          ?? inputEditor.Text;
        window.inputEditor.Text = query;
        window.SoapAction = this.SoapAction;
        window.Show();
        window.Submit(query);
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private EditorWindow NewWindow()
    {
      var clone = _proxy?.Clone();
      var window = new EditorWindow();
      if (clone == null)
        return window;

      try
      {
        var shared = ReferenceEquals(clone, _proxy)
          || (clone is ArasEditorProxy cloneAras && _proxy is ArasEditorProxy currentAras
            && ReferenceEquals(cloneAras.Connection, currentAras.Connection));
        if (shared)
          window.SetProxy(clone, _ownedProxy?.Retain());
        else
          window.SetProxy(clone);
        window.SoapAction = SoapAction;
        return window;
      }
      catch
      {
        window.Close();
        throw;
      }
    }

    private void CancelCurrentQuery()
    {
      var pending = _currentQuery;
      _currentQuery = null;
      try
      {
        pending?.Cancel();
      }
      finally
      {
        _finishResultSave?.Invoke();
        ResetQueryStatus();
      }
    }

    private void ResetQueryStatus()
    {
      _clock.Stop();
      lblClock.Text = "";
      progQuery.Visibility = Visibility.Collapsed;
      btnSubmit.Content = "▶ 运行";
      btnSubmit.SetResourceReference(StyleProperty, "WorkspacePrimaryButton");
      UpdateRunControls();
    }

    private IPromise<IResultObject> Submit(string query, OutputType preferred = OutputType.Any, int batchSize = 0,
      int concurrentCount = 0, Action<IResultObject> afterResult = null)
    {
      if (!AllowRun || _proxy == null || _loadingConnection || _closed)
        return null;

      if (_currentQuery != null)
      {
        CancelCurrentQuery();
        outputEditor.Text = "";
        lblProgress.Text = "已取消";
        return null;
      }

      if (_proxy.ConnData != null && _proxy.ConnData.Confirm)
      {
        if (Dialog.MessageDialog.Show("是否在以下连接上运行此查询：" + _proxy.ConnData.ConnectionName + "?", "确认运行"
          , "运行查询(&R)", "取消(&C)", owner: Handle) != System.Windows.MessageBoxResult.OK)
        {
          return null;
        }
      }
      try
      {
        var cmd = _proxy.NewCommand()
          .WithQuery(query)
          .WithAction(this.SoapAction)
          .WithStatementCount(batchSize)
          .WithConcurrentCount(concurrentCount);
        var queryParams = _proxy.GetHelper().GetParameterNames(query)
          .Select(p => GetCreateParameter(p)).ToList();
        if (queryParams.Any() && this.SoapAction != ArasEditorProxy.UnitTestAction)
        {
          var dialog = new Dialog.ParameterDialog(queryParams);
          if (Dialog.ModalWindow.Show(dialog, Handle) != true)
            return null;

          if (!dialog.IgnoreAll)
          {
            foreach (var param in queryParams)
              cmd.WithParam(param.Name, param.GetValue());
          }
        }

        outputEditor.Text = "处理中…";
        lblProgress.Text = "处理中…";
        _start = DateTime.UtcNow;
        lblClock.Text = "";
        progQuery.Value = 0;
        progQuery.Visibility = Visibility.Visible;
        _clock.Start();
        _outputTextSet = false;
        btnSubmit.Content = "取消";
        btnSubmit.ToolTip = "取消当前查询";
        btnSubmit.SetResourceReference(StyleProperty, "WorkspaceStopButton");
        runMore.IsEnabled = false;

        // Only reset if we are getting a new result
        if (preferred != OutputType.None)
        {
          _result = null;
          _outputSet = null;
          CleanupGrids();
        }

        if (_proxy.ConnData != null)
        {
          SnippetManager.Instance.SetLastQueryByConnection(_proxy.ConnData.ConnectionName, new Snippet()
          {
            Action = this.SoapAction,
            Text = inputEditor.Text
          });
          Properties.Settings.Default.LastConnection = _proxy.ConnData.ConnectionName;
          Properties.Settings.Default.Save();
          Properties.Settings.Default.Reload();
        }

        var st = Stopwatch.StartNew();
        IPromise<IResultObject> request = null;
        request = _proxy.Process(cmd, true, (progress, message) =>
        {
          _ = Dispatcher.InvokeAsync(() =>
          {
            if (_closed || request == null || !ReferenceEquals(_currentQuery, request))
              return;
            lblProgress.Text = message;
            progQuery.Value = progress;
          });
        }).UiPromise(this);
        _currentQuery = request;
        request
          .Done(result =>
          {
            if (!ReferenceEquals(_currentQuery, request))
              return;
            try
            {
              var milliseconds = st.ElapsedMilliseconds;
              _clock.Stop();

              SetResult(result, milliseconds, preferred);
              afterResult?.Invoke(result);
            }
            catch (Exception ex)
            {
              Utils.HandleError(ex);
            }
          }).Fail(ex =>
          {
            if (!ReferenceEquals(_currentQuery, request))
              return;
            outputEditor.Text = ex.Message;
            tbcOutputView.SelectedItem = pgTextOutput;
            lblProgress.Text = "错误";
          })
          .Always(() =>
          {
            if (!ReferenceEquals(_currentQuery, request))
              return;
            _currentQuery = null;
            ResetQueryStatus();
          });

        return request;
      }
      catch (Exception err)
      {
        outputEditor.Text = err.Message;
        tbcOutputView.SelectedItem = pgTextOutput;
        _currentQuery = null;
        ResetQueryStatus();
        lblProgress.Text = "错误";
      }
      return null;
    }

    private void CleanupGrids()
    {
      var pages = tbcOutputView.Items.OfType<TabItem>()
        .Where(page => page.Name.StartsWith(GeneratedPage, StringComparison.Ordinal)).ToArray();
      foreach (var page in pages)
        tbcOutputView.Items.Remove(page);
      pgTableOutput.Content = null;
      pgTableOutput.Header = "表格";
      lblResultSummary.Text = "";
      if (_selectResultItems)
        btnOk.IsEnabled = false;
    }

    private void SetResult(IResultObject result, long milliseconds, OutputType preferred = OutputType.Any)
    {
      var mode = preferred == OutputType.None ? OutputType.None : this.PreferredMode;
      if (mode == OutputType.Any)
        mode = preferred;
      if (mode == OutputType.Any)
        mode = result.PreferredMode;
      tbcOutputView.Tag = PreferredMode == OutputType.Any;

      var summary = result.ItemCount > 0
        ? $"{result.ItemCount:N0} 项 · {milliseconds:N0} 毫秒"
        : $"未找到项 · {milliseconds:N0} 毫秒";
      lblProgress.Text = mode == OutputType.None ? summary : "";

      if (mode != OutputType.None)
      {
        var previousTab = tbcOutputView.SelectedItem;
        _outputTextSet = false;
        _result = null;
        CleanupGrids();
        _outputSet = null;
        _result = result;
        lblResultSummary.Text = summary;
        if (mode == OutputType.Table && result.ItemCount > 0)
        {
          tbcOutputView.SelectedItem = pgTableOutput;
          EnsureDataTable();
        }
        else if (mode == OutputType.Html)
        {
          if (_browser == null)
          {
            _browser = new WebBrowser();
            pgHtml.Content = _browser;
          }
          tbcOutputView.SelectedItem = pgHtml;
          _browser.Navigate(GetReportUri());
        }
        else
        {
          tbcOutputView.SelectedItem = pgTextOutput;
          EnsureTextResult();
        }

        if (ReferenceEquals(previousTab, tbcOutputView.SelectedItem))
          AnimateResult();
      }

      if (mode != OutputType.None && !_selectResultItems)
        inputEditor.Editor.Focus();

      UpdateTitle(result.Title);
    }
    #endregion

    private void UpdateTitle(string resultTitle)
    {
      var path = inputEditor.Document.FileName;
      var fileName = Path.GetFileName(path);
      var hasFileName = !string.IsNullOrWhiteSpace(fileName);
      documentName.Text = hasFileName ? fileName : "未命名";
      documentName.ToolTip = hasFileName ? path : null;
      var name = hasFileName ? fileName : resultTitle ?? "";

      if (_proxy != null && _proxy.ConnData != null && !string.IsNullOrWhiteSpace(_proxy.ConnData.ConnectionName))
      {
        if (string.IsNullOrWhiteSpace(name))
        {
          name = _proxy.ConnData.ConnectionName;
        }
        else
        {
          name += " (" + _proxy.ConnData.ConnectionName + ")";
        }
      }

      if (string.IsNullOrWhiteSpace(name))
      {
        Title = "Innovator Admin";
      }
      else
      {
        Title = name + " [Innovator Admin]";
      }
    }

    private QueryParameter GetCreateParameter(string name)
    {
      QueryParameter result;
      if (_paramCache.TryGetValue(name, out result))
        return result;
      result = new QueryParameter() { Name = name };
      _paramCache[name] = result;
      return result;
    }

    private async void ChangeConnection()
    {
      if (_loadingConnection)
        return;

      try
      {
        var dialog = new ConnectionEditorForm();
        if (_proxy?.ConnData != null)
          dialog.SetSelected(_proxy.ConnData);
        if (Dialog.ModalWindow.Show(dialog, Handle) == true
          && dialog.SelectedConnections.FirstOrDefault() is ConnectionData conn)
          await SetConnection(conn);
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void tbcOutputView_SelectedIndexChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
      if (e.OriginalSource != tbcOutputView)
        return;

      try
      {
        EnsureDataTable();
        EnsureTextResult();
        UpdateSelectionConfirmation();
        AnimateResult();
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void AnimateResult()
    {
      if (!_started || tbcOutputView.Template?.FindName("PART_SelectedContentHost", tbcOutputView) is not ContentPresenter content)
        return;

      if (tbcOutputView.SelectedItem == pgHtml)
        WorkspaceMotion.Reset(content);
      else if (AllowRun && WindowState != WindowState.Minimized)
        WorkspaceMotion.Enter(content);
    }

    private void ReduceMotion_Changed(object sender, RoutedEventArgs e)
    {
      if (!_started)
        return;

      RunUiAction(() => WorkspaceMotion.SetReduced(mniReduceMotion.IsChecked));
      if (!mniReduceMotion.IsChecked)
        return;

      WorkspaceMotion.Reset(studioHeaderDecoration, studioHeaderOffset);
      if (tbcOutputView.Template?.FindName("PART_SelectedContentHost", tbcOutputView) is ContentPresenter content)
        WorkspaceMotion.Reset(content);
    }

    private void inputEditor_RunRequested(object sender, Editor.RunRequestedEventArgs e)
    {
      try
      {
        Submit(e.Query);
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void ChangeSoapAction()
    {
      if (_proxy == null) return;

      var action = FilterSelect.Show(_proxy.GetActions(), "请选择要执行的操作", Handle);
      if (action != null)
        this.SoapAction = action;
    }
    #region Table Handling

    private string GetTableChangeAml(DataTable table)
    {
      var arasProxy = _proxy as ArasEditorProxy;
      var context = arasProxy == null
        ? ElementFactory.Local.LocalizationContext
        : arasProxy.Connection.AmlContext.LocalizationContext;

      var changes = table.GetChanges(DataRowState.Added | DataRowState.Deleted | DataRowState.Modified);
      if (changes == null)
        return string.Empty;

      var settings = new System.Xml.XmlWriterSettings();
      settings.OmitXmlDeclaration = true;
      settings.Indent = true;
      settings.IndentChars = "  ";

      var types = table.AsEnumerable()
        .Select(r => r.CellValue(Extensions.AmlTable_TypeName).ToString())
        .Where(t => !string.IsNullOrEmpty(t))
        .Distinct().ToList();
      var singleType = types.Count == 1 ? types[0] : null;
      object newValue;

      using (var writer = new System.IO.StringWriter())
      using (var xml = XmlWriter.Create(writer, settings))
      {
        xml.WriteStartElement("AML");
        foreach (var row in changes.AsEnumerable())
        {
          xml.WriteStartElement("Item");
          xml.WriteAttributeString("type", singleType ?? row.CellValue(Extensions.AmlTable_TypeName).ToString());
          xml.WriteAttributeString("id", row.CellIsNull("id")
            ? Guid.NewGuid().ToString("N").ToUpperInvariant()
            : row.CellValue("id").ToString());

          switch (row.RowState)
          {
            case DataRowState.Added:
              xml.WriteAttributeString("action", "add");
              foreach (var column in changes.Columns.OfType<DataColumn>())
              {
                if (!column.ColumnName.Contains('/')
                  && column.ColumnName != Extensions.AmlTable_TypeName
                  && !row.IsNull(column))
                {
                  xml.WriteElementString(column.ColumnName, context.Format(row[column]));
                }
              }
              break;
            case DataRowState.Deleted:
              xml.WriteAttributeString("action", "delete");
              break;
            case DataRowState.Modified:
              xml.WriteAttributeString("action", "edit");
              foreach (var column in changes.Columns.OfType<DataColumn>())
              {
                if (!column.ColumnName.Contains('/')
                  && column.ColumnName != Extensions.AmlTable_TypeName
                  && (IsChanged(row, column, out newValue) || column.ColumnName == "related_id" || column.ColumnName == "source_id"))
                {
                  xml.WriteElementString(column.ColumnName, context.Format(newValue));
                }
              }
              break;
          }
          xml.WriteEndElement();
        }
        xml.WriteEndElement();
        xml.Flush();
        return writer.ToString() ?? string.Empty;
      }
    }


    private bool IsChanged(DataRow row, DataColumn col, out object newValue)
    {
      newValue = null;
      if (!row.HasVersion(DataRowVersion.Original) || !row.HasVersion(DataRowVersion.Current))
        return false;
      var orig = row[col, DataRowVersion.Original];
      var curr = row[col, DataRowVersion.Current];

      if (orig == DBNull.Value && curr == DBNull.Value)
        return false;

      newValue = curr;
      if (orig == DBNull.Value && curr == DBNull.Value)
        return true;

      return !orig.Equals(curr);
    }

    #endregion

    private void mniClose_Click(object sender, EventArgs e)
    {
      try
      {
        this.Close();
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void exploreButton_Click(object sender, EventArgs e)
    {
      try
      {
        if (_proxy != null && _proxy.ConnData != null)
        {
          var connData = _proxy.ConnData;
          connData.Explore();
        }
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }


    private TreeViewItem CreateTreeItem(IEditorTreeNode node)
    {
      var header = new StackPanel { Orientation = Orientation.Horizontal };
      if (node.Image.Wpf != null)
      {
        header.Children.Add(new Image
        {
          Source = node.Image.Wpf, Width = 16, Height = 16, Margin = new Thickness(0, 0, 4, 0)
        });
      }
      header.Children.Add(new TextBlock { Text = node.Name });
      var item = new TreeViewItem { Header = header, Tag = node };
      if (!string.IsNullOrWhiteSpace(node.Description))
        item.ToolTip = node.Description;

      if (node.HasChildren)
      {
        var placeholder = new TreeViewItem();
        item.Items.Add(placeholder);
        item.Expanded += (_, e) =>
        {
          if (e.OriginalSource != item || !item.Items.Contains(placeholder))
            return;
          RunUiAction(() =>
          {
            var children = node.GetChildren().Select(CreateTreeItem).ToArray();
            item.Items.Clear();
            foreach (var child in children)
              item.Items.Add(child);
          });
        };
      }

      item.ContextMenu = new ContextMenu();
      item.ContextMenuOpening += (_, e) =>
      {
        if (e.OriginalSource is DependencyObject source && FindTreeItem(source) != item)
          return;
        try
        {
          item.IsSelected = true;
          var menu = item.ContextMenu.Items;
          menu.Clear();
          EditorScript.BuildMenu(menu, node.GetScripts(), Execute);
          e.Handled = menu.Count == 0;
        }
        catch (Exception ex)
        {
          e.Handled = true;
          Utils.HandleError(ex);
        }
      };
      return item;
    }

    private static TreeViewItem FindTreeItem(DependencyObject target)
    {
      while (target is Visual)
      {
        if (target is TreeViewItem item)
          return item;
        target = VisualTreeHelper.GetParent(target);
      }
      return null;
    }

    private async void TreeItems_DoubleClick(object sender, MouseButtonEventArgs e)
    {
      if (e.ChangedButton != MouseButton.Left || e.OriginalSource is not DependencyObject source)
        return;

      var item = FindTreeItem(source);
      if (item?.Tag is not IEditorTreeNode node)
        return;

      try
      {
        if (node.GetScripts().FirstOrDefault() is IEditorScript script)
        {
          e.Handled = true;
          await Execute(script);
        }
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    public async Task Execute(IEditorScript script)
    {
      this.SoapAction = script.Action;
      var text = await script.GetScript();
      if (_closed || string.IsNullOrEmpty(text))
        return;
      inputEditor.Document.Insert(0, text + Environment.NewLine + Environment.NewLine);
      if (script.AutoRun)
        _ = Submit(text, script.PreferredOutput);
    }

    private void btnPanelToggle_Click(object sender, EventArgs e)
    {
      try
      {
        if (!_panelCollapsed)
          _catalogWidth = catalogColumn.Width;
        _panelCollapsed = !_panelCollapsed;
        UpdatePanelCollapsed();
        Properties.Settings.Default.EditorWindowPanelCollapsed = _panelCollapsed;
        Properties.Settings.Default.Save();
        Properties.Settings.Default.Reload();
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    public async Task GetResponse(HttpListenerRequest request, HttpListenerResponse response)
    {
      var result = _result;
      if (!string.Equals(request.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase) || result == null)
      {
        response.StatusCode = (int)HttpStatusCode.InternalServerError;
      }
      else if (string.Equals(request.Url.LocalPath, GetReportUri().LocalPath, StringComparison.OrdinalIgnoreCase))
      {
        response.StatusCode = (int)HttpStatusCode.OK;
        var bytes = Encoding.UTF8.GetBytes(result.Html);
        response.ContentType = "text/html";
        response.ContentLength64 = bytes.LongLength;
        await response.OutputStream.WriteAsync(bytes).ConfigureAwait(false);
      }
      else if (_proxy is ArasEditorProxy arasProxy && arasProxy.Connection != null)
      {
        var reportUrlBase = GetReportUri().LocalPath;
        var idx = reportUrlBase.IndexOf("/Client/") + 8;
        var relativeUrl = "../" + request.Url.LocalPath.Substring(idx);
        var absUrl = arasProxy.Connection.MapClientUrl(relativeUrl);
        using var pResp = await _webService.GetAsync(absUrl).ConfigureAwait(false);

        response.StatusCode = (int)pResp.StatusCode;
        response.ContentType = pResp.Headers.GetValues("Content-Type").FirstOrDefault();
        using (var stream = await pResp.Content.ReadAsStreamAsync().ConfigureAwait(false))
        {
          await stream.CopyToAsync(response.OutputStream).ConfigureAwait(false);
        }
      }
      else
      {
        response.StatusCode = (int)HttpStatusCode.NotFound;
      }
    }

    private Uri GetReportUri()
    {
      return new Uri("http://localhost:" + Program.PortNumber + "/" + ReportId + "/Client/Scripts/report.html");
    }

    private void mniRunBatch_Click(object sender, EventArgs e)
    {
      try
      {
        var dialog = new Dialog.SettingsDialog { Message = "请检查批大小和线程数设置。" };
        dialog.Filter.Add(s => s.BatchSize);
        dialog.Filter.Add(s => s.ThreadCount);
        if (dialog.ShowDialog(Handle) != true)
          return;

        Submit(inputEditor.Helper.GetCurrentQuery(inputEditor.Document, inputEditor.Editor.CaretOffset)
          ?? inputEditor.Text, OutputType.Any, dialog.DataSource.BatchSize, dialog.DataSource.ThreadCount);
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private static readonly List<string> _recentDocs = new();
    private static event Action RecentDocumentsChanged;

    private void AddRecentDocument(string path)
    {
      _recentDocs.RemoveAll(doc => string.Equals(doc, path, StringComparison.OrdinalIgnoreCase));
      _recentDocs.Insert(0, path);
      if (_recentDocs.Count > 10)
        _recentDocs.RemoveRange(10, _recentDocs.Count - 10);
      Properties.Settings.Default.RecentDocument = string.Join("|", _recentDocs);
      Properties.Settings.Default.Save();
      RecentDocumentsChanged?.Invoke();
    }

    private void UpdateRecentDocsMenuState()
    {
      mniRecentDocs.IsEnabled = _recentDocs.Count > 0;
      BuildRecentDocsMenu();
    }

    private void BuildRecentDocsMenu()
    {
      mniRecentDocs.Items.Clear();
      foreach (var path in _recentDocs.Take(10))
      {
        var item = new MenuItem
        {
          Header = new TextBlock
          {
            Text = path, MaxWidth = 380, TextTrimming = TextTrimming.CharacterEllipsis
          },
          ToolTip = path
        };
        item.Click += (_, _) => OpenFile(inputEditor, path);
        mniRecentDocs.Items.Add(item);
      }
    }

    private void OpenFile(FullEditor control, string path)
    {
      lblProgress.Text = "正在打开文件…";
      control.OpenFile(path).ContinueWith(t =>
      {
        if (t.IsCanceled)
          lblProgress.Text = "";
        else if (t.IsFaulted)
          lblProgress.Text = t.Exception.Message;
        else
        {
          lblProgress.Text = "文件已打开";
          AddRecentDocument(path);
        }
        UpdateTitle(null);
      }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private class MergeSettings
    {
      [DisplayName("继续上次合并")]
      public bool ContinueLast { get; set; }
      [DisplayName("Git 仓库路径"), ParamControl(typeof(Editor.FilePathControl), "Folder")]
      public string RepoPath { get; set; }
      [DisplayName("本地分支名")]
      public string LocalBranch { get; set; }
      [DisplayName("远程分支名")]
      public string RemoteBranch { get; set; }
    }

    private class ScriptWriterSettings
    {
      [DisplayName("Git 仓库路径"), ParamControl(typeof(Editor.FilePathControl), "Folder")]
      public string RepoPath { get; set; }
      [DisplayName("起始提交")]
      public string InitCommit { get; set; }
      [DisplayName("目标提交")]
      public string DestCommit { get; set; }
      [DisplayName("脚本保存目录"), ParamControl(typeof(Editor.FilePathControl), "Folder")]
      public string SaveDirectory { get; set; }
    }

    private void SaveSplitOrientation(bool vertical)
    {
      ArrangeEditorPanes(vertical);
      Properties.Settings.Default.LastEditorSplitOrientation = vertical ? "Vertical" : "Horizontal";
      Properties.Settings.Default.Save();
    }

    private void ArrangeEditorPanes(bool vertical)
    {
      _splitVertically = vertical;
      splitEditors.ColumnDefinitions.Clear();
      splitEditors.RowDefinitions.Clear();

      if (vertical)
      {
        splitEditors.ColumnDefinitions.Add(new ColumnDefinition());
        splitEditors.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(AllowRun ? 8 : 0) });
        splitEditors.ColumnDefinitions.Add(new ColumnDefinition { Width = AllowRun ? new GridLength(1, GridUnitType.Star) : new GridLength(0) });
      }
      else
      {
        splitEditors.RowDefinitions.Add(new RowDefinition { Height = new GridLength(AllowRun ? 2 : 1, GridUnitType.Star) });
        splitEditors.RowDefinitions.Add(new RowDefinition { Height = new GridLength(AllowRun ? 8 : 0) });
        splitEditors.RowDefinitions.Add(new RowDefinition { Height = AllowRun ? new GridLength(3, GridUnitType.Star) : new GridLength(0) });
      }

      Grid.SetRow(editorSplitter, vertical ? 0 : 1);
      Grid.SetColumn(editorSplitter, vertical ? 1 : 0);
      Grid.SetRow(resultPane, vertical ? 0 : 2);
      Grid.SetColumn(resultPane, vertical ? 2 : 0);
      editorSplitter.ResizeDirection = vertical ? GridResizeDirection.Columns : GridResizeDirection.Rows;
      editorSplitter.HorizontalAlignment = HorizontalAlignment.Stretch;
      editorSplitter.VerticalAlignment = VerticalAlignment.Stretch;
      editorSplitter.Visibility = resultPane.Visibility = ShowWhen(AllowRun);
    }

    private void mniGitMergeHelper_Click(object sender, EventArgs e)
    {
      try
      {
        var settings = new MergeSettings { ContinueLast = true };
        var dialog = new Dialog.ConfigDialog<MergeSettings> { Title = "Git 合并设置", DataSource = settings };
        if (dialog.ShowDialog(Handle) != true)
          return;

        var repo = new GitRepo(settings.RepoPath);
        try
        {
          var mergeOp = repo.GetMerge(settings.LocalBranch, settings.RemoteBranch);
          var main = new Main();
          var step = new MergeInterface { ContinueLastMerge = settings.ContinueLast };
          main.GoToStep(step.Initialize(mergeOp));
          main.Closed += (_, _) => repo.Dispose();
          main.Show();
        }
        catch
        {
          repo.Dispose();
          throw;
        }
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private async void mniCreateModelFiles_Click(object sender, EventArgs e)
    {
      try
      {
        var output = new OutputModelClasses(_proxy.ConnData.ArasLogin());
        await output.Run();
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void mniMergeScripts_Click(object sender, EventArgs e)
    {
      try
      {
        var settings = new ScriptWriterSettings();
        var dialog = new Dialog.ConfigDialog<ScriptWriterSettings> { Title = "生成补丁设置", DataSource = settings };
        if (dialog.ShowDialog(Handle) != true)
          return;

        using var repo = new GitRepo(settings.RepoPath);
        var initDir = repo.GetDirectory(new GitDirectorySearch() { Sha = settings.InitCommit });
        var destDir = repo.GetDirectory(new GitDirectorySearch() { Sha = settings.DestCommit });
        var manifestPath = Path.Combine(settings.SaveDirectory, "MergeScript.innpkg");
        var pkg = new DirectoryPackage(manifestPath);
        ProgressDialog.Display(Handle, "生成补丁", "正在比较版本…", d =>
        {
          var processor = new DiffProcessor();
          processor.ProgressChanged += (s, ev) => d.SetProgress(ev.Progress, ev.Message);
          var script = processor.Diff(initDir, destDir);
          pkg.Write(script);
        });
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }
  }
}
