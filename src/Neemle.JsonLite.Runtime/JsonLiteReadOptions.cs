namespace Neemle.JsonLite;

public sealed class JsonLiteReadOptions
{
    public static JsonLiteReadOptions Default { get; } = new();

    public static JsonLiteReadOptions Web { get; } = new() { PropertyNameCaseInsensitive = true, NumbersFromStrings = true };

    public bool PropertyNameCaseInsensitive { get; init; }

    public bool NumbersFromStrings { get; init; }
}
