using System.IO.Compression;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;

namespace Rebind.Core.Reading;

// Reads AO3 downloads by AO3 markup, not nav titles or content filter
public class Ao3Reader
{
    private readonly ZipArchive _archive;

    public Ao3Reader(ZipArchive archive)
    {
        _archive = archive;
    }

    // AO3 marks its downloads in OPF publisher field
    public static bool IsAo3(BookMetadata metadata)
    {
        return metadata.Publisher == "Archive of Our Own";
    }

    // Actual chapters are the files with a text div - preface, title page and Afterword excluded
    public List<Chapter> ReadChapters(IReadOnlyList<SpineEntry> entries)
    {
        var chapters = new List<Chapter>();
        foreach (var entry in entries)
        {
            var document = LoadDocument(entry.Path);
            var text = document.QuerySelector("div.userstuff2");
            if (text is null)
                continue;

            chapters.Add(ReadChapter(entry, document, text));
        }
        return chapters;
    }

    // AO3 heading, then text - chapter notes read separately
    private static Chapter ReadChapter(SpineEntry entry, IDocument document, IElement text)
    {
        var blocks = new List<Block>();

        var heading = document.QuerySelector("h2.heading");
        if (heading is not null)
        {
            var headingText = ChapterReader.CleanHeadingText(heading);
            if (headingText.Length > 0)
                blocks.Add(new Heading(2, headingText));
        }

        blocks.AddRange(ChapterReader.ReadElement(text));
        return new Chapter(entry.Title, blocks);
    }

    // Parses one spine file, same way as ChapterReader.Read
    private IDocument LoadDocument(string path)
    {
        var zipEntry = _archive.GetEntry(path);
        if (zipEntry is null)
            throw new InvalidOperationException($"Content file not found in archive at path: {path}");

        string html;
        using (var stream = zipEntry.Open())
        using (var streamReader = new StreamReader(stream))
        {
            html = streamReader.ReadToEnd();
        }

        var parser = new HtmlParser();
        var document = parser.ParseDocument(html);
        return document;
    }
}