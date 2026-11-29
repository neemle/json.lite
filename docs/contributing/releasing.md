[← Contributing](README.md)

# Releasing

```mermaid
sequenceDiagram
    actor You
    participant Main as main
    participant GH as GitHub
    participant CI
    participant NuGet
    You->>Main: push changelog entry
    You->>GH: push tag v0.1.0
    GH->>CI: tag push event
    CI->>CI: tag → version 0.1.0
    CI->>CI: build · test · AOT · pack · demo
    CI->>NuGet: push 0.1.0 (Trusted Publishing)
```

The release version comes from the tag. CI passes it to MSBuild as `Version` for the solution, package, NativeAOT
smoke and demo builds. The package check verifies the NuGet version and the versions embedded in its assemblies.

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

```sh
git tag -a v0.1.0 -m 'Release 0.1.0'
git push origin refs/tags/v0.1.0
```

Pushing the tag starts publication; creating a GitHub Release is optional and does not start another run.

## Publication

- Publishes the exact package job 3 built and checked; never rebuilds. Re-runs skip a duplicate version.
- NuGet Trusted Publishing, user `neemle`. Policy: owner `neemle`, repository `json.lite`, workflow `ci.yml`, no
  environment.
- Only the publish job gets `id-token: write`, exchanged for a temporary key. No secrets stored.
