using System.Net;
using System.Text;
using Neemle.JsonLite;

namespace JsonLiteDemo;

public static class DemoCheck
{
    public static async Task<bool> RunAsync(string baseUrl)
    {
        using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };
        var ok = true;

        var created = await http.PostAsync("/notes", Body("""{"TITLE":"buy bolts","priority":"high","tags":["shop"],"extra":{"qty":3},"due":"2026-12-01"}"""));
        var createdBody = await created.Content.ReadAsStringAsync();
        var note = created.StatusCode == HttpStatusCode.Created ? JsonCodec<Note>.Deserialize(createdBody) : null;
        ok &= Report(1, "POST /notes reads a body case-insensitively and writes the note",
            note is { Title: "buy bolts", Priority: Priority.High } && createdBody.Contains("\"priority\":\"High\"")
            && createdBody.Contains("\"extra\":{\"qty\":3}")
            && createdBody.Contains("\"due\":\"2026-12-01\"") && note.Due == new DateOnly(2026, 12, 1)
            && created.Content.Headers.ContentType?.ToString() == "application/json; charset=utf-8",
            $"{(int)created.StatusCode} {createdBody}");

        var read = note is null ? null : await http.GetAsync($"/notes/{note.Id}");
        var readBody = read is null ? "" : await read.Content.ReadAsStringAsync();
        ok &= Report(2, "GET /notes/{id} returns the same bytes", readBody == createdBody, readBody);

        var list = await http.GetAsync("/notes");
        var listed = JsonCodec<List<Note>>.Deserialize(await list.Content.ReadAsStringAsync());
        ok &= Report(3, "GET /notes lists it", listed.Count == 1 && listed[0].Id == note?.Id, $"{listed.Count} note(s)");

        var bad = await http.PostAsync("/notes", Body("""{"title":"x","priority":"urgent"}"""));
        var badBody = await bad.Content.ReadAsStringAsync();
        ok &= Report(4, "an unknown enum name is refused with 400", bad.StatusCode == HttpStatusCode.BadRequest
            && JsonCodec<Problem>.Deserialize(badBody).Error.StartsWith("invalid JSON body", StringComparison.Ordinal), badBody);

        var malformed = await http.PostAsync("/notes", Body("""{"title":"x",}"""));
        ok &= Report(5, "malformed JSON is refused with 400", malformed.StatusCode == HttpStatusCode.BadRequest,
            ((int)malformed.StatusCode).ToString());

        var badDate = await http.PostAsync("/notes", Body("""{"title":"x","due":"2026-02-30"}"""));
        ok &= Report(6, "a date that does not exist is refused with 400", badDate.StatusCode == HttpStatusCode.BadRequest,
            await badDate.Content.ReadAsStringAsync());

        const string fields = """{"estimate":2.50,"labels":["ui","bug"],"place":{"lat":50.45,"lon":30.52},"done":false,"owner":null}""";
        var custom = await http.PostAsync("/notes", Body("""{"title":"fields","fields":""" + fields + "}"));
        var customBody = await custom.Content.ReadAsStringAsync();
        var withFields = custom.StatusCode == HttpStatusCode.Created ? JsonCodec<Note>.Deserialize(customBody) : null;
        ok &= Report(7, "custom fields of any shape come back byte for byte, and are read as values",
            customBody.Contains("\"fields\":" + fields, StringComparison.Ordinal) && !customBody.Contains("owner\":\"server", StringComparison.Ordinal)
            && withFields?.Fields is { } f && f["estimate"].GetDecimal() == 2.5m && f["place"]["lat"]!.GetDouble() == 50.45
            && f["labels"][1].GetString() == "bug" && f["owner"].IsNull,
            customBody);

        var missing = await http.GetAsync($"/notes/{Guid.Empty}");
        ok &= Report(8, "an unknown id is 404 with a JSON problem", missing.StatusCode == HttpStatusCode.NotFound,
            await missing.Content.ReadAsStringAsync());
        return ok;
    }

    private static StringContent Body(string json) => new(json, Encoding.UTF8, "application/json");

    private static bool Report(int chapter, string what, bool passed, string detail)
    {
        Console.WriteLine($"{chapter}. {what}: {(passed ? "ok" : "FAILED")} ({detail})");
        return passed;
    }
}
