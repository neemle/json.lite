using Neemle.JsonLite;

namespace JsonLiteDemo;

public static class Json
{
    public static async Task<T> ReadAsync<T>(HttpRequest request)
    {
        using var buffer = new MemoryStream();
        await request.Body.CopyToAsync(buffer);
        return JsonCodec<T>.Deserialize(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), JsonLiteReadOptions.Web);
    }

    public static IResult Result<T>(T value, int status = StatusCodes.Status200OK) =>
        new JsonBytes(JsonCodec<T>.SerializeToUtf8Bytes(value), status);

    private sealed class JsonBytes(byte[] body, int status) : IResult
    {
        public Task ExecuteAsync(HttpContext context)
        {
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/json; charset=utf-8";
            context.Response.ContentLength = body.Length;
            return context.Response.Body.WriteAsync(body).AsTask();
        }
    }
}
