namespace Rebind.Core;

public record Book(
    string? Title,
    IReadOnlyList<string> Authors,
    string? Language,
    WorkInfo Work,
    IReadOnlyList<Chapter> Chapters,
    IReadOnlyDictionary<string, ImageAsset> Images);

// A tag as AO3 shows it; Url is null where there's no AO3 page to link to
public record Tag(string Name, string? Url);

// Img file from EPUB, held once
public record ImageAsset(byte[] Data, string MediaType);

// One series a work belongs to: "Part 1 of <series>" - Url is the series page on AO3
public record SeriesPart(int Position, string Name, string? Url);

// AO3's work-level metadata. Empty lists and nulls mean "not known", never a default
public record WorkInfo(
    IReadOnlyList<Tag> Ratings,
    IReadOnlyList<Tag> Warnings,
    IReadOnlyList<Tag> Categories,
    IReadOnlyList<Tag> Fandoms,
    IReadOnlyList<Tag> Relationships,
    IReadOnlyList<Tag> Characters,
    IReadOnlyList<Tag> AdditionalTags,
    WorkStats Stats,
    IReadOnlyList<Block> Summary,
    IReadOnlyList<Block> Notes,
    IReadOnlyList<SeriesPart> Series,
    IReadOnlyList<Block> EndNotes)
{
    // Nothing known yet: where a regular book starts
    public static WorkInfo Empty { get; } =
        new([], [], [], [], [], [], [], new WorkStats(null, null, null, null, null), [], [], [], []);
}

// AO3's stats line. Dates kept as written; Chapters in AO3's "written/planned" form
public record WorkStats(
    string? Published,
    string? Completed,
    string? Updated,
    int? Words,
    string? Chapters);

public record Chapter(
    string? Title,
    IReadOnlyList<Block> Content)
{
    // AO3's per-chapter extras. Empty for regular books
    public IReadOnlyList<Block> Summary { get; init; } = [];
    public IReadOnlyList<Block> Notes { get; init; } = [];
    public IReadOnlyList<Block> EndNotes { get; init; } = [];
    // The spine file this chapter was read from, so links naming that file can find it
    public string? SourcePath { get; init; }

    // A nav-less file carrying on the section before it is shown straight after initial & not in index
    public bool IsContinuation { get; init; }
}

// Every block can carry the ids that pointed at it in the EPUB, so links can still find it
public abstract record Block
{
    public IReadOnlyList<string> Ids { get; init; } = [];
}

public record Paragraph(string Html) : Block;
public record Heading(int Level, string Text) : Block;
public record SceneBreak : Block;
public record BlockQuote(IReadOnlyList<Block> Content) : Block;
public record BookImage(string Source, string? Alt) : Block;
public record Verse(IReadOnlyList<Stanza> Stanzas) : Block;
public record Stanza(IReadOnlyList<string> Lines);
