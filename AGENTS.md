# Working on json.lite

- Build with `-warnaserror`; every warning is an error in this repository.
- The emitter contract in `docs/emitter-api.md` is versioned: a change to anything it names bumps
  `JsonLiteEmitter.ContractVersion` and the CHANGELOG.
- A new supported shape lands with a fixture in `tests/Neemle.JsonLite.Tests/Fixtures.cs`, a sample in `Samples.cs`
  and both differential tests (bytes, and accept/refuse on the mutation corpus) green.
- The library knows nothing of any application that uses it: no application vocabulary in code, names or docs.
