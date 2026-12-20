using System.Reflection;

namespace Rebind.Core.Rendering;

// Reads CSS and images embedded in this assembly (see Rebind.Core.csproj).
internal static class Assets
{
    private static readonly Assembly ThisAssembly = typeof(Assets).Assembly;

    public static string ReadText(string fileName)
    {
        using var stream = Open(fileName);
        using var reader = new StreamReader(stream);
        var text = reader.ReadToEnd();
        return text;
    }

    // Img as data - URL so it can live inside HTML file 
    public static string ReadDataUrl(string fileName, string mimeType)
    {
        using var stream = Open(fileName);
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        var base64 = Convert.ToBase64String(memory.ToArray());
        return $"data:{mimeType};base64,{base64}";
    }

    private static Stream Open(string fileName)
    {
        var name = $"Assets/{fileName}";
        var stream = ThisAssembly.GetManifestResourceStream(name);
        if (stream is null)
            throw new InvalidOperationException($"Embedded asset not found: {name}");
        return stream;
    }
}