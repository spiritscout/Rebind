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
            var chapterCount = $"{chapters.Count}/{chapters.Count}";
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

    // Regular books - drop front/back matter, then parse each kept file in reading order
    private List<Chapter> ReadChapters(List<SpineEntry> entries)
    {
        var (kept, _) = _filter.Filter(entries);

        // if one chapter fails, book fails
        var chapters = new List<Chapter>();
        foreach (var entry in kept)
        {
            chapters.Add(_chapterReader.Read(entry));
        }
        return chapters;
    }
}