[← Contributing](README.md)

# Coverage gate

**100%** line, branch and method coverage of `Neemle.JsonLite.Runtime`, `.Emit` and `.Generator`.

```mermaid
flowchart LR
    T[dotnet test<br/>+ coverage] --> X[(coverage.cobertura.xml)]
    X --> G[[scripts/CoverageGate.cs]]
    G -- all 100% --> OK([exit 0 ✅])
    G -- gaps listed --> FAIL([exit 1 ❌])
    G -- no or many reports,<br/>bad arguments --> ERR([exit 2 ⚠️])
```

```bash
dotnet build Neemle.JsonLite.slnx -c Release -warnaserror -p:JsonLiteCoverage=true
dotnet test tests/Tests -c Release --no-build --settings tests/coverage.runsettings \
    --collect:"XPlat Code Coverage" --results-directory TestResults/coverage
dotnet run scripts/CoverageGate.cs -- TestResults/coverage Tests
```

> [!TIP]
> Use an empty results directory each time. When the gate fails it lists every uncovered line, branch and method.

> [!NOTE]
> `-p:JsonLiteCoverage=true` keeps the real source paths in the build. Without it a Release build maps them to `/_/`,
> coverlet cannot find the sources and the report comes out empty.

[`CoverageGate.cs`](../../scripts/CoverageGate.cs) is a file-based app with no dependencies beyond the .NET base class
library; it is not part of the solution or the package.
