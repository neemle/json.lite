[← Contributing](README.md)

# Releasing

```mermaid
sequenceDiagram
    actor You
    participant Main as main
    participant GH as GitHub release
    participant CI
    participant NuGet
    You->>Main: push changelog entry
    You->>GH: publish release, tag v0.1.0
    GH->>CI: release event
    CI->>CI: tag → version 0.1.0
    CI->>CI: build · test · AOT · pack · demo
    CI->>NuGet: push 0.1.0 (Trusted Publishing)
```

No file in the repository holds the version: it comes from the tag.

| Tag | Version |
|---|---|
| `v1.2.3` | 1.2.3 |
| `v1.2.3-beta.1` | 1.2.3-beta.1 |
| anything else | ❌ release fails |
| local build | `0.0.0-dev` |
| other CI runs | `0.0.0-ci.<run>`, never published |

> [!IMPORTANT]
> The tagged commit must be in `main`.

## Before you tag

- Move the changelog's *Unreleased* entries under a heading for the new version.
- Check that `main` is green.

## Publication

- Publishes the exact package job 3 built and checked; never rebuilds. Re-runs skip a duplicate version.
- NuGet Trusted Publishing, user `neemle`. Policy: owner `neemle`, repository `json.lite`, workflow `ci.yml`, no
  environment.
- Only the publish job gets `id-token: write`, exchanged for a temporary key. No secrets stored.
