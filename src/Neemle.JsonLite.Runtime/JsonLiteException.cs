using System;
using System.Text.Json;

namespace Neemle.JsonLite;

public class JsonLiteException : JsonException
{
    public JsonLiteException(string message) : base(message)
    {
    }

    public JsonLiteException(string message, Exception? innerException) : base(message, innerException)
    {
    }
}
