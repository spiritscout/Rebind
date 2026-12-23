using System.Text.RegularExpressions;
using AngleSharp.Dom;

namespace Rebind.Core.Reading;

// Makes a book's own links work on one page: ids get a chapter prefix, links to other files point within the page
public class LinkResolver
{
    // An id attribute, as AngleSharp writes them inside paragraph HTML
    private static readonly Regex InlineId = new(@"\sid=""([^""]*)""");

    private readonly IReadOnlyList<Chapter> _chapters;

    // Which chapter number each source file became
    private readonly Dictionary<string, int> _numbers = new();

    // Every id that survived reading, as "path#id", so a link can tell whether its target exists
    private readonly HashSet<string> _knownIds = new();

    public LinkResolver(IReadOnlyList<Chapter> chapters)
    {
        _chapters = chapters;
        for (var i = 0; i < chapters.Count; i++)
        {
            var path = chapters[i].SourcePath;
            if (path is null)
                continue;

            _numbers[path] = i + 1;
            CollectIds(chapters[i].Content, path);
        }
    }

    public List<Chapter> Resolve()
    {
        var resolved = new List<Chapter>();
        for (var i = 0; i < _chapters.Count; i++)
        {
            var chapter = _chapters[i];
            var content = RewriteBlocks(chapter.Content, i + 1, chapter.SourcePath);
            resolved.Add(chapter with { Content = content });
        }
        return resolved;
    }

    // Records every id in a chapter: on blocks, inside paragraph HTML, and inside quotes
    private void CollectIds(IReadOnlyList<Block> blocks, string path)
    {
        foreach (var block in blocks)
        {
            foreach (var id in block.Ids)
            {
                _knownIds.Add($"{path}#{id}");
            }

            if (block is Paragraph paragraph)
            {
                foreach (Match match in InlineId.Matches(paragraph.Html))
                {
                    _knownIds.Add($"{path}#{match.Groups[1].Value}");
                }
            }
            else if (block is BlockQuote quote)
            {
                CollectIds(quote.Content, path);
            }
        }
    }

    // Prefixes the ids on each block and inside paragraph HTML, recursing into quotes
    private List<Block> RewriteBlocks(IReadOnlyList<Block> blocks, int number, string? path)
    {
        var rewritten = new List<Block>();
        foreach (var block in blocks)
        {
            var ids = block.Ids.Select(id => Prefixed(number, id)).ToList();
            Block updated = block with { Ids = ids };

            if (updated is Paragraph paragraph)
                updated = paragraph with { Html = RewriteHtml(paragraph.Html, number, path) };
            else if (updated is BlockQuote quote)
                updated = quote with { Content = RewriteBlocks(quote.Content, number, path) };

            rewritten.Add(updated);
        }
        return rewritten;
    }

    // Ids inside a paragraph's own HTML. Only parsed when there's something to change
    private string RewriteHtml(string html, int number, string? path)
    {
        if (!html.Contains("id=") && !html.Contains("href="))
            return html;

        var body = XhtmlDocument.Parse(html).Body!;

        // Links first: a dead link may turn into a span that keeps its id, which then gets prefixed below
        foreach (var link in body.QuerySelectorAll("a[href]").ToList())
        {
            RewriteLink(link, path);
        }

        foreach (var element in body.QuerySelectorAll("[id]"))
        {
            element.Id = Prefixed(number, element.Id!);
        }
        return body.InnerHtml;
    }

    // Points a link within page, or unwraps it if its target not in book
    private void RewriteLink(IElement link, string? path)
    {
        var href = link.GetAttribute("href")!;

        // Web addresses & mail links stay as is
        if (href.Contains(':') || path is null)
            return;

        var hash = href.IndexOf('#');
        var file = hash >= 0 ? href[..hash] : href;
        var fragment = hash >= 0 ? href[(hash + 1)..] : "";

        // "#x" on its own means somewhere in this same file
        var targetPath = file.Length == 0 ? path : EpubPath.Resolve(path, file);

        if (_numbers.TryGetValue(targetPath, out var target))
        {
            // The exact spot if we kept its id, otherwise the start of that chapter
            if (fragment.Length > 0 && _knownIds.Contains($"{targetPath}#{fragment}"))
                link.SetAttribute("href", "#" + Prefixed(target, fragment));
            else
                link.SetAttribute("href", $"#chapter-{target}");
            return;
        }

        // Target isn't in the book: keep the text, drop the link, keep any id it had
        if (string.IsNullOrEmpty(link.Id))
        {
            link.Replace(link.ChildNodes.ToArray());
        }
        else
        {
            var span = link.Owner!.CreateElement("span");
            span.Id = link.Id;
            span.Append(link.ChildNodes.ToArray());
            link.Replace(span);
        }
    }

    // "page4" in chapter 7 becomes "c7-page4", unique across the page and clear of Rebind's own ids
    private static string Prefixed(int number, string id)
    {
        return $"c{number}-{id}";
    }
}