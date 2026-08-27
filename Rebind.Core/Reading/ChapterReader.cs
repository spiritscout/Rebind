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
        "DIV", "SECTION", "BODY", "ARTICLE", "MAIN", "HGROUP",
    ];

    public Chapter Read(SpineEntry entry)
    {
        // Locate the content file. A null here is the missing-spine-target case
        // the spec flagged (Jekyll chapter-4): a clear error, not a silent crash.
        var contentEntry = _archive.GetEntry(entry.Path);
        if (contentEntry is null)
            throw new InvalidOperationException($"Content file not found in archive at path: {entry.Path}");

        // Read the markup as a string. StreamReader defaults to UTF-8, which
        // every specimen so far is; a latent assumption if an exotic one appears.
        string html;
        using (var stream = contentEntry.Open())
        using (var streamReader = new StreamReader(stream))
        {
            html = streamReader.ReadToEnd();
        }

        // First AngleSharp contact: parse the markup into a queryable DOM.
        var parser = new HtmlParser();
        var document = parser.ParseDocument(html);

        // Walk block elements in document order, dispatch through recognisers.
        var blocks = new List<Block>();
        foreach (var element in document.QuerySelectorAll("p, h1, h2, h3, h4, h5, h6, hr"))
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

            blocks.Add(new Paragraph(element.InnerHtml));
        }

        // Nav title used directly for slice one. In-file-heading-vs-nav-title
        // preference is deferred to the Heading recogniser, which can't run until
        // headings are being parsed anyway
        return new Chapter(entry.Title, blocks);
    }

    // Walks an element's children in order, dispatching each through the
    // recognisers. Recurses into wrappers so nested content is reached.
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

            if (TransparentWrappers.Contains(element.TagName))
            {
                blocks.AddRange(WalkNest(element));
            }
        }

        return blocks;
    }

    // Recognises an image-only paragraph: one or more <img> and no prose text.
    // Returns one BookImage per image, or null if this <p> is not image-only,
    // in which case the caller treats it as an ordinary Paragraph.
    private static List<Block>? RecogniseImage(IElement p)
    {
        var images = p.QuerySelectorAll("img");
        if (images.Length == 0 || !string.IsNullOrWhiteSpace(p.TextContent))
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

    // Heading text, normalised. TextContent unwraps any inner <a>/<abbr>/ <strong>/<em> to plain text
    private static string CleanHeadingText(IElement element)
    {
        var text = element.TextContent.Replace('\u00A0', ' ');
        var parts = text.Split(default(char[]), StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" ", parts);
    }

    // Recognises a heading by two signals; a semantic <h1>-<h6> or a <p>, class maps to a level    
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
