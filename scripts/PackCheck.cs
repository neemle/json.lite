#:property EnableAotAnalyzer=false
#:property EnableTrimAnalyzer=false
#:property PublishAot=false
// Checks the packed Neemle.JsonLite package and builds a throwaway consumer against it.
//   dotnet run scripts/PackCheck.cs -- package <artifacts dir> [<version>]
// <version> is the version the package was packed with (CI passes the one it resolved from the release tag); without it
// the check expects the 0.0.0-dev placeholder of Directory.Build.props.
// Exit code 0 when every check passed, 1 when one failed, 2 when the check could not run.
using System.Diagnostics;
using System.IO.Compression;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Xml.Linq;

var root = FindRoot();
if (args.Length is < 2 or > 3 || args[0] != "package")
{
    Console.Error.WriteLine("usage: PackCheck.cs package <artifacts> [<version>]");
    return 2;
}
return Package.Run(root, Path.GetFullPath(args[1]), args.Length == 3 ? args[2] : null);

static string FindRoot()
{
    for (var d = new DirectoryInfo(Directory.GetCurrentDirectory()); d is not null; d = d.Parent)
        if (File.Exists(Path.Combine(d.FullName, "Neemle.JsonLite.slnx"))) return d.FullName;
    throw new DirectoryNotFoundException("run PackCheck.cs from inside the repository (no Neemle.JsonLite.slnx above the current directory)");
}

static class Package
{
    const string Id = "Neemle.JsonLite";
    const string RepositoryUrl = "https://github.com/neemle/json.lite";

    static readonly string[] Required =
    [
        "analyzers/dotnet/cs/Neemle.JsonLite.Generator.dll",
        "analyzers/dotnet/cs/Neemle.JsonLite.Emit.dll",
        "lib/net10.0/Neemle.JsonLite.Runtime.dll",
        "buildTransitive/Neemle.JsonLite.props",
        "buildTransitive/Neemle.JsonLite.targets",
        "README.md",
        "LICENSE",
        "icon.png",
    ];

    public static int Run(string root, string artifacts, string? expectedVersion)
    {
        var failures = new List<string>();
        var props = XDocument.Load(Path.Combine(root, "Directory.Build.props"));
        string Prop(string name) => props.Descendants(name).Select(e => e.Value.Trim()).FirstOrDefault() ?? "";
        var version = expectedVersion ?? Prop("Version");
        var composer = Prop("JsonLiteComposerVersion");
        var packages = Directory.Exists(artifacts) ? Directory.GetFiles(artifacts, Id + ".*.nupkg") : [];
        if (packages.Length != 1)
        {
            Console.WriteLine($"FAIL ONE_PACKAGE {artifacts} holds {packages.Length} {Id} package(s), expected exactly one");
            return 1;
        }
        var nupkg = packages[0];
        Check(failures, "FILE_NAME", Path.GetFileName(nupkg) == $"{Id}.{version}.nupkg",
            $"{Path.GetFileName(nupkg)}, expected {Id}.{version}.nupkg");
        using (var zip = ZipFile.OpenRead(nupkg))
        {
            var entries = zip.Entries.Select(e => e.FullName.Replace('\\', '/')).ToHashSet(StringComparer.Ordinal);
            foreach (var entry in Required) Check(failures, "ENTRY", entries.Contains(entry), entry + " is in the package");
            foreach (var entry in zip.Entries.Where(e => e.FullName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
                AssemblyVersions(entry, version, failures);
            foreach (var entry in entries.Where(e => e.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
                Check(failures, "NO_FOREIGN_ASSEMBLY", Path.GetFileName(entry).StartsWith(Id + ".", StringComparison.Ordinal),
                    entry + " is one of the package's own assemblies");
            var nuspecEntry = zip.Entries.Single(e => e.FullName.EndsWith(".nuspec", StringComparison.Ordinal));
            using var stream = nuspecEntry.Open();
            var nuspec = XDocument.Load(stream);
            XNamespace ns = nuspec.Root!.Name.Namespace;
            var metadata = nuspec.Root.Element(ns + "metadata")!;
            Check(failures, "VERSION", metadata.Element(ns + "version")?.Value == version, $"nuspec version {metadata.Element(ns + "version")?.Value}, expected {version}");
            Check(failures, "LICENSE", metadata.Element(ns + "license")?.Value == "MIT", "license expression MIT");
            Check(failures, "AUTHORS", metadata.Element(ns + "authors")?.Value == "Neemle", $"authors {metadata.Element(ns + "authors")?.Value}, expected Neemle");
            Check(failures, "README", metadata.Element(ns + "readme")?.Value == "README.md", "the package readme is README.md");
            Check(failures, "ICON", metadata.Element(ns + "icon")?.Value == "icon.png", $"nuspec icon {metadata.Element(ns + "icon")?.Value}, expected icon.png");
            Check(failures, "PROJECT_URL", metadata.Element(ns + "projectUrl")?.Value == RepositoryUrl, $"projectUrl {metadata.Element(ns + "projectUrl")?.Value}, expected {RepositoryUrl}");
            var repository = metadata.Element(ns + "repository");
            Check(failures, "REPOSITORY", (string?)repository?.Attribute("type") == "git" && (string?)repository?.Attribute("url") == RepositoryUrl,
                $"repository {(string?)repository?.Attribute("type")} {(string?)repository?.Attribute("url")}, expected git {RepositoryUrl}");
            Check(failures, "DESCRIPTION", (metadata.Element(ns + "description")?.Value ?? "").Length > 40, "the package has a description");
            Check(failures, "TAGS", (metadata.Element(ns + "tags")?.Value ?? "").Split(' ').Contains("json"), "the package is tagged json");
            Check(failures, "RELEASE_NOTES", (metadata.Element(ns + "releaseNotes")?.Value ?? "").Contains("CHANGELOG", StringComparison.Ordinal), "the release notes point at the CHANGELOG");
            var dependencies = metadata.Descendants(ns + "dependency").ToList();
            Check(failures, "ONE_DEPENDENCY", dependencies.Count == 1, $"{dependencies.Count} declared dependency(ies), expected only Neemle.CSharpComposer");
            var dependency = dependencies.FirstOrDefault(d => (string?)d.Attribute("id") == "Neemle.CSharpComposer");
            var range = (string?)dependency?.Attribute("version") ?? "";
            Check(failures, "COMPOSER_PIN", range == composer || range == $"[{composer}, )" || range == $"[{composer},)",
                $"Neemle.CSharpComposer dependency {range}, expected {composer} (JsonLiteComposerVersion)");
            var exclude = (string?)dependency?.Attribute("exclude") ?? "";
            Check(failures, "COMPOSER_COMPILE_ONLY", exclude.Contains("Runtime", StringComparison.Ordinal),
                $"Neemle.CSharpComposer is compile-only (exclude=\"{exclude}\")");
        }
        Consumer(root, artifacts, version, failures);
        foreach (var failure in failures) Console.WriteLine(failure);
        Console.WriteLine(failures.Count == 0 ? "pack check ok" : $"pack check FAILED ({failures.Count})");
        return failures.Count == 0 ? 0 : 1;
    }

    static void AssemblyVersions(ZipArchiveEntry entry, string version, List<string> failures)
    {
        using var content = new MemoryStream();
        using (var source = entry.Open()) source.CopyTo(content);
        content.Position = 0;
        using var pe = new PEReader(content);
        var metadata = pe.GetMetadataReader();
        var assembly = metadata.GetAssemblyDefinition();
        var expected = Version.Parse(version.Split('-')[0]);
        expected = new Version(expected.Major, expected.Minor, expected.Build, 0);
        Check(failures, "ASSEMBLY_VERSION", assembly.Version == expected,
            $"{entry.FullName} assembly version {assembly.Version}, expected {expected}");
        var attributes = new Dictionary<string, string>();
        foreach (var handle in assembly.GetCustomAttributes())
        {
            var attribute = metadata.GetCustomAttribute(handle);
            if (attribute.Constructor.Kind != HandleKind.MemberReference) continue;
            var constructor = metadata.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
            if (constructor.Parent.Kind != HandleKind.TypeReference) continue;
            var type = metadata.GetTypeReference((TypeReferenceHandle)constructor.Parent);
            if (metadata.GetString(type.Namespace) != "System.Reflection") continue;
            var name = metadata.GetString(type.Name);
            if (name is not ("AssemblyInformationalVersionAttribute" or "AssemblyFileVersionAttribute")) continue;
            var value = metadata.GetBlobReader(attribute.Value);
            if (value.ReadUInt16() == 1) attributes[name] = value.ReadSerializedString() ?? "";
        }
        foreach (var (name, wanted) in new[] { ("AssemblyInformationalVersionAttribute", version), ("AssemblyFileVersionAttribute", expected.ToString()) })
        {
            attributes.TryGetValue(name, out var actual);
            Check(failures, "ASSEMBLY_METADATA", actual == wanted,
                $"{entry.FullName} {name} {actual}, expected {wanted}");
        }
    }

    static void Consumer(string root, string artifacts, string version, List<string> failures)
    {
        var work = Path.Combine(Path.GetTempPath(), "jsonlite-consumer-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(work);
        try
        {
            var template = File.ReadAllText(Path.Combine(root, "tests/PackConsumer/Consumer.csproj.template"));
            File.WriteAllText(Path.Combine(work, "Consumer.csproj"), template.Replace("__VERSION__", version));
            File.Copy(Path.Combine(root, "tests/PackConsumer/Probe.cs"), Path.Combine(work, "Probe.cs"));
            File.WriteAllText(Path.Combine(work, "nuget.config"), $"""
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <config><add key="globalPackagesFolder" value="{Path.Combine(work, "packages")}" /></config>
                  <packageSources>
                    <clear />
                    <add key="local" value="{artifacts}" />
                    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
                  </packageSources>
                  <packageSourceMapping>
                    <packageSource key="local"><package pattern="Neemle.JsonLite" /></packageSource>
                    <packageSource key="nuget.org"><package pattern="*" /></packageSource>
                  </packageSourceMapping>
                </configuration>
                """);
            File.WriteAllText(Path.Combine(work, "Directory.Build.props"), "<Project />");
            var packages = Path.Combine(work, "packages");
            var build = Exec(work, "dotnet", "build -c Release -warnaserror -nologo -v q", packages);
            Check(failures, "CONSUMER_BUILD", build.Code == 0, "the consumer builds with -warnaserror" + (build.Code == 0 ? "" : ":\n" + build.Output));
            if (build.Code != 0) return;
            var bin = Path.Combine(work, "bin/Release/net10.0");
            foreach (var forbidden in new[] { "Neemle.CSharpComposer.dll", "Neemle.JsonLite.Emit.dll", "Neemle.JsonLite.Generator.dll" })
                Check(failures, "CONSUMER_OUTPUT", !File.Exists(Path.Combine(bin, forbidden)), forbidden + " is not copied into the consumer's output");
            Check(failures, "CONSUMER_RUNTIME", File.Exists(Path.Combine(bin, "Neemle.JsonLite.Runtime.dll")), "the runtime is in the consumer's output");
            var restored = Directory.Exists(Path.Combine(packages, "neemle.jsonlite", version));
            Check(failures, "CONSUMER_ISOLATED", restored, $"the consumer restored the packed package into its own folder {packages}, not a shared NuGet cache");
            var run = Exec(work, "dotnet", Path.Combine(bin, "Consumer.dll"), packages);
            Check(failures, "CONSUMER_RUN", run.Code == 0 && run.Output.Contains("consumer ok", StringComparison.Ordinal), "the consumer runs: " + run.Output.Trim());
        }
        finally
        {
            try { Directory.Delete(work, true); } catch (IOException) { }
        }
    }

    // NUGET_PACKAGES outranks the globalPackagesFolder of nuget.config, so it is set for the child too: a shared cache that
    // already holds this id and version from an earlier pack would otherwise be what the consumer builds against.
    static (int Code, string Output) Exec(string directory, string file, string arguments, string packages)
    {
        var start = new ProcessStartInfo(file, arguments) { WorkingDirectory = directory, RedirectStandardOutput = true, RedirectStandardError = true };
        start.Environment["NUGET_PACKAGES"] = packages;
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        return (process.ExitCode, stdout.Result + stderr.Result);
    }

    static void Check(List<string> failures, string code, bool passed, string detail)
    {
        if (passed) Console.WriteLine($"ok   {code} {detail}");
        else failures.Add($"FAIL {code} {detail}");
    }
}
