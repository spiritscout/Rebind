using System.Net;
using System.Text;

namespace Rebind.Core.Rendering;

// Turns a Book into a standalone HTML page
public class HtmlRenderer
{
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
        html.AppendLine($"<title>{title}</title>");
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

    // Appends one block's HTML - paragraph HTML goes in as-is; plain text 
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