namespace Rebind.Core.Reading;

// Book-level metadata read from OPF - Missing fields stay null, never defaulted.
public record BookMetadata(string? Title, IReadOnlyList<string> Authors, string? Language, string? Description, string? Publisher);