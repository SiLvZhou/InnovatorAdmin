using InnovatorAdmin.Editor;
using System;
using System.Windows.Controls;

namespace InnovatorAdmin
{
  public class UiCommand
  {
    private Action _handler;
    private IconInfo _icon;

    public string Description { get; }
    public string Title { get; }

    public UiCommand(string title, string description)
    {
      Title = title;
      Description = description;
    }

    public void AddToGrid(System.Windows.Controls.Grid grid)
    {
      grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition());

      var button = new System.Windows.Controls.Button();
      if (_icon.Wpf == null)
      {
        button.Content = Title;
      }
      else
      {
        var panel = new System.Windows.Controls.StackPanel
        {
          Orientation = System.Windows.Controls.Orientation.Horizontal
        };
        panel.Children.Add(new System.Windows.Controls.Image()
        {
          Source = _icon.Wpf,
          Margin = new System.Windows.Thickness(0, 0, 6, 0)
        });
        panel.Children.Add(new System.Windows.Controls.TextBlock(new System.Windows.Documents.Run(Title)));
        button.Content = panel;
      }
      button.Click += (sender, e) => {
        try
        {
          _handler();
        }
        catch (Exception ex)
        {
          Utils.HandleError(ex);
        }
      };
      button.Padding = new System.Windows.Thickness(6);
      System.Windows.Controls.Grid.SetRow(button, grid.RowDefinitions.Count - 1);
      System.Windows.Controls.Grid.SetColumn(button, 0);
      grid.Children.Add(button);

      var textBlock = new System.Windows.Controls.TextBlock(new System.Windows.Documents.Run(Description))
      {
        TextWrapping = System.Windows.TextWrapping.Wrap,
        VerticalAlignment = System.Windows.VerticalAlignment.Center,
        Margin = new System.Windows.Thickness(6)
      };
      System.Windows.Controls.Grid.SetRow(textBlock, grid.RowDefinitions.Count - 1);
      System.Windows.Controls.Grid.SetColumn(textBlock, 1);
      grid.Children.Add(textBlock);
    }

    public UiCommand Bind(MenuItem item, Action callback)
    {
      _handler = callback;
      item.Header = Title;
      item.ToolTip = Description;
      if (item.Icon == null && _icon.Wpf != null)
        item.Icon = new Image { Source = _icon.Wpf, Width = 16, Height = 16 };
      item.Click += (_, _) =>
      {
        try { _handler(); }
        catch (Exception ex) { Utils.HandleError(ex); }
      };
      return this;
    }

    public UiCommand WithIcon(IconInfo icon)
    {
      _icon = icon;
      return this;
    }
  }
}
