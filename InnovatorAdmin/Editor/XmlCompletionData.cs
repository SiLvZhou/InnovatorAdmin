// <file>
//     <copyright see="prj:///doc/copyright.txt"/>
//     <license see="prj:///doc/license.txt"/>
//     <owner name="Matthew Ward" email="mrward@users.sourceforge.net"/>
//     <version>$Revision: 1965 $</version>
// </file>

using System;

namespace InnovatorAdmin.Editor
{
  /// <summary>
  /// Holds the text for  namespace, child element or attribute
  /// autocomplete (intellisense).
  /// </summary>
  public class XmlCompletionData : BasicCompletionData
  {
    string defaultValue;
    DataType dataType = DataType.XmlElement;

    /// <summary>
    /// The type of text held in this object.
    /// </summary>
    public enum DataType
    {
      XmlElement = 1,
      XmlAttribute = 2,
      NamespaceUri = 3,
      XmlAttributeValue = 4
    }

    public XmlCompletionData() { }

    public XmlCompletionData(string text)
      : this(text, String.Empty, DataType.XmlElement)
    {
    }

    public XmlCompletionData(string text, string description)
      : this(text, description, DataType.XmlElement)
    {
    }

    public XmlCompletionData(string text, DataType dataType)
      : this(text, String.Empty, dataType)
    {
    }

    public XmlCompletionData(string text, string description, DataType dataType)
    {
      this.Text = text;
      this.Description = description;
      this.dataType = dataType;
    }

    public XmlCompletionData(string text, string description, DataType dataType, string defaultValue)
    {
      this.Text = text;
      this.Description = description;
      this.dataType = dataType;
      this.defaultValue = defaultValue;
    }

    public string DefaultValue
    {
      get
      {
        return defaultValue;
      }
    }

    public override System.Windows.Media.ImageSource Image
    {
      get
      {
        if (base.Image == null)
        {
          switch (this.dataType)
          {
            case DataType.XmlElement:
              return Icons.XmlTag16.Wpf;
            case DataType.XmlAttribute:
              return Icons.Field16.Wpf;
            default:
              return Icons.EnumValue16.Wpf;
          }
        }
        return base.Image;
      }
      set { base.Image = value; }
    }

    public int CompareTo(object obj)
    {
      if ((obj == null) || !(obj is XmlCompletionData))
      {
        return -1;
      }
      return this.Text.CompareTo(((XmlCompletionData)obj).Text);
    }
  }
}
