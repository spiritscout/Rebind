using System.Net;
using System.Text.RegularExpressions;

namespace Rebind.Core.Reading;

// Approximate word count over a book's text. AO3 books use AO3's own figure instead.
public static class WordCounter
{
    private static readonly Regex Tags = new("<[^>]+>");

    public static int Count(IReadOnlyList<Chapter> chapters)
    {
        var total = 0;
        foreach (var chapter in chapters)
        {
            total += CountBlocks(chapter.Content);
        }
        return total;
    }

    private static int CountBlocks(IReadOnlyList<Block> blocks)
    {
        var total = 0;
        foreach (var block in blocks)
        {
            if (block is Paragraph paragraph)
                total += CountWords(paragraph.Html);
            else if (block is BlockQuote quote)
                total += CountBlocks(quote.Content);
        }
        return total;
    }

    // Tags are removed (a <br> becomes a space), entities decoded, then split on whitespace
    private static int CountWords(string html)
    {
        var withoutTags = Tags.Replace(html, tag => tag.Value.StartsWith("<br") ? " " : "");
        var text = WebUtility.HtmlDecode(withoutTags);
        var words = text.Split(default(char[]), StringSplitOptions.RemoveEmptyEntries);
        return words.Length;
    }
}