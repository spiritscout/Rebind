using System.IO.Compression;

namespace Rebind.Core.Reading;

// Runs whole reading pipeline - EPUB archive in, book out.
public class BookReader
{
    private readonly EpubReader _epubReader;
    private readonly ChapterReader _chapterReader;
    private readonly ContentFilter _filter;

    public BookReader(ZipArchive archive)
    {
        _epubReader = new EpubReader(archive);
        _chapterReader = new ChapterReader(archive);
        _filter = new ContentFilter();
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

        // drop front and back matter, not needed here
        var (kept, _) = _filter.Filter(entries);

        // parse each kept file into blocks in reading order
        // if one chapter fails, book fails, deliberate for now
        var chapters = new List<Chapter>();
        foreach (var entry in kept)
        {
            chapters.Add(_chapterReader.Read(entry));
        }

        // any missing metadata stays null, fallbacks added later
        var metadata = _epubReader.GetMetadata(opfPath);

        // Description is the AO3 summary, or the publisher's blurb for a regular book
        var summary = new List<Block>();
        if (metadata.Description is not null)
            summary = ChapterReader.ReadFragment(metadata.Description);

        // Stats for a regular book - calculated word count, chapters as rendered
        var words = WordCounter.Count(chapters);
        var chapterCount = $"{chapters.Count}/{chapters.Count}";
        var stats = new WorkStats(null, null, null, words, chapterCount);
        var work = WorkInfo.Empty with { Stats = stats, Summary = summary };

        var book = new Book(metadata.Title, metadata.Authors, metadata.Language, work, chapters);
        return book;
    }
}