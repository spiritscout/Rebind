using System.IO.Compression;
using AngleSharp.Html.Parser;
using AngleSharp.Dom;

namespace Rebind.Core.Reading;

public class ChapterReader
{
    private readonly ZipArchive _archive;

    public ChapterReader(ZipArchive archive)
    {
        _archive = archive;
    }

    private static readonly Dictionary<string, int> HeadingClassLevels = new()
    {
        ["pt"] = 1,
        ["ct"] = 2,
        ["chapter-title"] = 2,
        ["heading"] = 2,
    };

    // Minimal set of chars signifying scene breaks - ambiguous cases like '-' excluded
    private static readonly HashSet<char> SceneBreakGlyphs =
    [
        '✦', '✧', '★', '☆', '❖', '◆', '◇', '•', '·', '∗', '*', '⁂', '†', '‡', '#'
    ];

    // Walk into these and splice blocks in
    private static readonly HashSet<string> TransparentWrappers =
    [
        "DIV", "SECTION", "BODY", "ARTICLE", "MAIN", "HGROUP", "FOOTER",
    ];

    public Chapter Read(SpineEntry entry)
    {
        // Locate content file - A null here is the missing-spine-target case
        // flagged earlier (Jekyll chapter-4) - clear error not silent crash.
        var contentEntry = _archive.GetEntry(entry.Path);
        if (contentEntry is null)
            throw new InvalidOperationException($"Content file not found in archive at path: {entry.Path}");

        // Read markup as string - StreamReader defaults to UTF-8, which
        // every specimen so far is - watch for edge cases later
        string html;
        using (var stream = contentEntry.Open())
        using (var streamReader = new StreamReader(stream))
        {
            html = streamReader.ReadToEnd();
        }

        // parse markup into queryable DOM.
        var parser = new HtmlParser();
        var document = parser.ParseDocument(html);

        // Walk block elements in document order, dispatch through recognisers.
        var blocks = WalkNest(document.Body!);
        blocks = ResolveImages(blocks, entry.Path);

        // Nav title for now, using in file headings is still in TODO
        return new Chapter(entry.Title, blocks);
    }

    // Parses loose HTML fragment, like OPF description, into blocks
    public static List<Block> ReadFragment(string html)
    {
        var parser = new HtmlParser();
        var document = parser.ParseDocument(html);
        var body = document.Body!;

        // description w/ no text at all
        if (string.IsNullOrWhiteSpace(body.TextContent))
            return [];

        // Bare text at the top level is invisible to the walk, so keep it all as one paragraph
        var hasBareText = body.ChildNodes.Any(node =>
            node.NodeType == NodeType.Text && !string.IsNullOrWhiteSpace(node.TextContent));
        if (hasBareText)
            return [new Paragraph(body.InnerHtml.Trim())];

        var blocks = WalkNest(body);
        return blocks;
    }
    // Walks an element parsed elsewhere, like AO3's text div
    internal static List<Block> ReadElement(IElement element)
    {
        var blocks = WalkNest(element);
        return blocks;
    }

    // Img srcs are relative to chapter file, so convert to archive paths
    internal static List<Block> ResolveImages(IReadOnlyList<Block> blocks, string chapterPath)
    {
        var resolved = new List<Block>();
        foreach (var block in blocks)
        {
            if (block is BookImage image)
                resolved.Add(image with { Source = EpubPath.Resolve(chapterPath, image.Source) });
            else if (block is BlockQuote quote)
                resolved.Add(quote with { Content = ResolveImages(quote.Content, chapterPath) });
            else
                resolved.Add(block);
        }
        return resolved;
    }

    // Walks element's children in order through recognisers
    // wrappers spliced in, blockquotes wrapped 
    private static List<Block> WalkNest(IElement parent)
    {
        var blocks = new List<Block>();

        foreach (var element in parent.Children)
        {
            var imageBlocks = RecogniseImage(element);
            if (imageBlocks is not null)
            {
                blocks.AddRange(imageBlocks);
                continue;
            }

            var sceneBreakBlocks = RecogniseSceneBreak(element);
            if (sceneBreakBlocks is not null)
            {
                blocks.AddRange(sceneBreakBlocks);
                continue;
            }

            var headingBlocks = RecogniseHeading(element);
            if (headingBlocks is not null)
            {
                blocks.AddRange(headingBlocks);
                continue;
            }

            if (element.TagName == "P")
            {
                blocks.Add(new Paragraph(element.InnerHtml));
                continue;
            }
            
            if (element.TagName == "BLOCKQUOTE")
            {
                var quoted = WalkNest(element);
                if (quoted.Count > 0)
                    blocks.Add(new BlockQuote(quoted));
                continue;
            }

            if (TransparentWrappers.Contains(element.TagName))
            {
                blocks.AddRange(WalkNest(element));
            }
        }

        return blocks;
    }

    // Recognises an element holding only imgs, no txt
    // Runs on any element
    private static List<Block>? RecogniseImage(IElement element)
    {
        var images = element.QuerySelectorAll("img");
        if (images.Length == 0 || !string.IsNullOrWhiteSpace(element.TextContent))
            return null;

        var blocks = new List<Block>();
        foreach (var img in images)
        {
            var src = img.GetAttribute("src") ?? "";
            var alt = img.GetAttribute("alt");
            blocks.Add(new BookImage(src, alt));
        }
        return blocks;
    }

    // Heading text  normalised - TextContent unwraps any inner <a>/<abbr>/ <strong>/<em> to plain text
    internal static string CleanHeadingText(IElement element)
    {
        var text = element.TextContent.Replace('\u00A0', ' ');
        var parts = text.Split(default(char[]), StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" ", parts);
    }

    // Recognises heading by two signals -  semantic <h1>-<h6> or <p>, class maps to a level    
    private static List<Block>? RecogniseHeading(IElement element)
    {
        int? level = null;

        var tag = element.TagName;

        // semantic heading. TagName is uppercase ("H2").
        if (tag.Length == 2 && tag[0] == 'H' && tag[1] is >= '1' and <= '6')
        {
            level = tag[1] - '0';
        }
        // classed <p>. First class that maps wins.
        else if (tag == "P")
        {
            foreach (var cls in element.ClassList)
            {
                if (HeadingClassLevels.TryGetValue(cls, out var mapped))
                {
                    level = mapped;
                    break;
                }
            }
        }

        if (level is null)
            return null;
        
        var text = CleanHeadingText(element);
        if (string.IsNullOrEmpty(text))
            return null;

        return new List<Block> { new Heading(level.Value, text) };
    }

    // recognises scene breaks - by <hr> or paragraph of only scene break glyphs
    private static List<Block>? RecogniseSceneBreak(IElement element)
    {
        // Signal 1, <hr> 
        if (element.TagName == "HR")
            return [new SceneBreak()];

        // Signal 2, glyph-only
        if (element.TagName != "P")
            return null;

        var stripped = new string(element.TextContent
            .Where(c => !char.IsWhiteSpace(c))
            .ToArray());

        // Empty check, discouts spacing fillers
        if (stripped.Length == 0)
            return null;

        foreach (var c in stripped)
        {
            if (!SceneBreakGlyphs.Contains(c))
                return null;
        }

        return [new SceneBreak()];
    }

}
