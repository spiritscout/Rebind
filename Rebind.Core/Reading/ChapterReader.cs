using System.IO.Compression;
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
        // Part pages
        ["pt"] = 1,
        ["part-num"] = 1,
        ["part-title"] = 1,

        // Chapters & other page titles
        ["ct"] = 2,
        ["chapter-title"] = 2,
        ["heading"] = 2,
        ["chap-num"] = 2,
        ["chap-numa"] = 2,
        ["chap-title"] = 2,
        ["fm-title"] = 2,
        ["fm-title1"] = 2,

        // Subheadings within a page
        ["h1"] = 3,
        ["aph"] = 3,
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
        // Reads & parses file, w/ XHTML's self-closing tags made safe for HTML parser
        var document = XhtmlDocument.Load(_archive, entry.Path);

        // Walk block elements in document order, dispatch through recognisers.
        var blocks = WalkNest(document.Body!);
        blocks = ResolveImages(blocks, entry.Path);

        // Nav title labels chapter index, in file headings stay in respective blocks
        return new Chapter(entry.Title, blocks) { SourcePath = entry.Path };
    }

    // Parses loose HTML fragment, like OPF description, into blocks
    public static List<Block> ReadFragment(string html)
    {
        var document = XhtmlDocument.Parse(html);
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
            else if (block is Paragraph paragraph && paragraph.Html.Contains("<img"))
                resolved.Add(paragraph with { Html = ResolveInlineImages(paragraph.Html, chapterPath) });
            else
                resolved.Add(block);
        }
        return resolved;
    }

    // Imgs inside sentences keep their src in paragraph HTML
    private static string ResolveInlineImages(string html, string chapterPath)
    {
        var body = XhtmlDocument.Parse(html).Body!;
        foreach (var img in body.QuerySelectorAll("img"))
        {
            var src = img.GetAttribute("src");
            if (src is not null)
                img.SetAttribute("src", EpubPath.Resolve(chapterPath, src));
        }
        return body.InnerHtml;
    }

    // Walks element's children in order through recognisers
    // wrappers spliced in, blockquotes wrapped, ids of skipped elements carried to the next block
    private static List<Block> WalkNest(IElement parent)
    {
        var blocks = new List<Block>();
        var pendingIds = new List<string>();

        foreach (var element in parent.Children)
        {
            var imageBlocks = RecogniseImage(element);
            if (imageBlocks is not null)
            {
                AddBlocks(blocks, WithElementId(imageBlocks, element), pendingIds);
                continue;
            }

            var sceneBreakBlocks = RecogniseSceneBreak(element);
            if (sceneBreakBlocks is not null)
            {
                AddBlocks(blocks, WithElementId(sceneBreakBlocks, element), pendingIds);
                continue;
            }

            var headingBlocks = RecogniseHeading(element);
            if (headingBlocks is not null)
            {
                AddBlocks(blocks, WithElementId(headingBlocks, element), pendingIds);
                continue;
            }

            if (element.TagName == "P")
            {
                AddBlocks(blocks, WithElementId([new Paragraph(element.InnerHtml)], element), pendingIds);
                continue;
            }

            if (element.TagName == "BLOCKQUOTE")
            {
                var quoted = WalkNest(element);
                if (quoted.Count > 0)
                    AddBlocks(blocks, WithElementId([new BlockQuote(quoted)], element), pendingIds);
                continue;
            }

            if (TransparentWrappers.Contains(element.TagName))
            {
                // A wrapper's id belongs to the first block inside it
                if (!string.IsNullOrEmpty(element.Id))
                    pendingIds.Add(element.Id);

                AddBlocks(blocks, WalkNest(element), pendingIds);
                continue;
            }

            // Anything else is skipped, but its id waits for the next block (mostly empty anchors)
            if (!string.IsNullOrEmpty(element.Id))
                pendingIds.Add(element.Id);
        }

        return blocks;
    }

    // element id goes on first block made from it
    private static List<Block> WithElementId(List<Block> blocks, IElement element)
    {
        if (blocks.Count == 0 || string.IsNullOrEmpty(element.Id))
            return blocks;

        blocks[0] = blocks[0] with { Ids = [.. blocks[0].Ids, element.Id] };
        return blocks;
    }

    // Adds new blocks, giving the first one any ids left by elements skipped
    private static void AddBlocks(List<Block> blocks, List<Block> added, List<string> pendingIds)
    {
        if (added.Count == 0)
            return;

        if (pendingIds.Count > 0)
        {
            added[0] = added[0] with { Ids = [.. pendingIds, .. added[0].Ids] };
            pendingIds.Clear();
        }
        blocks.AddRange(added);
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
