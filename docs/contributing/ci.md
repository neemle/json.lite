[← Contributing](README.md)

# Continuous integration

[ci](../../.github/workflows/ci.yml) runs on every push and pull request to `main` and on pushes of `v*` tags.

```mermaid
flowchart LR
    subgraph test[1 build and test]
        direction TB
        V[Resolve version] --> R[Restore locked deps]
        R --> D[Runtime has no Roslyn<br/>and no Composer]
        D --> B[Build Release]
        B --> C[Tests + coverage gate]
    end
    test --> aot[2 NativeAOT smoke]
    test --> pkg[3 package and demo]
    aot --> pub[4 publish to NuGet]
    pkg --> pub
    pub --> prune[5 prune old runs]
    classDef rel fill:#fde68a,stroke:#b45309,color:#000
    classDef clean fill:#e5e7eb,stroke:#6b7280,color:#000
    class pub rel
    class prune clean
```

| Job | Runs on | Does |
|---|---|---|
| 1 build and test | main push, PR, tag push | Resolves the version, restores from the lock files, builds with every warning an error, runs the tests and the [coverage gate](coverage-gate.md). Reports are uploaded even on failure. |
| 2 NativeAOT smoke | main push, PR, tag push | Publishes `tests/AotSmoke` with NativeAOT for linux-x64 and runs the binary. |
| 3 package and demo | main push, PR, tag push | Packs, runs `PackCheck`, runs the demo against the package, uploads the `.nupkg`. |
| 4 publish to NuGet 🟨 | tag push only | Pushes the package job 3 built. See [Releasing](releasing.md). |
| 5 prune old runs ⬜ | push to `main`, tag push | Keeps the newest 20 runs (`KEEP_RUNS`), deletes older ones. |

> [!NOTE]
> Every action is pinned to a commit SHA, with its version in a comment.
