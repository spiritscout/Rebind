using System.IO.Compression;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using System.Globalization;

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

    // Tags from Preface page's tag box - lang, series and stats handled separately
    public WorkInfo ReadWorkInfo(IReadOnlyList<SpineEntry> entries)
    {
        var work = WorkInfo.Empty;

        var tagBox = FindTagBox(entries);
        if (tagBox is null)
            return work;

        foreach (var label in tagBox.QuerySelectorAll("dt"))
        {
            var cell = label.NextElementSibling;
            if (cell is null)
                continue;

            var name = label.TextContent.Trim().TrimEnd(':');
            var tags = ReadTags(cell);

            switch (name)
            {
                case "Rating":
                case "Ratings":
                    work = work with { Ratings = tags };
                    break;
                case "Archive Warning":
                case "Archive Warnings":
                    work = work with { Warnings = tags };
                    break;
                case "Category":
                case "Categories":
                    work = work with { Categories = tags };
                    break;
                case "Fandom":
                case "Fandoms":
                    work = work with { Fandoms = tags };
                    break;
                case "Relationship":
                case "Relationships":
                    work = work with { Relationships = tags };
                    break;
                case "Character":
                case "Characters":
                    work = work with { Characters = tags };
                    break;
                case "Additional Tags":
                    work = work with { AdditionalTags = tags };
                    break;
                case "Stats":
                    work = work with { Stats = ReadStats(cell) };
                    break;
            }
        }

        return work;
    }

    //Preface page is the file with a dl.tags
    private IElement? FindTagBox(IReadOnlyList<SpineEntry> entries)
    {
        foreach (var entry in entries)
        {
            var document = LoadDocument(entry.Path);
            var tagBox = document.QuerySelector("dl.tags");
            if (tagBox is not null)
                return tagBox;
        }
        return null;
    }

    // One row of AO3 tag box - each link is a tag, with AO3 page as Url
    private static List<Tag> ReadTags(IElement cell)
    {
        var tags = new List<Tag>();
        foreach (var link in cell.QuerySelectorAll("a"))
        {
            var name = link.TextContent.Trim();
            var url = link.GetAttribute("href");
            tags.Add(new Tag(name, url));
        }
        return tags;
    }

    // AO3 stats cell is plain text, one value per line
    private static WorkStats ReadStats(IElement cell)
    {
        string? published = null;
        string? completed = null;
        string? updated = null;
        int? words = null;
        string? chapters = null;

        var lines = cell.TextContent.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        foreach (var line in lines)
        {
            var colon = line.IndexOf(':');
            if (colon < 0)
                continue;

            var label = line[..colon];
            var value = line[(colon + 1)..].Trim();

            switch (label)
            {
                case "Published":
                    published = value;
                    break;
                case "Completed":
                    completed = value;
                    break;
                case "Updated":
                    updated = value;
                    break;
                case "Words":
                    if (int.TryParse(value, NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var count))
                        words = count;
                    break;
                case "Chapters":
                    chapters = value;
                    break;
            }
        }

        var stats = new WorkStats(published, completed, updated, words, chapters);
        return stats;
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