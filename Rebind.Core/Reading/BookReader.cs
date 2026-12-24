using System.IO.Compression;

namespace Rebind.Core.Reading;

// Runs whole reading pipeline - EPUB archive in, book out.
public class BookReader
{
    private readonly EpubReader _epubReader;
    private readonly Ao3Reader _ao3Reader;
    private readonly ChapterReader _chapterReader;
    private readonly ContentFilter _filter;
    private readonly ImageReader _imageReader;

    public BookReader(ZipArchive archive)
    {
        _epubReader = new EpubReader(archive);
        _ao3Reader = new Ao3Reader(archive);
        _chapterReader = new ChapterReader(archive);
        _filter = new ContentFilter();
        _imageReader = new ImageReader(archive);
    }

    public Book Read()
    {
        // reading order comes from spine & titles from nav
        var opfPath = _epubReader.FindOpfPath();
        var readingOrder = _epubReader.GetReadingOrder(opfPath);
        var navTitles = _epubReader.GetNavTitles(opfPath);

        // Pair each spine path with nav title, if it has one
        var entries = new List<SpineEntry>();
        foreach (var filePath in readingOrder)
        {
            var title = navTitles.TryGetValue(filePath, out var found) ? found : null;
            entries.Add(new SpineEntry(filePath, title));
        }

        // any missing metadata stays null, fallbacks added later
        var metadata = _epubReader.GetMetadata(opfPath);

        // AO3 downloads sorted by AO3 markup, everything else goes through filter
        List<Chapter> chapters;
        WorkInfo baseWork;
        if (Ao3Reader.IsAo3(metadata))
        {
            chapters = _ao3Reader.ReadChapters(entries);
            baseWork = _ao3Reader.ReadWorkInfo(entries);
        }
        else
        {
            chapters = ReadChapters(entries);
            // Stats for a regular book - calculated word count, chapters as rendered
            var words = WordCounter.Count(chapters);
            // Chapters as listed - continuations are part of section before them
            var sections = chapters.Count(chapter => !chapter.IsContinuation);
            var chapterCount = $"{sections}/{sections}";
            var stats = new WorkStats(null, null, null, words, chapterCount);
            baseWork = WorkInfo.Empty with { Stats = stats };
        }

        // The book's own ids and links, made to work within one page
        chapters = new LinkResolver(chapters).Resolve();

        // Description is the AO3 summary, or the publisher's blurb for a regular book
        var summary = new List<Block>();
        if (metadata.Description is not null)
            summary = ChapterReader.ReadFragment(metadata.Description);

        var work = baseWork with { Summary = summary };

        var images = _imageReader.Read(chapters);
        var book = new Book(metadata.Title, metadata.Authors, metadata.Language, work, chapters, images);
        return book;
    }

    // Regular books - drop front and back matter, then parse each kept file in reading order
    // nav-less file is its own section if opens with heading, otherwise carries on section before it
    private List<Chapter> ReadChapters(List<SpineEntry> entries)
    {
        var (kept, _) = _filter.Filter(entries);
        var keptEntries = new HashSet<SpineEntry>(kept);

        // if one chapter fails, book fails, deliberate for now
        var chapters = new List<Chapter>();
        var previousKept = false;
        foreach (var entry in entries)
        {
            if (entry.Title is not null)
            {
                previousKept = keptEntries.Contains(entry);
                if (previousKept)
                    chapters.Add(_chapterReader.Read(entry));
                continue;
            }

            // Nav-less - section of its own, more of a kept section, or more of a dropped one
            var chapter = _chapterReader.Read(entry);
            if (OpensWithHeading(chapter))
            {
                chapters.Add(chapter);
                previousKept = true;
            }
            else if (previousKept)
            {
                chapters.Add(chapter with { IsContinuation = true });
            }
        }
        return chapters;
    }

    // Opens w/ heading, allowing ornament images before it, like renderer's title slot
    private static bool OpensWithHeading(Chapter chapter)
    {
        var first = chapter.Content.FirstOrDefault(block => block is not BookImage);
        return first is Heading;
    }
}