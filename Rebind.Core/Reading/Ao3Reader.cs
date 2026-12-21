using System.IO.Compression;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using System.Globalization;
using System.Text.RegularExpressions;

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
        
                var chapter = new Chapter(entry.Title, blocks);

        // Summary and notes sit w/ heading, before text
        var top = document.QuerySelector("div.userstuff1");
        if (top is not null)
        {
            chapter = chapter with
            {
                Summary = ReadLabelledNotes(top, "Chapter Summary"),
                Notes = ReadLabelledNotes(top, "Chapter Notes"),
            };
        }

        // End notes have own div after text, id "endnotes" plus ch number
        var end = document.QuerySelector("[id^='endnotes']");
        if (end is not null)
            chapter = chapter with { EndNotes = ReadLabelledNotes(end, "Chapter End Notes") };

        return chapter;
    }

    // Everything AO3 has outside of chapters - tags, stats, series, notes
    public WorkInfo ReadWorkInfo(IReadOnlyList<SpineEntry> entries)
    {
        var work = WorkInfo.Empty;

        var tagPage = FindDocument(entries, "dl.tags");
        if (tagPage is not null)
            work = ReadTagBox(tagPage.QuerySelector("dl.tags")!, work);

        var titlePage = FindDocument(entries, "div.byline");
        if (titlePage is not null)
            work = work with { Notes = ReadLabelledNotes(titlePage.Body!, "Notes") };

        // work end notes
        var afterword = FindDocument(entries, "#afterword #endnotes");
        if (afterword is not null)
            work = work with { EndNotes = ReadLabelledNotes(afterword.Body!, "End Notes") };

        return work;
    }

    // First spine file containing given markup, like dl.tags for Preface page
    private IDocument? FindDocument(IReadOnlyList<SpineEntry> entries, string selector)
    {
        foreach (var entry in entries)
        {
            var document = LoadDocument(entry.Path);
            if (document.QuerySelector(selector) is not null)
                return document;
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

    // Preface page tag box - one dt label and dd cell per row
    private static WorkInfo ReadTagBox(IElement tagBox, WorkInfo work)
    {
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
                case "Series":
                    work = work with { Series = ReadSeries(cell) };
                    break;
            }
        }

        return work;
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

    // "Part 1 of <a>series</a>", once per series the work is in
    private static List<SeriesPart> ReadSeries(IElement cell)
    {
        var series = new List<SeriesPart>();
        foreach (var link in cell.QuerySelectorAll("a"))
        {
            // position is in text just before link
            var before = link.PreviousSibling?.TextContent ?? "";
            var match = Regex.Match(before, @"Part (\d+) of");
            if (!match.Success)
                continue;

            var position = int.Parse(match.Groups[1].Value);
            var name = link.TextContent.Trim();
            var url = link.GetAttribute("href");
            series.Add(new SeriesPart(position, name, url));
        }
        return series;
    }

    // AO3 notes are a label paragraph then quote - <p>Notes</p><blockquote class="userstuff">
    private static List<Block> ReadLabelledNotes(IElement scope, string label)
    {
        foreach (var paragraph in scope.QuerySelectorAll("p"))
        {
            if (paragraph.TextContent.Trim() != label)
                continue;

            var quote = paragraph.NextElementSibling;
            if (quote is not null && quote.TagName == "BLOCKQUOTE")
                return ChapterReader.ReadElement(quote);
        }
        return [];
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