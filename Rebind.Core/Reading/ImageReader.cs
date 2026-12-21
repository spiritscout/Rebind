using System.IO.Compression;

namespace Rebind.Core.Reading;

// Loads img files a book uses, once each, keyed by archive path
public class ImageReader
{
    private readonly ZipArchive _archive;

    public ImageReader(ZipArchive archive)
    {
        _archive = archive;
    }

    public Dictionary<string, ImageAsset> Read(IReadOnlyList<Chapter> chapters)
    {
        var images = new Dictionary<string, ImageAsset>();
        foreach (var chapter in chapters)
        {
            Collect(chapter.Content, images);
        }
        return images;
    }

    // Walks blocks, and quotes inside them, loading each path the first time it turns up
    private void Collect(IReadOnlyList<Block> blocks, Dictionary<string, ImageAsset> images)
    {
        foreach (var block in blocks)
        {
            if (block is BookImage image && !images.ContainsKey(image.Source))
            {
                var asset = Load(image.Source);
                if (asset is not null)
                    images.Add(image.Source, asset);
            }
            else if (block is BlockQuote quote)
            {
                Collect(quote.Content, images);
            }
        }
    }

    // Null for web addresses, missing files or unknown types - renderer falls back to alt text
    private ImageAsset? Load(string path)
    {
        var mediaType = MediaTypeFor(path);
        var entry = _archive.GetEntry(path);
        if (mediaType is null || entry is null)
            return null;

        using var stream = entry.Open();
        using var memory = new MemoryStream();
        stream.CopyTo(memory);

        var asset = new ImageAsset(memory.ToArray(), mediaType);
        return asset;
    }

    private static string? MediaTypeFor(string path)
    {
        var extension = Path.GetExtension(path).ToLowerInvariant();
        return extension switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".gif" => "image/gif",
            ".svg" => "image/svg+xml",
            ".webp" => "image/webp",
            _ => null,
        };
    }
}