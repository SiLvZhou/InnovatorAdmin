using InnovatorAdmin.Editor;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace InnovatorAdmin.Controls
{
  public partial class PropertyEditor : UserControl
  {
    private sealed record Field(PropertyDescriptor Property, FrameworkElement Input, Func<object> Read);
    private sealed record Edit(PropertyDescriptor Property, object Original, object Value);

    private readonly List<Field> _fields = new List<Field>();
    private object _source;

    public PropertyEditor()
    {
      InitializeComponent();
    }

    internal void SetSource(object source, IPropertyFilter filter = null)
    {
      _source = source;
      _fields.Clear();
      fieldsGrid.Children.Clear();
      fieldsGrid.RowDefinitions.Clear();
      emptyFields.Visibility = Visibility.Visible;
      if (source == null)
        return;

      var properties = TypeDescriptor.GetProperties(source).Cast<PropertyDescriptor>()
        .Where(property => property.IsBrowsable && (filter == null || filter.Contains(property)))
        .OrderBy(property => property.DisplayName, StringComparer.CurrentCulture);
      foreach (var property in properties)
      {
        var field = CreateField(property, property.GetValue(source));
        if (!property.IsReadOnly)
          _fields.Add(field);

        var row = fieldsGrid.RowDefinitions.Count;
        fieldsGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var caption = new Label
        {
          Content = property.DisplayName,
          Target = field.Input is FilePathControl path ? path.Input : field.Input,
          Padding = new Thickness(0, 4, 12, 0),
          VerticalAlignment = VerticalAlignment.Top
        };
        field.Input.Margin = new Thickness(0, 0, 0, 8);
        field.Input.ToolTip = string.IsNullOrEmpty(property.Description) ? null : property.Description;
        AutomationProperties.SetName(caption.Target, property.DisplayName);
        Grid.SetRow(caption, row);
        Grid.SetRow(field.Input, row);
        Grid.SetColumn(field.Input, 1);
        fieldsGrid.Children.Add(caption);
        fieldsGrid.Children.Add(field.Input);
      }
      if (fieldsGrid.RowDefinitions.Count > 0)
        emptyFields.Visibility = Visibility.Collapsed;
    }

    internal bool TryApply(out string error, Action confirm = null)
    {
      var edits = new List<Edit>(_fields.Count);
      foreach (var field in _fields)
      {
        try
        {
          edits.Add(new Edit(field.Property, field.Property.GetValue(_source), field.Read()));
        }
        catch (Exception)
        {
          error = $"请为「{field.Property.DisplayName}」输入有效的值。";
          field.Input.Focus();
          return false;
        }
      }

      var applied = 0;
      try
      {
        for (; applied < edits.Count; applied++)
          edits[applied].Property.SetValue(_source, edits[applied].Value);
        confirm?.Invoke();
        error = null;
        return true;
      }
      catch (Exception ex)
      {
        for (var index = Math.Min(applied, edits.Count - 1); index >= 0; index--)
        {
          try { edits[index].Property.SetValue(_source, edits[index].Original); }
          catch (Exception) { }
        }
        error = ex.InnerException?.Message ?? ex.Message;
        return false;
      }
    }

    private static Field CreateField(PropertyDescriptor property, object value)
    {
      var nullableType = Nullable.GetUnderlyingType(property.PropertyType);
      var type = nullableType ?? property.PropertyType;
      if (property.IsReadOnly)
        return new Field(property, new TextBlock { Text = Format(property, value), TextWrapping = TextWrapping.Wrap }, () => value);
      if (property.Attributes[typeof(ParamControlAttribute)] is ParamControlAttribute options
        && options.ControlType == typeof(FilePathControl))
      {
        var path = new FilePathControl { Text = (string)value };
        path.SetOptions(options.Options);
        return new Field(property, path, () => path.Text);
      }
      if (type == typeof(bool))
      {
        var check = new CheckBox
        {
          IsThreeState = nullableType != null,
          IsChecked = (bool?)value,
          HorizontalAlignment = HorizontalAlignment.Left,
          Padding = new Thickness(0, 5, 0, 4)
        };
        return new Field(property, check, () => check.IsChecked);
      }
      if (type == typeof(DateTime))
      {
        var date = (DateTime?)value;
        var picker = new DatePicker { SelectedDate = date == DateTime.MinValue ? null : date };
        return new Field(property, picker, () => picker.SelectedDate ?? (nullableType == null ? DateTime.MinValue : null));
      }
      if (type.IsEnum)
      {
        var choices = new ComboBox { ItemsSource = Enum.GetValues(type), SelectedItem = value, Padding = new Thickness(6, 4, 6, 4) };
        return new Field(property, choices, () => choices.SelectedItem);
      }

      var text = new TextBox { Text = Format(property, value), Padding = new Thickness(6, 4, 6, 4) };
      return new Field(property, text, () => type == typeof(string) ? text.Text
        : nullableType != null && string.IsNullOrWhiteSpace(text.Text) ? null
        : property.Converter.ConvertFromString(null, CultureInfo.CurrentCulture, text.Text));
    }

    private static string Format(PropertyDescriptor property, object value) => value == null ? string.Empty
      : property.Converter.ConvertToString(null, CultureInfo.CurrentCulture, value);
  }
}
