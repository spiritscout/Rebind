using System.IO.Compression;
using Rebind.Core.Reading;
using Rebind.Core;

if (args.Length == 0)
{
    Console.WriteLine("Usage: dotnet run --project Rebind.Cli -- <path-to-epub>");
    return;
}

string path = args[0];

using ZipArchive archive = ZipFile.OpenRead(path);


var reader = new EpubReader(archive);
var epubOpfPath = reader.FindOpfPath();
Console.WriteLine(epubOpfPath);

var meta = reader.GetMetadata(epubOpfPath);
Console.WriteLine($"Title: {meta.Title ?? "(none)"} | Authors: {string.Join(", ", meta.Authors)} | Language: {meta.Language ?? "(none)"}");

var readingOrder = reader.GetReadingOrder(epubOpfPath);

var navTitles = reader.GetNavTitles(epubOpfPath);

// Pair each spine path with its nav title, if it has one
var entries = new List<SpineEntry>();
foreach (var filePath in readingOrder)
{
    var title = navTitles.TryGetValue(filePath, out var found) ? found : null;
    entries.Add(new SpineEntry(filePath, title));
}

var filter = new ContentFilter();
var filtered = filter.Filter(entries);

var (kept, dropped) = filter.Filter(entries);

Console.WriteLine($"\nReading order ({kept.Count} of {entries.Count} entries kept):");
foreach (var entry in kept)
{
    var display = entry.Title ?? "(no title)";
    Console.WriteLine($"  {display,-40} {entry.Path}");
}

if (dropped.Count > 0)
{
    Console.WriteLine("\nDropped:");
    foreach (var entry in dropped)
    {
        Console.WriteLine($"  {entry.Title ?? "(no title)"}");
    }
}

// Read a chapter and show its block types.
var chapterReader = new ChapterReader(archive);
var target = kept.First(e => e.Path.EndsWith("chapter-9.xhtml"));
var firstChapter = chapterReader.Read(target);

Console.WriteLine($"\nFirst chapter: {firstChapter.Title ?? "(no title)"}");
Console.WriteLine($"Blocks: {firstChapter.Content.Count}");

/*
foreach (var block in firstChapter.Content.Take(4))
{
    switch (block)
    {
        case BookImage image:
            Console.WriteLine($"\n  [BookImage] src={image.Source} alt={image.Alt ?? "(none)"}");
            break;
        case Heading heading:
            Console.WriteLine($"\n  [Heading L{heading.Level}] {heading.Text}");
            break;
        case Paragraph paragraph:
            Console.WriteLine($"\n  [Paragraph] {paragraph.Html}");
            break;
        default:
            Console.WriteLine($"\n  [{block.GetType().Name}]");
            break;
    }
}
*/

// Blockquote view: each quote and what's inside it.
var quotes = firstChapter.Content.OfType<BlockQuote>().ToList();
Console.WriteLine($"Blockquotes found: {quotes.Count}");

foreach (var quote in quotes)
{
    Console.WriteLine();
    PrintBlock(quote, 1);
}

/*
var content = firstChapter.Content;
var breakCount = content.OfType<SceneBreak>().Count();
Console.WriteLine($"Scene breaks found: {breakCount}");

for (int i = 0; i < content.Count; i++)
{
    if (content[i] is not SceneBreak)
        continue;

    Console.WriteLine($"\n  --- break at block {i} ---");
    if (i > 0 && content[i - 1] is Paragraph before)
        Console.WriteLine($"  before: {Truncate(before.Html)}");
    if (i + 1 < content.Count && content[i + 1] is Paragraph after)
        Console.WriteLine($"  after:  {Truncate(after.Html)}");
}
*/

static string Truncate(string s) => s.Length <= 100 ? s : s[..100] + "...";

// Prints a block, indenting a quote's contents one level deeper.
static void PrintBlock(Block block, int depth)
{
    var indent = new string(' ', depth * 2);

    switch (block)
    {
        case BlockQuote quote:
            Console.WriteLine($"{indent}[BlockQuote, {quote.Content.Count} blocks]");
            foreach (var inner in quote.Content)
                PrintBlock(inner, depth + 1);
            break;
        case Paragraph paragraph:
            Console.WriteLine($"{indent}[Paragraph] {Truncate(paragraph.Html)}");
            break;
        case Heading heading:
            Console.WriteLine($"{indent}[Heading L{heading.Level}] {heading.Text}");
            break;
        case BookImage image:
            Console.WriteLine($"{indent}[BookImage] {image.Source}");
            break;
        default:
            Console.WriteLine($"{indent}[{block.GetType().Name}]");
            break;
    }
}