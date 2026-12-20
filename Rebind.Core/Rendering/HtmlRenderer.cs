using System.Net;
using System.Text;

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

    public string Render(Book book)
    {
        var html = new StringBuilder();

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
        html.AppendLine("""<div id="work-skin" class="wrapper">""");  
        html.AppendLine("""<div id="workskin">""");                   

        html.AppendLine($"<h1>{title}</h1>");
        if (book.Authors.Count > 0)
        {
            var authors = WebUtility.HtmlEncode(string.Join(", ", book.Authors));
            html.AppendLine($"<p class=\"byline\">by {authors}</p>");
        }

        html.AppendLine("""<div id="chapters">""");                 
        for (var i = 0; i < book.Chapters.Count; i++)                
        {
            var chapter = book.Chapters[i];                        
            var number = i + 1;                                      

            html.AppendLine($"""<div class="chapter" id="chapter-{number}">"""); 
            foreach (var block in chapter.Content)
            {
                RenderBlock(html, block);
            }
            html.AppendLine("</div>");                          
        }
        html.AppendLine("</div>"); // #chapters                       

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

    // Actions row - only controls that work offline - Chapter Index is  native dropdown, no script
    private static void AppendActions(StringBuilder html, IReadOnlyList<Chapter> chapters)
    {
        html.AppendLine("""<h3 class="landmark heading">Actions</h3>""");
        html.AppendLine("""<ul class="work navigation actions">""");
        html.AppendLine("""<li class="chapter">""");
        html.AppendLine("""<details class="chapter-index">""");
        html.AppendLine("""<summary class="action">Chapter Index</summary>""");
        html.AppendLine("""<ul class="expandable secondary">""");

        for (var i = 0; i < chapters.Count; i++)
        {
            var number = i + 1;
            var label = WebUtility.HtmlEncode(chapters[i].Title ?? "Untitled");
            html.AppendLine($"""<li><a href="#chapter-{number}">{number}. {label}</a></li>""");
        }

        html.AppendLine("</ul>");
        html.AppendLine("</details>");
        html.AppendLine("</li>");
        html.AppendLine("</ul>");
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

    // Appends one block's HTML - paragraph HTML goes in as-is; plain text is encoded
    private static void RenderBlock(StringBuilder html, Block block)
    {
        switch (block)
        {
            case Paragraph paragraph:
                html.AppendLine($"<p>{paragraph.Html}</p>");
                break;
            case Heading heading:
            {
                var text = WebUtility.HtmlEncode(heading.Text);
                html.AppendLine($"<h{heading.Level}>{text}</h{heading.Level}>");
                break;
            }
            default:
            {
                var name = block.GetType().Name;
                html.AppendLine($"<p class=\"todo\">[{name} not rendered yet]</p>");
                break;
            }
        }
    }
}