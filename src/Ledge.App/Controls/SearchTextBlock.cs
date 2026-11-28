namespace Ledge.App.Controls;

using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Text.RegularExpressions;
using Ledge.Core.Services;

/// <summary>Highlights only literal words present in an original note passage.</summary>
public sealed class SearchTextBlock : TextBlock
{
    public static readonly DependencyProperty ContentTextProperty = DependencyProperty.Register(nameof(ContentText), typeof(string), typeof(SearchTextBlock), new PropertyMetadata("", Refresh));
    public static readonly DependencyProperty QueryTextProperty = DependencyProperty.Register(nameof(QueryText), typeof(string), typeof(SearchTextBlock), new PropertyMetadata("", Refresh));
    public string ContentText { get => (string)GetValue(ContentTextProperty); set => SetValue(ContentTextProperty, value); }
    public string QueryText { get => (string)GetValue(QueryTextProperty); set => SetValue(QueryTextProperty, value); }
    private static void Refresh(DependencyObject source, DependencyPropertyChangedEventArgs e)
    {
        var block = (SearchTextBlock)source;
        var content = block.ContentText ?? "";
        var terms = KeywordSearch.Tokens(block.QueryText ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        block.Inlines.Clear();
        var offset = 0;
        foreach (Match match in Regex.Matches(content, @"\b[a-zA-Z0-9]+\b"))
        {
            if (!terms.Contains(match.Value)) continue;
            block.Inlines.Add(new Run(content[offset..match.Index]));
            var run = new Run(match.Value) { FontWeight = FontWeights.SemiBold };
            run.SetResourceReference(ForegroundProperty, "AccentReadableBrush");
            block.Inlines.Add(run);
            offset = match.Index + match.Length;
        }
        block.Inlines.Add(new Run(content[offset..]));
    }
}
