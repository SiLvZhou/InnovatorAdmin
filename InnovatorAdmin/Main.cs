using Innovator.Client;
using InnovatorAdmin.Connections;
using InnovatorAdmin.Controls;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Reflection;
using System.Windows.Forms;
using System.Windows.Forms.Integration;

namespace InnovatorAdmin
{
  public partial class Main : FormBase, IWizard
  {
    private IAsyncConnection _conn;
    private Stack<IWizardStep> _history = new Stack<IWizardStep>();
    private ExportProcessor _export;
    private InstallProcessor _install;
    private bool _updateCheckComplete = false;

    public IAsyncConnection Connection
    {
      get { return _conn; }
      set
      {
        _conn = value;
        if (_conn != null)
        {
          _export = new ExportProcessor(_conn, Utils.Logger);
          _install = new InstallProcessor(_conn, Utils.Logger);
          if (this.ConnectionInfo.Count() == 1)
          {
            this.ConnectionColor = this.ConnectionInfo.First().Color;
          }
        }
      }
    }
    public IEnumerable<ConnectionData> ConnectionInfo { get; set; }
    public ExportProcessor ExportProcessor { get { return _export; } }
    public InstallProcessor InstallProcessor { get { return _install; } }
    public InstallScript InstallScript { get; set; }

    private Color ConnectionColor
    {
      get { return pnlConnectionColor.ShadowColor; }
      set
      {
        pnlConnectionColor.ShadowColor = value;
        pnlLeft.ShadowColor = value;
        pnlRight.ShadowColor = value;

        var logo = new Logo(value);
        picLogo.Image = logo.Image;
        this.Icon = logo.Icon;
      }
    }

    public string Message
    {
      get { return lblMessage.Text; }
      set { lblMessage.Text = value; }
    }
    public bool NextEnabled
    {
      get { return btnNext.Enabled; }
      set { btnNext.Enabled = value; }
    }
    public string NextLabel
    {
      get { return btnNext.Text; }
      set { btnNext.Text = value; }
    }

    public Main()
    {
      InitializeComponent();

      this.TitleLabel = lblTitle;
      this.MaximizeLabel = lblMaximize;
      this.MinimizeLabel = lblMinimize;
      this.CloseLabel = lblClose;
      this.LeftBorderPanel = pnlLeft;
      this.TopLeftCornerPanel = pnlTopLeft;
      this.TopLeftPanel = pnlLeftTop;
      this.TopBorderPanel = pnlTop;
      this.TopRightCornerPanel = pnlTopRight;
      this.TopRightPanel = pnlRightTop;
      this.RightBorderPanel = pnlRight;
      this.BottomRightCornerPanel = pnlBottomRight;
      this.BottomBorderPanel = pnlBottom;
      this.BottomLeftCornerPanel = pnlBottomLeft;
      this.InitializeTheme();

      InitializeDpi();

      picLogo.Image = Properties.Resources.logo_black_opaque;
      picLogo.MouseDown += SystemLabel_MouseDown;
      picLogo.MouseUp += SystemLabel_MouseUp;

      var assy = Assembly.GetExecutingAssembly().GetName().Version;
      this.lblVersion.Text = "v" + assy.ToString();
    }

    protected override void OnLoad(EventArgs e)
    {
      try
      {
        base.OnLoad(e);

        var bounds = Properties.Settings.Default.Main_Bounds;
        var scale = DpiScale / (Properties.Settings.Default.LastDpiScale <= 0 ? 1 : Properties.Settings.Default.LastDpiScale);
        Properties.Settings.Default.LastDpiScale = DpiScale;
        Properties.Settings.Default.Save();
        if (Math.Round(scale, 5) != 1)
          bounds = new Rectangle(bounds.X, bounds.Y, (int)(bounds.Width * scale), (int)(bounds.Height * scale));

        if (bounds.Width < 100 || bounds.Height < 100)
        {
          // Do nothing
        }
        else if (bounds.IntersectsWith(SystemInformation.VirtualScreen))
        {
          this.DesktopBounds = bounds;
        }
        else
        {
          this.Size = bounds.Size;
        }

        if (!_history.Any()) GoToStep(new Controls.Welcome());
        //GoToStep(new Controls.MergeInterface().Initialize(new HgMergeOperation(@"C:\Users\edomke\Documents\Local_Projects\ArasUpgrade", 2, 1)));
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    public void GoToStep(IWizardStep step)
    {
      if (step is not Control && step is not System.Windows.UIElement)
        throw new ArgumentException("向导步骤必须是控件。", nameof(step));

      if (step is Controls.Welcome) _history.Clear();

      var curr = tblMain.GetControlFromPosition(1, 3);
      if (curr != null)
      {
        DisposeProgress(curr);
        tblMain.Controls.Remove(curr);
        if (curr is ElementHost host)
        {
          // The WPF page may still be used when navigating back.
          host.Child = null;
          host.Dispose();
        }
      }

      var ctrl = step as Control ?? new ElementHost { Child = (System.Windows.UIElement)step };
      ctrl.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
      tblMain.Controls.Add(ctrl, 1, 3);
      this.Message = "";
      this.NextLabel = "下一步(&N)";
      step.Configure(this);

      btnPrevious.Enabled = _history.Any(previous => previous is not IProgessStep);
      _history.Push(step);
    }

    private void btnClose_Click(object sender, EventArgs e)
    {
      this.Close();
    }

    private void btnPrevious_Click(object sender, EventArgs e)
    {
      try
      {
        if (_history.Count < 2)
          return;

        _history.Pop();
        while (_history.TryPop(out var previous))
        {
          if (previous is IProgessStep)
            continue;

          GoToStep(previous);
          break;
        }
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void btnNext_Click(object sender, EventArgs e)
    {
      try
      {
        _history.Peek().GoNext();
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private void picHome_Click(object sender, EventArgs e)
    {
      try
      {
        GoToStep(new Controls.Welcome());
      }
      catch (Exception ex)
      {
        Utils.HandleError(ex);
      }
    }

    private static void DisposeProgress(Control control)
    {
      var step = control is ElementHost host ? host.Child : (object)control;
      if (step is IProgessStep progress)
        progress.Dispose();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
      base.OnFormClosing(e);
      if (!e.Cancel)
        DisposeProgress(tblMain.GetControlFromPosition(1, 3));
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
      base.OnFormClosed(e);
      SaveFormBounds();
    }

    protected override void OnMove(EventArgs e)
    {
      base.OnMove(e);
      SaveFormBounds();
    }

    protected override void OnResizeEnd(EventArgs e)
    {
      base.OnResizeEnd(e);
      SaveFormBounds();
    }

    private void SaveFormBounds()
    {
      if (this.WindowState == FormWindowState.Normal)
      {
        Properties.Settings.Default.Main_Bounds = this.DesktopBounds;
        Properties.Settings.Default.Save();
        Properties.Settings.Default.Reload();
      }
    }
  }
}
