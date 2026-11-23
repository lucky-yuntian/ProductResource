using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using ProductResource.Contracts;

namespace ProductResource.Client;

// 只读富文本保留字段高亮，同时支持鼠标选择和 Ctrl+C。
public sealed class SelectableDetailText : RichTextBox
{
    private static readonly Brush OeMatchBrush = new SolidColorBrush(Color.FromRgb(21, 101, 192));

    public string Text
    {
        get => new TextRange(Document.ContentStart, Document.ContentEnd).Text.TrimEnd('\r', '\n');
        set => Paint(this, value, "");
    }

    public SelectableDetailText()
    {
        IsReadOnly = true;
        SetResourceReference(ForegroundProperty, "App.Brush.Text");
        BorderThickness = new Thickness(0);
        Padding = new Thickness(0);
        Background = Brushes.Transparent;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Document.PagePadding = new Thickness(0);
        Document.Blocks.Clear();
    }

    public static void Paint(SelectableDetailText box, string? value, string query, bool compact = false)
    {
        box.Document.Blocks.Clear();
        var paragraph = new Paragraph { Margin = new Thickness(0) };
        var text = value ?? "";
        var offset = 0;
        foreach (var (start, length) in SearchHighlights.Find(text, query, compact))
        {
            if (start > offset) paragraph.Inlines.Add(new Run(text[offset..start]));
            paragraph.Inlines.Add(new Run(text.Substring(start, length)) { Background = Brushes.Gold, Foreground = Brushes.Black, FontWeight = FontWeights.SemiBold });
            offset = start + length;
        }
        if (offset < text.Length) paragraph.Inlines.Add(new Run(text[offset..]));
        if (paragraph.Inlines.Count == 0) paragraph.Inlines.Add(new Run(""));
        box.Document.Blocks.Add(paragraph);
    }

    public static void PaintMatchedOes(SelectableDetailText box, IEnumerable<string>? values, string query)
    {
        box.Document.Blocks.Clear();
        var paragraph = new Paragraph { Margin = new Thickness(0) };
        var oes = values?.Where(value => !string.IsNullOrWhiteSpace(value)).ToArray() ?? [];
        if (oes.Length == 0)
        {
            paragraph.Inlines.Add(new Run("—") { Foreground = Brushes.Black });
        }
        else
        {
            for (var index = 0; index < oes.Length; index++)
            {
                if (index > 0) paragraph.Inlines.Add(new Run("、") { Foreground = Brushes.Black });
                var value = oes[index];
                var ranges = SearchHighlights.Find(value, query, compact: true);
                if (ranges.Count == 0)
                {
                    paragraph.Inlines.Add(new Run(value) { Foreground = Brushes.Black });
                    continue;
                }

                var offset = 0;
                foreach (var (start, length) in ranges)
                {
                    if (start > offset)
                        paragraph.Inlines.Add(new Run(value[offset..start]) { Foreground = Brushes.Black });
                    paragraph.Inlines.Add(new Run(value.Substring(start, length))
                    {
                        Foreground = OeMatchBrush,
                        FontWeight = FontWeights.SemiBold
                    });
                    offset = start + length;
                }
                if (offset < value.Length)
                    paragraph.Inlines.Add(new Run(value[offset..]) { Foreground = Brushes.Black });
            }
        }

        box.Document.Blocks.Add(paragraph);
    }
}
