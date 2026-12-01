using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;

namespace InnovatorAdmin.Dialog
{
  public partial class ParameterDialog : Window
  {
    private sealed record TypeChoice(QueryParameter.DataType Value, string Label);

    private sealed record Draft(QueryParameter Original, QueryParameter Value);

    private static readonly TypeChoice[] TypeChoices = Enum.GetValues<QueryParameter.DataType>()
      .Select(type => new TypeChoice(type, QueryParameter.TypeLabel(type))).ToArray();

    private static readonly string UnspecifiedDateValue = DateTime.MinValue.ToString("O", CultureInfo.InvariantCulture);

    private readonly List<Draft> _drafts;

    internal bool IgnoreAll { get; private set; }

    public ParameterDialog(IList<QueryParameter> parameters)
    {
      InitializeComponent();

      _drafts = parameters.OrderBy(parameter => parameter.Name)
        .Select(parameter => new Draft(parameter, parameter.Clone())).ToList();
      foreach (var draft in _drafts)
        AddParameterRow(draft.Value);
    }

    private void AddParameterRow(QueryParameter parameter)
    {
      var label = new TextBlock
      {
        Text = parameter.Name,
        TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 0, 12, 8)
      };
      var type = new ComboBox
      {
        ItemsSource = TypeChoices,
        DisplayMemberPath = nameof(TypeChoice.Label),
        SelectedValuePath = nameof(TypeChoice.Value),
        SelectedValue = parameter.Type,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(0, 0, 12, 8)
      };
      AutomationProperties.SetName(type, $"{parameter.Name}的类型");
      var editor = new ContentControl
      {
        Content = CreateValueEditor(parameter),
        HorizontalContentAlignment = HorizontalAlignment.Stretch,
        Margin = new Thickness(0, 0, 0, 8)
      };
      type.SelectionChanged += (_, _) =>
      {
        if (type.SelectedValue is QueryParameter.DataType selected && selected != parameter.Type)
        {
          parameter.Type = selected;
          parameter.TextValue = selected switch
          {
            QueryParameter.DataType.Boolean => "0",
            QueryParameter.DataType.DateTime => UnspecifiedDateValue,
            QueryParameter.DataType.Decimal or QueryParameter.DataType.Integer => "0",
            _ => null
          };
          editor.Content = CreateValueEditor(parameter);
          ClearValidation();
        }
      };

      var row = parametersGrid.RowDefinitions.Count;
      parametersGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
      Grid.SetRow(label, row);
      Grid.SetRow(type, row);
      Grid.SetRow(editor, row);
      Grid.SetColumn(type, 1);
      Grid.SetColumn(editor, 2);
      parametersGrid.Children.Add(label);
      parametersGrid.Children.Add(type);
      parametersGrid.Children.Add(editor);
      if (row == 1)
        FocusManager.SetFocusedElement(this, type);
    }

    private FrameworkElement CreateValueEditor(QueryParameter parameter)
    {
      return parameter.Type switch
      {
        QueryParameter.DataType.Boolean => CreateBooleanEditor(parameter),
        QueryParameter.DataType.DateTime => CreateDateEditor(parameter),
        _ => CreateTextEditor(parameter)
      };
    }

    private CheckBox CreateBooleanEditor(QueryParameter parameter)
    {
      bool? initial;
      try
      {
        initial = (bool)parameter.GetValue();
      }
      catch (FormatException)
      {
        initial = null;
      }

      var check = new CheckBox
      {
        Content = "是",
        IsChecked = initial,
        VerticalAlignment = VerticalAlignment.Center
      };
      AutomationProperties.SetName(check, $"{parameter.Name}的值");
      check.Checked += (_, _) => SetValue(parameter, "1");
      check.Unchecked += (_, _) => SetValue(parameter, "0");
      return check;
    }

    private TextBox CreateTextEditor(QueryParameter parameter)
    {
      var multiline = parameter.Type == QueryParameter.DataType.String;
      var editor = new TextBox
      {
        Text = parameter.TextValue ?? string.Empty,
        Padding = new Thickness(4, 2, 4, 2),
        AcceptsReturn = multiline,
        TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
        VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled,
        MinHeight = multiline ? 45 : 0,
        MaxHeight = multiline ? 100 : double.PositiveInfinity
      };
      AutomationProperties.SetName(editor, $"{parameter.Name}的值");
      editor.TextChanged += (_, _) => SetValue(parameter, editor.Text);
      return editor;
    }

    private FrameworkElement CreateDateEditor(QueryParameter parameter)
    {
      var editor = CreateTextEditor(parameter);
      if (DateTime.TryParse(parameter.TextValue, out var initial) && initial == DateTime.MinValue)
        editor.Text = string.Empty;

      editor.ToolTip = "可输入日期和时间，或用日历选择日期。留空使用未指定日期。";
      var button = new Button
      {
        Content = "日历…",
        Padding = new Thickness(8, 2, 8, 2),
        Margin = new Thickness(6, 0, 0, 0)
      };
      AutomationProperties.SetName(button, $"选择{parameter.Name}的日期");
      var calendar = new System.Windows.Controls.Calendar
      {
        Language = XmlLanguage.GetLanguage(CultureInfo.CurrentUICulture.IetfLanguageTag)
      };
      var popup = new Popup
      {
        Child = calendar,
        PlacementTarget = button,
        Placement = PlacementMode.Bottom,
        StaysOpen = false
      };

      button.Click += (_, _) =>
      {
        var hasDate = DateTime.TryParse(editor.Text, out var current) && current != DateTime.MinValue;
        calendar.SelectedDate = hasDate ? current.Date : null;
        calendar.DisplayDate = hasDate ? current.Date : DateTime.Today;
        calendar.DisplayMode = CalendarMode.Month;
        popup.IsOpen = true;
        calendar.Focus();
      };
      calendar.SelectedDatesChanged += (_, _) =>
      {
        if (!popup.IsOpen || !calendar.SelectedDate.HasValue)
          return;

        var date = calendar.SelectedDate.Value;
        if (DateTime.TryParse(editor.Text, out var current))
          date = DateTime.SpecifyKind(date.Add(current.TimeOfDay), current.Kind);
        editor.Text = date.ToString("O", CultureInfo.InvariantCulture);
        popup.IsOpen = false;
        editor.Focus();
      };
      calendar.PreviewKeyDown += (_, e) =>
      {
        if (e.Key == Key.Escape)
        {
          popup.IsOpen = false;
          button.Focus();
          e.Handled = true;
        }
      };

      var panel = new DockPanel();
      DockPanel.SetDock(button, Dock.Right);
      panel.Children.Add(button);
      panel.Children.Add(popup);
      panel.Children.Add(editor);
      return panel;
    }

    private void SetValue(QueryParameter parameter, string text)
    {
      parameter.TextValue = parameter.Type == QueryParameter.DataType.DateTime && string.IsNullOrWhiteSpace(text)
        ? UnspecifiedDateValue
        : text;
      ClearValidation();
    }

    private void ClearValidation()
    {
      validationPanel.Visibility = Visibility.Collapsed;
      validationMessage.Text = string.Empty;
    }

    private void Replace_Click(object sender, RoutedEventArgs e)
    {
      var errors = new List<string>();
      foreach (var draft in _drafts)
      {
        var parameter = draft.Value;
        if (parameter.Type == QueryParameter.DataType.DateTime && string.IsNullOrWhiteSpace(parameter.TextValue))
          parameter.TextValue = UnspecifiedDateValue;

        try
        {
          parameter.GetValue();
        }
        catch (Exception ex) when (ex is FormatException || ex is OverflowException || ex is ArgumentNullException)
        {
          errors.Add($"参数“{parameter.Name}”的值不是有效的{QueryParameter.TypeLabel(parameter.Type)}。");
        }
      }

      if (errors.Count > 0)
      {
        validationMessage.Text = string.Join(Environment.NewLine, errors);
        validationPanel.Visibility = Visibility.Visible;
        return;
      }

      foreach (var draft in _drafts)
        draft.Original.Overwrite(draft.Value);

      DialogResult = true;
    }

    private void Ignore_Click(object sender, RoutedEventArgs e)
    {
      IgnoreAll = true;
      DialogResult = true;
    }
  }
}
