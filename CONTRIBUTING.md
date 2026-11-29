# Contributing to json.lite

- Build with `-warnaserror`; every warning is an error in this repository.
- The emitter contract in `docs/emitter-api.md` is versioned: a change to anything it names bumps
  `JsonLiteEmitter.ContractVersion` and the CHANGELOG.
- A new supported shape lands with a fixture in `tests/Tests/Fixtures/Fixtures.cs`, a sample in `Samples.cs`
  and both differential tests (bytes, and accept/refuse on the mutation corpus) green.
- The library knows nothing of any application that uses it: no application vocabulary in code, names or docs.
- Coverage of `Neemle.JsonLite.Runtime`, `.Emit` and `.Generator` stays at 100% line, branch and method; CI gates it
  (`scripts/CoverageGate.cs`).

Build, test and pack commands are in the [README](README.md#build-test-pack).
