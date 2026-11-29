// filter-sarif - drop results in generated build output from CodeQL SARIF files before upload.
//
//   dotnet run scripts/ci/filter-sarif/Program.cs -- <directory> <tracked-file-list>   rewrite every *.sarif in the directory
//   dotnet run scripts/ci/filter-sarif/Program.cs -- --selftest
//
// CodeQL ignores paths-ignore for a language analysed with a build, so the C# job writes its SARIF to a
// directory, runs this script over it and uploads the result. One line per remaining result (rule id, path,
// start line) is printed.
// The tracked-file list is the output of `git ls-files -z --full-name` at the repository root: paths relative to
// the root, with forward slashes, the form CodeQL writes.
// A result is removed when the path of its primary location has an obj folder (src/Foo/obj/...) and is not in
// the tracked-file list, so a result in a committed file is always kept; Objects.cs and objects/ stay too.
// Rules, artifacts and every other part of the file are left as written.
// Exit codes: 0 done, 1 no SARIF file in the directory, 2 bad usage, 3 the tracked-file list is missing or empty.
// The file is Program.cs in a folder named for the tool because MA0048 needs a file named after its type, and
// top-level statements declare Program.
using System.Globalization;
using System.Text.Json.Nodes;

const string resultsKey = "results";

if (args.Contains("--selftest", StringComparer.Ordinal))
{
    return SelfTest();
}

return Run(args, Console.Out, Console.Error);

static int Run(string[] args, TextWriter output, TextWriter error)
{
    if (args.Length != 2)
    {
        error.WriteLine("usage: <directory> <tracked-file-list> | --selftest");
        return 2;
    }

    string directory = args[0];
    HashSet<string> tracked = File.Exists(args[1])
        ? [.. File.ReadAllText(args[1]).Split('\0', StringSplitOptions.RemoveEmptyEntries)]
        : [];
    if (tracked.Count == 0)
    {
        error.WriteLine($"no tracked files listed in {args[1]}; nothing was filtered");
        return 3;
    }

    string[] files = Directory.Exists(directory)
        ? [.. Directory.GetFiles(directory, "*.sarif").Order(StringComparer.Ordinal)]
        : [];
    if (files.Length == 0)
    {
        error.WriteLine($"no SARIF file in {directory}");
        return 1;
    }

    foreach (string path in files)
    {
        (int removed, List<string> remaining) = FilterFile(path, tracked);
        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(path)}: removed {removed} generated-file results, {remaining.Count} remain"));
        foreach (string line in remaining)
        {
            output.WriteLine($"  {line}");
        }
    }

    return 0;
}

static (int Removed, List<string> Remaining) FilterFile(string path, HashSet<string> tracked)
{
    JsonNode sarif = JsonNode.Parse(File.ReadAllText(path))!;
    int removed = 0;
    List<string> remaining = [];
    foreach (JsonNode run in (sarif["runs"]?.AsArray() ?? []).OfType<JsonNode>())
    {
        JsonNode[] results = [.. (run[resultsKey]?.AsArray() ?? []).OfType<JsonNode>()];
        JsonNode[] kept = [.. results.Where(result => !IsGenerated(Uri(result), tracked))];
        removed += results.Length - kept.Length;
        remaining.AddRange(kept.Select(result => string.Create(CultureInfo.InvariantCulture, $"{(string?)result["ruleId"] ?? string.Empty} {Uri(result)}:{Line(result)}")));
        run[resultsKey] = new JsonArray([.. kept.Select(result => result.DeepClone())]);
    }

    File.WriteAllText(path, sarif.ToJsonString());
    remaining.Sort(StringComparer.Ordinal);
    return (removed, remaining);
}

// Generated: under a folder named obj, and not a file anyone committed.
static bool IsGenerated(string uri, HashSet<string> tracked) =>
    !tracked.Contains(uri) && uri.Split('/').SkipLast(1).Contains("obj", StringComparer.Ordinal);

static JsonNode? PrimaryLocation(JsonNode result) =>
    result["locations"] is JsonArray { Count: > 0 } locations ? locations[0]?["physicalLocation"] : null;

static string Uri(JsonNode result) => (string?)PrimaryLocation(result)?["artifactLocation"]?["uri"] ?? string.Empty;

static int Line(JsonNode result) => (int?)PrimaryLocation(result)?["region"]?["startLine"] ?? 0;

static int SelfTest()
{
    List<string> failures = [];
    void Check(bool passed, string name)
    {
        if (!passed)
        {
            failures.Add(name);
        }
    }

    string root = Path.Join(Path.GetTempPath(), $"filter-sarif-{Guid.NewGuid():N}");
    try
    {
        string trackedList = CheckRewrite(Directory.CreateDirectory(root).FullName, Check);
        CheckRefusals(root, trackedList, Check);
    }
    finally
    {
        Directory.Delete(root, recursive: true);
    }

    if (failures.Count > 0)
    {
        Console.Error.WriteLine("SELFTEST FAILED: " + string.Join(" | ", failures));
        return 1;
    }

    Console.WriteLine("selftest ok");
    return 0;
}

// Returns the tracked-file list it wrote, for the refusal checks.
static string CheckRewrite(string root, Action<bool, string> check)
{
    const string authored = "src/Foo/Bar.cs";
    const string committedUnderObj = "src/Foo/obj/Authored.cs";

    // A committed file that happens to sit under a folder named obj is authored code, so it is kept.
    string trackedList = Path.Join(root, "tracked.txt");
    File.WriteAllText(trackedList, $"{authored}\0{committedUnderObj}\0");

    // Generated results are removed and the rest kept, in order, with the run's other parts untouched.
    string rewriteDir = Directory.CreateDirectory(Path.Join(root, "rewrite")).FullName;
    (string Uri, int Line)[] locations =
    [
        ("src/Foo/obj/Debug/net10.0/generated/Ctx.g.cs", 0),
        ("tests/Foo/obj/Debug/net10.0/XunitAutoGeneratedEntryPoint.cs", 0),
        ("obj/top.cs", 0),
        ("src/Foo/Objects.cs", 3),
        ("src/objects/Thing.cs", 5),
        ("src/Foo/obj", 0),
        (committedUnderObj, 9),
        (authored, 7),
    ];
    JsonArray results = [.. locations.Select(location => Result(location.Uri, location.Line)), new JsonObject { ["ruleId"] = "no-location" }];
    JsonObject document = new()
    {
        ["runs"] = new JsonArray(new JsonObject
        {
            ["tool"] = new JsonObject { ["driver"] = new JsonObject { ["name"] = "CodeQL" } },
            ["automationDetails"] = new JsonObject { ["id"] = ".github/workflows/codeql.yml:analyze/" },
            ["properties"] = new JsonObject { ["semmle.formatSpecifier"] = "2.1.0" },
            ["artifacts"] = new JsonArray(new JsonObject { ["location"] = new JsonObject { ["uri"] = "a" } }),
            [resultsKey] = results,
        }),
    };
    string csharp = Path.Join(rewriteDir, "csharp.sarif");
    File.WriteAllText(csharp, document.ToJsonString());
    (int code, string[] printed) = Capture(rewriteDir, trackedList);
    JsonNode written = JsonNode.Parse(File.ReadAllText(csharp))!["runs"]![0]!;
    string?[] kept = [.. written[resultsKey]!.AsArray().Select(result => (string?)PrimaryLocation(result!)?["artifactLocation"]?["uri"])];
    check(code == 0, "rewrite: exit 0");
    check(kept.SequenceEqual(["src/Foo/Objects.cs", "src/objects/Thing.cs", "src/Foo/obj", committedUnderObj, authored, null]), "rewrite: kept results");
    check(JsonNode.DeepEquals(written["tool"], JsonNode.Parse("""{"driver":{"name":"CodeQL"}}""")), "rewrite: tool untouched");
    check(JsonNode.DeepEquals(written["automationDetails"], JsonNode.Parse("""{"id":".github/workflows/codeql.yml:analyze/"}""")), "rewrite: automationDetails untouched");
    check(JsonNode.DeepEquals(written["properties"], JsonNode.Parse("""{"semmle.formatSpecifier":"2.1.0"}""")), "rewrite: properties untouched");
    check(JsonNode.DeepEquals(written["artifacts"], JsonNode.Parse("""[{"location":{"uri":"a"}}]""")), "rewrite: artifacts untouched");
    check(
        printed.SequenceEqual(
        [
            "csharp.sarif: removed 3 generated-file results, 6 remain",
            $"  cs/x {authored}:7",
            "  cs/x src/Foo/Objects.cs:3",
            $"  cs/x {committedUnderObj}:9",
            "  cs/x src/Foo/obj:0",
            "  cs/x src/objects/Thing.cs:5",
            "  no-location :0",
        ]),
        "rewrite: printed lines");
    return trackedList;
}

// A directory without SARIF fails, and so do bad usage and a missing or empty tracked-file list.
static void CheckRefusals(string root, string trackedList, Action<bool, string> check)
{
    string rewriteDir = Path.Join(root, "rewrite");
    string emptyDir = Directory.CreateDirectory(Path.Join(root, "empty")).FullName;
    string emptyList = Path.Join(root, "empty.txt");
    File.WriteAllText(emptyList, string.Empty);
    check(Capture(emptyDir, trackedList).Code == 1, "no SARIF: exit 1");
    check(Capture().Code == 2, "no arguments: exit 2");
    check(Capture(rewriteDir).Code == 2, "no tracked-file list: exit 2");
    check(Capture(rewriteDir, emptyList).Code == 3, "empty tracked-file list: exit 3");
    check(Capture(rewriteDir, Path.Join(root, "missing.txt")).Code == 3, "missing tracked-file list: exit 3");
}

static JsonObject Result(string uri, int line) => new()
{
    ["ruleId"] = "cs/x",
    ["locations"] = new JsonArray(new JsonObject
    {
        ["physicalLocation"] = new JsonObject
        {
            ["artifactLocation"] = new JsonObject { ["uri"] = uri },
            ["region"] = new JsonObject { ["startLine"] = line },
        },
    }),
};

static (int Code, string[] Output) Capture(params string[] arguments)
{
    using StringWriter output = new(CultureInfo.InvariantCulture);
    int code = Run(arguments, output, TextWriter.Null);
    return (code, [.. output.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.TrimEnd('\r'))]);
}
