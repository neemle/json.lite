[← Documentation](README.md)

# Demo application

[`demo`](../demo) is a small notes API on ASP.NET Core minimal APIs, built with NativeAOT in mind
(`PublishAot`, reflection-based JSON off). It references the **packed** `Neemle.JsonLite` from `artifacts/`, not the
projects, so it exercises the package exactly as a consumer gets it. CI runs it on every push.

```bash
dotnet pack src/Core -c Release -o artifacts
dotnet run --project demo -c Release -- --check
```

| Mode | Command | Does |
|---|---|---|
| Check | `-- --check` | Starts the API on a free loopback port, runs the checks below over HTTP, prints `demo ok` or `demo FAILED` and exits 0 or 1. |
| Server | no arguments | Runs the API: `POST /notes`, `GET /notes/{id}`, `GET /notes`. |
| Console | `-- --console` | Serializes a note with custom fields, reads it back and prints `round trip ok`. |

The checks:

1. `POST /notes` reads a body case-insensitively and writes the note.
2. `GET /notes/{id}` returns the same bytes.
3. `GET /notes` lists it.
4. An unknown enum name is refused with 400.
5. Malformed JSON is refused with 400.
6. A date that does not exist is refused with 400.
7. Custom fields of any shape come back byte for byte, and are read as values.
8. An unknown id is 404 with a JSON problem.
