using InnovatorAdmin.Documentation;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;

namespace InnovatorAdmin.Editor
{
  internal static class Tooltips
  {
    private static Run ColoredRun(string text, string brush)
    {
      var run = new Run(text);
      run.SetResourceReference(TextElement.ForegroundProperty, brush);
      return run;
    }

    public static object Property(Property property)
    {
      if (property == null)
        return null;

      return FormatText.Invoke(() =>
      {
        var block = new TextBlock()
        {
          TextWrapping = TextWrapping.Wrap
        };
        block.Inlines.Add(ColoredRun("属性 ", "WorkspaceSecondaryText"));
        block.Inlines.Add(new Run(property.Name)
        {
          FontWeight = FontWeights.SemiBold
        });

        if (!string.IsNullOrEmpty(property.Label))
          block.Inlines.Add(new Run(" (" + property.Label + ")"));
        block.Inlines.Add(new Run(": "));

        block.Inlines.Add(ColoredRun(property.TypeDisplay(), "WorkspaceBluePressed"));

        if (!string.IsNullOrEmpty(property.Description))
        {
          block.Inlines.Add(new LineBreak());
          block.Inlines.Add(new Run(property.Description));
        }

        return block;
      });
    }

    public static object ItemType(ItemType itemType)
    {
      if (itemType == null)
        return null;

      return FormatText.Invoke(() =>
      {
        var block = new TextBlock()
        {
          TextWrapping = TextWrapping.Wrap
        };
        var typeName = "项类型";
        if (itemType.IsPolymorphic)
          typeName = "多态项类型";
        else if (itemType.IsRelationship)
          typeName = "关系类型";
        block.Inlines.Add(ColoredRun(typeName + " ", "WorkspaceSecondaryText"));
        block.Inlines.Add(new Run(itemType.Name)
        {
          FontWeight = FontWeights.SemiBold
        });

        if (!string.IsNullOrEmpty(itemType.Label ?? itemType.TabLabel))
          block.Inlines.Add(new Run(" (" + (itemType.Label ?? itemType.TabLabel) + ")"));

        if (itemType.IsRelationship)
        {
          block.Inlines.Add(new Run(": "));
          block.Inlines.Add(ColoredRun((itemType.SourceTypeName ?? "null") + " → " + (itemType.RelatedTypeName ?? "null"),
            "WorkspaceBluePressed"));
        }

        if (!string.IsNullOrEmpty(itemType.Description))
        {
          block.Inlines.Add(new LineBreak());
          block.Inlines.Add(new Run(itemType.Description));
        }

        return block;
      });
    }

    public static object Documentation(OperationElement documentation, string type)
    {
      if (documentation == null)
        return null;

      return FormatText.Invoke(() =>
      {
        var block = new TextBlock()
        {
          TextWrapping = TextWrapping.Wrap
        };
        block.Inlines.Add(ColoredRun(type + " ", "WorkspaceSecondaryText"));
        block.Inlines.Add(new Run(documentation.Name)
        {
          FontWeight = FontWeights.SemiBold
        });

        if (documentation.ValueTypes.Any(t => t.Type != AmlDataType.Unknown))
        {
          block.Inlines.Add(new Run(": "));
          block.Inlines.Add(ColoredRun(string.Join("|", documentation.ValueTypes
            .Where(t => t.Type != AmlDataType.Unknown)
            .Select(v =>
            {
              var typeString = v.Type.ToString();
              typeString = typeString.Substring(0, 1).ToLowerInvariant() + typeString.Substring(1);
              if (!string.IsNullOrEmpty(v.Source))
                typeString += "[" + v.Source + "]";
              else if (v.Values.Any())
                typeString += "[" + string.Join("|", v.Values) + "]";
              return typeString;
            })), "WorkspaceBluePressed"));
        }

        var visitor = new TooltipElementVisitor();
        var content = new List<DependencyObject>() { block };
        content.AddRange(documentation.Summary
          .Select(e => e.Visit(visitor))
          .ToList());
        return visitor.GetBlock(content);
      });
    }
  }
}
