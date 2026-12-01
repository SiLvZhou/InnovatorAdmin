using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace InnovatorAdmin
{
  public class QueryParameter
  {
    public enum DataType
    {
      String,
      Boolean,
      DateTime,
      Decimal,
      Integer,
      Null
    }

    internal static string TypeLabel(DataType type) => type switch
    {
      DataType.String => "文本",
      DataType.Boolean => "布尔值",
      DataType.DateTime => "日期和时间",
      DataType.Decimal => "小数",
      DataType.Integer => "整数",
      DataType.Null => "空值",
      _ => type.ToString()
    };

    public string Name { get; set; }
    public string TextValue { get; set; }
    public DataType Type { get; set; }

    public object GetValue()
    {
      switch (this.Type)
      {
        case DataType.Boolean:
          if (this.TextValue == "1" || (this.TextValue ?? "").Equals("true", StringComparison.OrdinalIgnoreCase))
            return true;
          if (this.TextValue == "0" || (this.TextValue ?? "").Equals("false", StringComparison.OrdinalIgnoreCase))
            return false;
          throw new FormatException(string.Format("`{0}` 不是有效的布尔值。", TextValue));
        case DataType.DateTime:
          return DateTime.Parse(TextValue);
        case DataType.Decimal:
          return decimal.Parse(TextValue);
        case DataType.Integer:
          return long.Parse(TextValue);
        case DataType.Null:
          if (string.IsNullOrEmpty(this.TextValue))
            return null;
          throw new FormatException("类型为空值时，值必须为空。");
        default:
          return TextValue ?? string.Empty;
      }
    }

    public void Overwrite(QueryParameter value)
    {
      this.Name = value.Name;
      this.TextValue = value.TextValue;
      this.Type = value.Type;
    }
    public QueryParameter Clone()
    {
      return new QueryParameter()
      {
        Name = this.Name,
        TextValue = this.TextValue,
        Type = this.Type
      };
    }
  }
}
