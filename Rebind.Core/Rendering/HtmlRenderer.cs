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
        html.AppendLine("<style>.todo { color: #b00; font-family: monospace; }</style>");
        html.AppendLine("</head>");
        html.AppendLine("<body>");

        html.AppendLine($"<h1>{title}</h1>");
        if (book.Authors.Count > 0)
        {
            var authors = WebUtility.HtmlEncode(string.Join(", ", book.Authors));
            html.AppendLine($"<p class=\"byline\">by {authors}</p>");
        }

        foreach (var chapter in book.Chapters)
        {
            html.AppendLine("<section class=\"chapter\">");
            foreach (var block in chapter.Content)
            {
                RenderBlock(html, block);
            }
            html.AppendLine("</section>");
        }

        html.AppendLine("</body>");
        html.AppendLine("</html>");

        var page = html.ToString();
        return page;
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