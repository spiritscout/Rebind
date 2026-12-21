using System.IO.Compression;
using Rebind.Core.Reading;
using Rebind.Core.Rendering;
using Rebind.Core;

if (args.Length == 0)
{
    Console.WriteLine("Usage: dotnet run --project Rebind.Cli -- <path-to-epub>");
    return;
}

string path = args[0];

using ZipArchive archive = ZipFile.OpenRead(path);

var book = new BookReader(archive).Read();

var authors = book.Authors.Count > 0 ? string.Join(", ", book.Authors) : "(none)";
Console.WriteLine($"Title:    {book.Title ?? "(no title)"}");
Console.WriteLine($"Authors:  {authors}");
Console.WriteLine($"Language: {book.Language ?? "(none)"}");
Console.WriteLine($"Words:    {book.Work.Stats.Words}");
Console.WriteLine($"Summary:  {book.Work.Summary.Count} blocks");

var imageBytes = book.Images.Values.Sum(image => image.Data.Length);
Console.WriteLine($"Images:   {book.Images.Count} files, {imageBytes / 1024} KB");

foreach (var part in book.Work.Series)
    Console.WriteLine($"Series:   Part {part.Position} of {part.Name}");
Console.WriteLine($"\nChapters: {book.Chapters.Count}");

// One line/chapter - title, block count, then counts of each non-para type
foreach (var chapter in book.Chapters)
{
    var blocks = chapter.Content;
    var headings = blocks.OfType<Heading>().Count();
    var images = blocks.OfType<BookImage>().Count();
    var breaks = blocks.OfType<SceneBreak>().Count();
    var quotes = blocks.OfType<BlockQuote>().Count();

    var title = chapter.Title ?? "(no title)";
    Console.WriteLine($"  {title,-40} {blocks.Count,4} blocks  H{headings} I{images} S{breaks} Q{quotes}");
}



// Write the page next to EPUB w/ same name & .html extension
var page = new HtmlRenderer().Render(book);
var outputPath = Path.ChangeExtension(path, ".html");
File.WriteAllText(outputPath, page);
Console.WriteLine($"\nWrote: {outputPath}");