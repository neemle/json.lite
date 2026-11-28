using System.Text.Json;

namespace Neemle.JsonLite;

public delegate void JsonWriteHandler<in T>(Utf8JsonWriter writer, T value);

public delegate T JsonReadHandler<out T>(ref Utf8JsonReader reader, JsonLiteReadOptions options);
