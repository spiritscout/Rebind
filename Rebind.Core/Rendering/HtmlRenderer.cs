using System.Net;
using System.Text;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Rebind.Core.Rendering;

// Turns a Book into a standalone HTML page
public class HtmlRenderer
{
    // AO3's default stylesheets, in AO3 order, with media conditions its page uses
    private static readonly (string File, string Media)[] Stylesheets =
    [
        ("1_site_screen_.css", "screen"),
        ("4_site_midsize.handheld_.css", "only screen and (max-width: 62em), handheld"),
        ("5_site_narrow.handheld_.css", "only screen and (max-width: 42em), handheld"),
        ("6_site_speech_.css", "speech"),
        ("7_site_print_.css", "print"),
        ("rebind.css", "all"),
    ];

    // An image's src inside paragraph HTML, in three parts: before path, path, closing quote
    private static readonly Regex InlineImageSrc = new(@"(<img\b[^>]*?\ssrc="")([^""]*)("")");

    // A heading line that's only a number, e.g. "1", "XII", "3."
    private static readonly Regex BareNumber = new(@"^(\d+|[IVXLCDM]+)\.?$");

    // data - URLs for book images by archive path
    private IReadOnlyDictionary<string, string> _imageUrls = new Dictionary<string, string>();

    public string Render(Book book)
    {
        var html = new StringBuilder();

        _imageUrls = BuildImageUrls(book.Images);

        // Renderer is a display layer, missing title fallback is here
        var title = WebUtility.HtmlEncode(book.Title ?? "Untitled");

        html.AppendLine("<!DOCTYPE html>");
        if (book.Language is null)
            html.AppendLine("<html>");
        else
            html.AppendLine($"<html lang=\"{WebUtility.HtmlEncode(book.Language)}\">");

        html.AppendLine("<head>");
        html.AppendLine("<meta charset=\"utf-8\">");
        html.AppendLine("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1.0\">");
        html.AppendLine($"<title>{title}</title>");
        AppendStylesheets(html);
        html.AppendLine("</head>");
        html.AppendLine("<body>");

        html.AppendLine("""<div id="outer" class="wrapper">""");
        AppendHeader(html);
        html.AppendLine("""<div id="inner" class="wrapper">""");
        html.AppendLine("""<div id="main" class="works-show region" role="main">""");
        html.AppendLine("""<div class="work">""");      
        AppendActions(html, book.Chapters);   
        AppendWorkMeta(html, book);             
        html.AppendLine("""<div id="work-skin" class="wrapper">""");  
        html.AppendLine("""<div id="workskin">""");                   

        AppendPreface(html, title, book);

        html.AppendLine("""<div id="chapters" role="article">""");
        for (var i = 0; i < book.Chapters.Count; i++)
        {
            AppendChapter(html, book.Chapters[i], i + 1);
        }
        html.AppendLine("</div>"); // #chapters  
        AppendAfterword(html, book.Work.EndNotes);                     

        html.AppendLine("</div>"); // #workskin                      
        html.AppendLine("</div>"); // #work-skin                     
        html.AppendLine("</div>"); // .work     
        AppendFeedback(html);                   
        html.AppendLine("</div>"); // #main
        html.AppendLine("</div>"); // #inner
        html.AppendLine("</div>"); // #outer
        html.AppendLine("</body>");
        html.AppendLine("</html>");

        var page = html.ToString();
        return page;
    }

    // AO3's header - logo on left, then red navigation bar (w/ no links yet)
    private static void AppendHeader(StringBuilder html)
    {
        var logo = Assets.ReadDataUrl("logo_42.png", "image/png");

        html.AppendLine("""<header id="header" class="region">""");
        html.AppendLine("""<h1 class="heading">""");
        html.AppendLine($"""<a href="https://archiveofourown.org/"><span>Archive of Our Own</span><img alt="Archive of Our Own" class="logo" src="{logo}"></a>""");
        html.AppendLine("</h1>");
        html.AppendLine("""<nav aria-label="Site">""");
        html.AppendLine("""<ul class="primary navigation actions"></ul>""");
        html.AppendLine("</nav>");
        html.AppendLine("""<div class="clear"></div>""");
        html.AppendLine("</header>");
    }

    // Inlines stylesheets, points header texture at embedded copy
    private static void AppendStylesheets(StringBuilder html)
    {
        var headerTexture = Assets.ReadDataUrl("red-ao3.png", "image/png");

        foreach (var (file, media) in Stylesheets)
        {
            var css = Assets.ReadText(file)
                .Replace("/images/skins/textures/tiles/red-ao3.png", headerTexture);

            html.AppendLine($"<style media=\"{media}\">");
            html.AppendLine(css);
            html.AppendLine("</style>");
        }
    }

    // Each img as data: URL, the same way the logo is embedded
    private static Dictionary<string, string> BuildImageUrls(IReadOnlyDictionary<string, ImageAsset> images)
    {
        var urls = new Dictionary<string, string>();
        foreach (var (path, image) in images)
        {
            urls[path] = $"data:{image.MediaType};base64,{Convert.ToBase64String(image.Data)}";
        }
        return urls;
    }

    // Imgs inside a sentence get their data - URL, same as standalone ones
    private string EmbedInlineImages(string html)
    {
        if (!html.Contains("<img"))
            return html;

        return InlineImageSrc.Replace(html, match =>
        {
            var path = match.Groups[2].Value;
            if (!_imageUrls.TryGetValue(path, out var dataUrl))
                return match.Value;

            return match.Groups[1].Value + dataUrl + match.Groups[3].Value;
        });
    }

    // Actions row - only controls that work offline - Chapter Index is  native dropdown, no script
    private static void AppendActions(StringBuilder html, IReadOnlyList<Chapter> chapters)
    {
        html.AppendLine("""<h3 class="landmark heading">Actions</h3>""");
        html.AppendLine("""<ul class="work navigation actions">""");
        html.AppendLine("""<li class="chapter">""");
        html.AppendLine("""<details class="chapter-index">""");
        html.AppendLine("""<summary class="action">Chapter Index</summary>""");
        html.AppendLine("""<ul class="expandable secondary">""");

        // Continuations sit under the section before them, so they get no entry of their own
        var listed = new List<(int Number, Chapter Chapter)>();
        for (var i = 0; i < chapters.Count; i++)
        {
            if (!chapters[i].IsContinuation)
                listed.Add((i + 1, chapters[i]));
        }

        // The book's own chapter numbers if it prints any, otherwise numbered by position in the list
        var labels = listed.Select(item => ChapterLabel(item.Chapter)).ToList();
        var hasPrintedNumbers = labels.Any(label => label.Number is not null);

        for (var i = 0; i < listed.Count; i++)
        {
            var (printed, text) = labels[i];

            string entry;
            if (!hasPrintedNumbers)
                entry = $"{i + 1}. {text}";
            else if (printed is not null)
                entry = $"{printed}. {text}";
            else
                entry = text;

            html.AppendLine($"""<li><a href="#chapter-{listed[i].Number}">{WebUtility.HtmlEncode(entry)}</a></li>""");
        }

        html.AppendLine("</ul>");
        html.AppendLine("</details>");
        html.AppendLine("</li>");
        html.AppendLine("</ul>");
    }

    // Chapter Index label - title's lines w/out bare numbers ("1" / "East" gives "East"), else the nav title
    private static (string? Number, string Text) ChapterLabel(Chapter chapter)
    {
        if (FindTitle(chapter.Content) is (int start, int end))
        {
            string? number = null;
            var lines = new List<string>();
            for (var i = start; i <= end; i++)
            {
                var text = ((Heading)chapter.Content[i]).Text;
                if (BareNumber.IsMatch(text))
                    number ??= text.TrimEnd('.');
                else
                    lines.Add(text);
            }

            if (lines.Count > 0)
                return (number, string.Join(": ", lines));
        }

        return (null, chapter.Title ?? "Untitled");
    }

    // AO3's row under the work - only ↑ Top works offline
    private static void AppendFeedback(StringBuilder html)
    {
        html.AppendLine("""<div id="feedback" class="feedback">""");
        html.AppendLine("""<h3 class="landmark heading">Actions</h3>""");
        html.AppendLine("""<ul class="actions">""");
        html.AppendLine("""<li><a href="#header">&#8593; Top</a></li>""");
        html.AppendLine("</ul>");
        html.AppendLine("</div>");
    }

    // AO3's tag box - lang and stats for now
    private static void AppendWorkMeta(StringBuilder html, Book book)
    {
        var work = book.Work;

        html.AppendLine("""<h3 class="landmark heading">Work Header</h3>""");
        html.AppendLine("""<div class="wrapper">""");
        html.AppendLine("""<dl class="work meta group">""");

        AppendTagRow(html, "rating", "Rating", "Ratings", work.Ratings, "Not Rated");
        AppendTagRow(html, "warning", "Archive Warning", "Archive Warnings", work.Warnings, "Creator Chose Not To Use Archive Warnings");
        AppendTagRow(html, "category", "Category", "Categories", work.Categories, null);
        AppendTagRow(html, "fandom", "Fandom", "Fandoms", work.Fandoms, "Unspecified Fandom");
        AppendTagRow(html, "relationship", "Relationship", "Relationships", work.Relationships, null);
        AppendTagRow(html, "character", "Character", "Characters", work.Characters, null);
        AppendTagRow(html, "freeform", "Additional Tags", "Additional Tags", work.AdditionalTags, null);
        AppendLanguage(html, book.Language);
        AppendSeries(html, work.Series);
        AppendStats(html, book.Work.Stats);

        html.AppendLine("</dl>");
        html.AppendLine("</div>");
    }

    // Always shown, AO3 requires a lang
    private static void AppendLanguage(StringBuilder html, string? code)
    {
        var name = WebUtility.HtmlEncode(LanguageName(code) ?? "Unknown");
        html.AppendLine("""<dt class="language">Language:</dt>""");
        html.AppendLine($"""<dd class="language">{name}</dd>""");
    }

    // Series row, left out when work not in series
    private static void AppendSeries(StringBuilder html, IReadOnlyList<SeriesPart> series)
    {
        if (series.Count == 0)
            return;

        html.AppendLine("""<dt class="series">Series:</dt>""");
        html.AppendLine("""<dd class="series">""");
        foreach (var part in series)
        {
            var name = WebUtility.HtmlEncode(part.Name);
            var link = name;
            if (part.Url is not null)
                link = $"""<a href="{WebUtility.HtmlEncode(part.Url)}">{name}</a>""";

            html.AppendLine($"""<span class="series"><span class="position">Part {part.Position} of {link}</span></span>""");
        }
        html.AppendLine("</dd>");
    }

    // One row of tags, empty rows use fallback if there is one, otherwise left out
    private static void AppendTagRow(StringBuilder html, string cssClass, string singular, string plural,
        IReadOnlyList<Tag> tags, string? fallback)
    {
        if (tags.Count == 0)
        {
            if (fallback is null)
                return;
            tags = [new Tag(fallback, null)];
        }

        var label = tags.Count == 1 ? singular : plural;

        html.AppendLine($"""<dt class="{cssClass} tags">{label}:</dt>""");
        html.AppendLine($"""<dd class="{cssClass} tags"><ul class="commas">""");
        foreach (var tag in tags)
        {
            html.AppendLine($"<li>{TagLink(tag)}</li>");
        }
        html.AppendLine("</ul></dd>");
    }

    // Title and byline. Summary and notes come later
    private void AppendPreface(StringBuilder html, string title, Book book)
    {
        html.AppendLine("""<div class="preface group">""");
        html.AppendLine($"""<h2 class="title heading">{title}</h2>""");

        if (book.Authors.Count > 0)
        {
            var byline = WebUtility.HtmlEncode(string.Join(", ", book.Authors));
            html.AppendLine($"""<h3 class="byline heading">{byline}</h3>""");
        }

        // AO3 points from notes to end notes if there are any
        string? jump = null;
        if (book.Work.EndNotes.Count > 0)
        {
            var linkText = book.Work.Notes.Count > 0 ? "more notes" : "notes";
            jump = $"""<p class="jump">(See the end of the work for <a href="#work_endnotes">{linkText}</a>.)</p>""";
        }
        
        AppendPrefaceModule(html, "summary", "Summary", book.Work.Summary);
        AppendPrefaceModule(html, "notes", "Notes", book.Work.Notes, footer: jump);

        html.AppendLine("</div>");
    }

    // AO3 Summary or Notes box, left out when empty
    private void AppendPrefaceModule(StringBuilder html, string cssClass, string label, IReadOnlyList<Block> blocks,
        string? id = null, string? footer = null)
    {
        if (blocks.Count == 0 && footer is null)
            return;

        var idAttribute = "";
        if (id is not null)
            idAttribute = $" id=\"{id}\"";

        html.AppendLine($"""<div{idAttribute} class="{cssClass} module">""");
        html.AppendLine($"""<h3 class="heading">{label}:</h3>""");

        if (blocks.Count > 0)
        {
            html.AppendLine("""<blockquote class="userstuff">""");
            foreach (var block in blocks)
            {
                RenderBlock(html, block);
            }
            html.AppendLine("</blockquote>");
        }

        if (footer is not null)
            html.AppendLine(footer);

        html.AppendLine("</div>");
    }

    // AO3 afterword - work end notes
    private void AppendAfterword(StringBuilder html, IReadOnlyList<Block> endNotes)
    {
        if (endNotes.Count == 0)
            return;

        html.AppendLine("""<div class="afterword preface group">""");
        AppendPrefaceModule(html, "end notes", "Notes", endNotes, "work_endnotes");
        html.AppendLine("</div>");
    }

    // One chapter in AO3 layout - title slot, then text
    private void AppendChapter(StringBuilder html, Chapter chapter, int number)
    {
        var titleSpan = FindTitle(chapter.Content);
        var lastTitleIndex = titleSpan?.End;

        var chapterClass = chapter.IsContinuation ? "chapter continuation" : "chapter";
        html.AppendLine($"""<div class="{chapterClass}" id="chapter-{number}">""");

        // A continuation carries straight on from the section before it: no divider, no title
        if (!chapter.IsContinuation)
        {
            // Title slot - top border is line between chapters
            html.AppendLine("""<div class="chapter preface group">""");
            if (titleSpan is (int start, int end))
            {
                // Ornaments before title stay above it, as in book
                for (var i = 0; i < start; i++)
                {
                    RenderBlock(html, chapter.Content[i]);
                }

                var heading = (Heading)chapter.Content[start];
                var title = WebUtility.HtmlEncode(heading.Text);
                var anchors = ExtraIdAnchors(heading);
                if (end > start)
                {
                    var subtitle = (Heading)chapter.Content[end];
                    title += "<br>" + WebUtility.HtmlEncode(subtitle.Text);
                    anchors += IdAnchors(subtitle.Ids);
                }
                html.AppendLine($"""<h3 class="title"{IdAttribute(heading)}>{anchors}<a href="#chapter-{number}">{title}</a></h3>""");
            }

            // AO3 points from chapter notes to end notes
            string? jump = null;
            if (chapter.EndNotes.Count > 0)
            {
                // "more notes" when relevant
                var linkText = chapter.Notes.Count > 0 ? "more notes" : "notes";
                jump = $"""<p>(See the end of the chapter for <a href="#chapter_{number}_endnotes">{linkText}</a>.)</p>""";
            }

            AppendPrefaceModule(html, "summary", "Summary", chapter.Summary);
            AppendPrefaceModule(html, "notes", "Notes", chapter.Notes, footer: jump);

            html.AppendLine("</div>");
        }

        html.AppendLine("""<div class="userstuff module" role="article">""");
        html.AppendLine("""<h3 class="landmark heading">Chapter Text</h3>""");
        for (var i = 0; i < chapter.Content.Count; i++)
        {
            // Already shown in the title slot
            if (i <= lastTitleIndex)
                continue;

            RenderBlock(html, chapter.Content[i]);
        }
        html.AppendLine("</div>"); // .userstuff

        // End notes get own preface group after text
        if (chapter.EndNotes.Count > 0)
        {
            html.AppendLine("""<div class="chapter preface group">""");
            AppendPrefaceModule(html, "end notes", "Notes", chapter.EndNotes, $"chapter_{number}_endnotes");
            html.AppendLine("</div>");
        }

        html.AppendLine("</div>"); // .chapter
    }

    // Tags link to AO3 if we have address
    private static string TagLink(Tag tag)
    {
        var name = WebUtility.HtmlEncode(tag.Name);
        if (tag.Url is null)
            return $"""<a class="tag">{name}</a>""";

        var url = WebUtility.HtmlEncode(tag.Url);
        return $"""<a class="tag" href="{url}">{name}</a>""";
    }

    // OPF code to an AO3-like name "en-GB" becomes "English" etc
    private static string? LanguageName(string? code)
    {
        if (code is null)
            return null;

        try
        {
            var culture = CultureInfo.GetCultureInfo(code);
            var language = culture.IsNeutralCulture ? culture : culture.Parent;
            if (language.Equals(CultureInfo.InvariantCulture))
                return code;
            return language.NativeName;
        }
        catch (CultureNotFoundException)
        {
            return code;
        }
    }

    private static void AppendStats(StringBuilder html, WorkStats stats)
    {
        var words = stats.Words?.ToString("N0", CultureInfo.InvariantCulture);

        html.AppendLine("""<dt class="stats">Stats:</dt>""");
        html.AppendLine("""<dd class="stats"><dl class="stats">""");
        AppendStat(html, "published", "Published", stats.Published);
        AppendStat(html, "status", "Completed", stats.Completed);
        AppendStat(html, "status", "Updated", stats.Updated);
        AppendStat(html, "words", "Words", words);
        AppendStat(html, "chapters", "Chapters", stats.Chapters);
        html.AppendLine("</dl></dd>");
    }

    // One stat, left out if unknown
    private static void AppendStat(StringBuilder html, string cssClass, string label, string? value)
    {
        if (value is null)
            return;

        var encoded = WebUtility.HtmlEncode(value);
        html.AppendLine($"""<dt class="{cssClass}">{label}:</dt><dd class="{cssClass}">{encoded}</dd>""");
    }

    // Appends one block's HTML - paragraph HTML goes in as-is; plain text is encoded
    private void RenderBlock(StringBuilder html, Block block)
    {
        var id = IdAttribute(block);
        var extra = ExtraIdAnchors(block);

        switch (block)
        {
            case Paragraph paragraph:
                html.AppendLine($"<p{id}>{extra}{EmbedInlineImages(paragraph.Html)}</p>");
                break;
            case Heading heading:
            {
                var text = WebUtility.HtmlEncode(heading.Text);
                html.AppendLine($"<h{heading.Level}{id}>{extra}{text}</h{heading.Level}>");
                break;
            }
            case BlockQuote quote:
            {
                html.AppendLine($"<blockquote{id}>{extra}");
                foreach (var inner in quote.Content)
                {
                    RenderBlock(html, inner);
                }
                html.AppendLine("</blockquote>");
                break;
            }
            case SceneBreak:
            {
                html.AppendLine($"""<p class="scene-break" role="separator"{id}>{extra}* * *</p>""");
                break;
            }
            case BookImage image:
            {
                // An alt of just "image" tells a screen reader nothing, so treat it as decorative
                var alt = image.Alt ?? "";
                if (alt == "image")
                    alt = "";

                // Embedded if we loaded the file, otherwise the src as written (a web address, say)
                var src = WebUtility.HtmlEncode(image.Source);
                if (_imageUrls.TryGetValue(image.Source, out var dataUrl))
                    src = dataUrl;

                html.AppendLine($"""<p class="book-image"{id}>{extra}<img src="{src}" alt="{WebUtility.HtmlEncode(alt)}"></p>""");
                break;
            }
            default:
            {
                var name = block.GetType().Name;
                html.AppendLine($"<p class=\"todo\"{id}>[{name} not rendered yet]</p>");
                break;
            }
        }
    }

    // block's first id, as an attribute for its element
    private static string IdAttribute(Block block)
    {
        if (block.Ids.Count == 0)
            return "";
        return $" id=\"{WebUtility.HtmlEncode(block.Ids[0])}\"";
    }

    // Any further ids as empty spans at block start, so every link target exists
    private static string ExtraIdAnchors(Block block)
    {
        return IdAnchors(block.Ids.Skip(1));
    }

    // Empty spans that exist only to be link targets
    private static string IdAnchors(IEnumerable<string> ids)
    {
        var anchors = new StringBuilder();
        foreach (var id in ids)
        {
            anchors.Append($"<span id=\"{WebUtility.HtmlEncode(id)}\"></span>");
        }
        return anchors.ToString();
    }

    // Position of chapter's opening heading - before text, with only ornament imgs allowed first
    private static int? FindOpeningHeading(IReadOnlyList<Block> blocks)
    {
        for (var i = 0; i < blocks.Count; i++)
        {
            if (blocks[i] is Heading)
                return i;
            if (blocks[i] is not BookImage)
                return null;
        }
        return null;
    }

    // how a chapter's title sits - opening heading, plus a same-level heading straight after it
    // null if chapter doesn't open with a heading
    private static (int Start, int End)? FindTitle(IReadOnlyList<Block> blocks)
    {
        var start = FindOpeningHeading(blocks);
        if (start is null)
            return null;

        var end = start.Value;
        if (end + 1 < blocks.Count && blocks[end] is Heading opening
            && blocks[end + 1] is Heading next && next.Level == opening.Level)
            end++;

        return (start.Value, end);
    }
}