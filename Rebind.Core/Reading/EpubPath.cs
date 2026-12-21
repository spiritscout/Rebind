namespace Rebind.Core.Reading;

// trims/reorganises paths inside EPUB
public static class EpubPath
{
    // trims paths to images to needed parts
    public static string Resolve(string fromFile, string href)
    {
        if (href.Contains(':'))
            return href;

        // Start from folder that file is in, or archive root for an abs href
        var parts = new List<string>();
        if (!href.StartsWith('/'))
        {
            parts.AddRange(fromFile.Split('/'));
            parts.RemoveAt(parts.Count - 1);
        }

        foreach (var segment in href.Split('/'))
        {
            if (segment == "..")
            {
                if (parts.Count > 0)
                    parts.RemoveAt(parts.Count - 1);
            }
            else if (segment != "." && segment != "")
            {
                parts.Add(segment);
            }
        }

        var path = string.Join('/', parts);
        return Uri.UnescapeDataString(path);
    }
}