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

    // A name written with escapes is unescaped first and refused when that fails, as System.Text.Json refuses it. A name
    // holding invalid UTF-8 bytes matches nothing and is skipped, as System.Text.Json skips it.
    internal int Match(ref System.Text.Json.Utf8JsonReader reader, JsonLiteReadOptions options)
    {
        if (reader.ValueIsEscaped) JsonLiteRead.Text(ref reader);
        for (var i = 0; i < utf8.Length; i++)
            if (Same(ref reader, utf8[i])) return i;
        if (!options.PropertyNameCaseInsensitive) return -1;
        string name;
        try
        {
            name = reader.GetString()!;
        }
        catch (InvalidOperationException)
        {
            return -1;
        }
        for (var i = 0; i < text.Length; i++)
            if (string.Equals(name, text[i], StringComparison.OrdinalIgnoreCase)) return i;
        return -1;
    }

    private static bool Same(ref System.Text.Json.Utf8JsonReader reader, byte[] name)
    {
        try
        {
            return reader.ValueTextEquals(name);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }
}
