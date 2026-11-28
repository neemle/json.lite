using System;
using System.ComponentModel;
using System.Text;

namespace Neemle.JsonLite;

[EditorBrowsable(EditorBrowsableState.Never)]
public sealed class JsonLiteNames
{
    private readonly byte[][] utf8;
    private readonly string[] text;

    public JsonLiteNames(params string[] names)
    {
        ArgumentNullException.ThrowIfNull(names);
        text = names;
        utf8 = new byte[names.Length][];
        for (var i = 0; i < names.Length; i++) utf8[i] = Encoding.UTF8.GetBytes(names[i]);
    }

    public int Count => text.Length;

    internal int Match(ref System.Text.Json.Utf8JsonReader reader, JsonLiteReadOptions options)
    {
        for (var i = 0; i < utf8.Length; i++)
            if (reader.ValueTextEquals(utf8[i])) return i;
        if (!options.PropertyNameCaseInsensitive) return -1;
        var name = reader.GetString();
        for (var i = 0; i < text.Length; i++)
            if (string.Equals(name, text[i], StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }
}
