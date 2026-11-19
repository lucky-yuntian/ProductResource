using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ProductResource.Contracts;

namespace ProductResource.Client;

// 由绑定值生成行内高亮，不更改单元格尺寸或原始字段内容。
public sealed class HighlightedTextBlock : TextBlock
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(string), typeof(HighlightedTextBlock), new PropertyMetadata("", Changed));
    public static readonly DependencyProperty QueryProperty = DependencyProperty.Register(nameof(Query), typeof(string), typeof(HighlightedTextBlock), new PropertyMetadata("", Changed));
    public static readonly DependencyProperty CompactProperty = DependencyProperty.Register(nameof(Compact), typeof(bool), typeof(HighlightedTextBlock), new PropertyMetadata(false, Changed));
    public string Value { get => (string)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public string Query { get => (string)GetValue(QueryProperty); set => SetValue(QueryProperty, value); }
    public bool Compact { get => (bool)GetValue(CompactProperty); set => SetValue(CompactProperty, value); }
    private static void Changed(DependencyObject target, DependencyPropertyChangedEventArgs args)
    {
        var block = (HighlightedTextBlock)target;
        Paint(block, block.Value, block.Query, block.Compact);
    }

    public static void Paint(TextBlock block, string? value, string query, bool compact = false)
    {
        var text = value ?? "";
        block.Inlines.Clear();
        var offset = 0;
        foreach (var (start, length) in SearchHighlights.Find(text, query, compact))
        {
            if (start > offset) block.Inlines.Add(new Run(text[offset..start]));
            block.Inlines.Add(new Run(text.Substring(start, length)) { Background = Brushes.Gold, Foreground = Brushes.Black, FontWeight = FontWeights.SemiBold });
            offset = start + length;
        }
        if (offset < text.Length) block.Inlines.Add(new Run(text[offset..]));
    }
}
