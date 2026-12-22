using System.IO.Compression;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Rebind.Core.Reading;

// Loads EPUB content files for AngleSharp HTML parser, needed for XHTML self-closing tags
internal static class XhtmlDocument
{
    // XHTML's <a id="x"/> is empty, but an HTML parser leaves it open and drops material after it
    // Tags that are always empty in HTML (img, br, hr...) already parse fine, so they're left alone
    private static readonly Regex SelfClosing = new(
        @"<(?!(?:area|base|br|col|embed|hr|img|input|link|meta|param|source|track|wbr)\b)([a-zA-Z][\w:.-]*)(\s[^<>]*?)?\s*/>",
        RegexOptions.IgnoreCase);

    public static IDocument Parse(string html)
    {
        var expanded = SelfClosing.Replace(html, "<$1$2></$1>");
        var parser = new HtmlParser();
        var document = parser.ParseDocument(expanded);
        return document;
    }

    // Read one file from archive and parse it
    public static IDocument Load(ZipArchive archive, string path)
    {
        var entry = archive.GetEntry(path);
        if (entry is null)
            throw new InvalidOperationException($"Content file not found in archive at path: {path}");

        string html;
        using (var stream = entry.Open())
        using (var streamReader = new StreamReader(stream))
        {
            html = streamReader.ReadToEnd();
        }

        return Parse(html);
    }
}