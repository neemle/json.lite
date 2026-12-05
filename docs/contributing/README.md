[← Documentation](../README.md)

# Contributing

```mermaid
flowchart LR
    A[Fork and branch<br/>from main] --> B[Change code<br/>+ tests]
    B --> C{Build and test<br/>locally}
    C -- red --> B
    C -- green --> D[Pull request]
    D --> E{CI}
    E -- red --> B
    E -- green --> F[Review and merge]
```

```bash
dotnet build Neemle.JsonLite.slnx -c Release -warnaserror
dotnet test tests/Tests -c Release
```

> [!IMPORTANT]
> New code needs tests: CI requires **100%** line, branch and method coverage, and every warning is an error.

| Guide | When you need it |
|---|---|
| 🛠️ [Build and test](build-and-test.md) | Setting up, running tests, packing, the repository layout |
| 📊 [Coverage gate](coverage-gate.md) | CI says something is uncovered |
| ⚙️ [Continuous integration](ci.md) | What runs on every push |
| 🚀 [Releasing](releasing.md) | Shipping a version to NuGet |
| 🧮 [Planner budget](planner-budget.md) | Why the planner stops where it does: the limits and the termination argument |

## Rules for a change

- **A new supported shape** lands with a fixture in `tests/Tests/Fixtures/Fixtures.cs`, a sample in
  `tests/Tests/Samples.cs`, and both differential tests green: the bytes, and accept/refuse on the mutation corpus.
- **The emitter contract is versioned.** A change to anything [emitter API](../emitter-api.md) names bumps
  `JsonLiteEmitter.ContractVersion` and gets a [changelog](../changelog.md) entry.
- **Every user-visible change** gets a [changelog](../changelog.md) entry under *Unreleased*.
- **No application vocabulary.** The library knows nothing of any application that uses it: not in code, names or
  docs.
