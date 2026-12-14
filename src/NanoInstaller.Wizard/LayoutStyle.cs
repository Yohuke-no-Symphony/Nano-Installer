using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using NanoInstaller.Core;

namespace NanoInstaller.Wizard;

internal static class LayoutStyle
{
    internal static PlanItem Resolve(PlanItem item, IReadOnlyDictionary<string, PlanItem> styles)
    {
        if (!styles.TryGetValue(item.Get("Style"), out var style))
        {
            return item;
        }
        var values = new Dictionary<string, string>(style.Values, StringComparer.OrdinalIgnoreCase);
        foreach (var field in item.Values)
        {
            values[field.Key] = field.Value;
        }
        return new(item.Id, values);
    }

    internal static int Number(PlanItem item, string key, int fallback = 0)
    {
        return int.TryParse(item.Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value : fallback;
    }

    internal static Control Apply(PlanItem item, Control content)
    {
        var control = Frame(item, content);
        control.Tag = item.Id;
        if (item.Values.ContainsKey("Width"))
        {
            control.Width = Number(item, "Width");
        }
        if (item.Values.ContainsKey("Height"))
        {
            control.Height = Number(item, "Height");
        }
        if (item.Values.ContainsKey("MinWidth"))
        {
            control.MinWidth = Number(item, "MinWidth");
        }
        if (item.Values.ContainsKey("MaxWidth"))
        {
            control.MaxWidth = Number(item, "MaxWidth");
        }
        if (item.Values.ContainsKey("MinHeight"))
        {
            control.MinHeight = Number(item, "MinHeight");
        }
        if (item.Values.ContainsKey("MaxHeight"))
        {
            control.MaxHeight = Number(item, "MaxHeight");
        }
        if (item.Values.TryGetValue("Margin", out var margin))
        {
            control.Margin = Thickness.Parse(margin);
        }
        if (Enum.TryParse<HorizontalAlignment>(item.Get("HorizontalAlignment"), out var horizontal))
        {
            control.HorizontalAlignment = horizontal;
        }
        if (Enum.TryParse<VerticalAlignment>(item.Get("VerticalAlignment"), out var vertical))
        {
            control.VerticalAlignment = vertical;
        }
        if (double.TryParse(item.Get("Opacity"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var opacity))
        {
            control.Opacity = opacity;
        }
        if (item.Values.TryGetValue("FontSize", out _))
        {
            control.SetValue(TextElement.FontSizeProperty, (double)Number(item, "FontSize"));
        }
        if (item.Values.TryGetValue("FontFamily", out var family))
        {
            control.SetValue(TextElement.FontFamilyProperty, new FontFamily(family));
        }
        if (Enum.TryParse<FontWeight>(item.Get("FontWeight"), out var weight))
        {
            control.SetValue(TextElement.FontWeightProperty, weight);
        }
        if (item.Values.TryGetValue("Foreground", out var foreground))
        {
            control.SetValue(TextElement.ForegroundProperty, Brush.Parse(foreground));
        }
        if (Enum.TryParse<TextAlignment>(item.Get("TextAlignment"), out var alignment))
        {
            switch (content)
            {
                case TextBlock text:
                    text.TextAlignment = alignment;
                    break;
                case TextBox input:
                    input.TextAlignment = alignment;
                    break;
                case ContentControl button:
                    button.HorizontalContentAlignment = alignment switch
                    {
                        TextAlignment.Right => HorizontalAlignment.Right,
                        TextAlignment.Center => HorizontalAlignment.Center,
                        _ => HorizontalAlignment.Left
                    };
                    break;
            }
        }
        return control;
    }

    private static Control Frame(PlanItem item, Control content)
    {
        if (!item.Values.ContainsKey("Padding") && !item.Values.ContainsKey("BorderThickness")
            && !item.Values.ContainsKey("BorderBrush") && !item.Values.ContainsKey("CornerRadius")
            && !item.Values.ContainsKey("Background"))
        {
            return content;
        }

        var control = content;
        if (content is not (Border or TemplatedControl))
        {
            if (content is Panel panel && item.Values.TryGetValue("Background", out var color)
                && !item.Values.ContainsKey("Padding") && !item.Values.ContainsKey("BorderThickness")
                && !item.Values.ContainsKey("BorderBrush") && !item.Values.ContainsKey("CornerRadius"))
            {
                panel.Background = Brush.Parse(color);
                return panel;
            }
            control = new Border { Child = content };
        }

        if (item.Values.TryGetValue("Background", out var background))
        {
            control.SetValue(Border.BackgroundProperty, Brush.Parse(background));
        }
        if (item.Values.TryGetValue("Padding", out var padding))
        {
            control.SetValue(Border.PaddingProperty, Thickness.Parse(padding));
        }
        if (item.Values.TryGetValue("BorderBrush", out var colorValue))
        {
            control.SetValue(Border.BorderBrushProperty, Brush.Parse(colorValue));
        }
        if (item.Values.TryGetValue("BorderThickness", out var thickness))
        {
            control.SetValue(Border.BorderThicknessProperty, Thickness.Parse(thickness));
        }
        if (item.Values.TryGetValue("CornerRadius", out var radius))
        {
            control.SetValue(Border.CornerRadiusProperty, CornerRadius.Parse(radius));
        }
        return control;
    }
}
