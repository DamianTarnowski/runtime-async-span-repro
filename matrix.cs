// Builds and runs the cases with several compilers, with runtime async on and off.
//   dotnet run matrix.cs                 print the table and save it under results/
//   dotnet run matrix.cs -- --jobs 1     one build at a time
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

string root = Path.GetDirectoryName(AppContext.GetData("EntryPointFilePath") as string)!;
int jobs = args is ["--jobs", var n] ? int.Parse(n) : Math.Clamp(Environment.ProcessorCount / 4, 1, 4);
string work = Directory.CreateTempSubdirectory("runtime-async-span-").FullName;

string sdk = (await Exec("dotnet", "--version")).Output.Trim();
(string Label, string Version)[] compilers =
[
    ($"in SDK {sdk}", ""),
    ("5.12.0", "5.12.0"),
    ("5.13.0", "5.13.0"),
    ("5.16.0-1.26622.106 (daily, has the fix)", "5.16.0-1.26622.106"),
];

var builds =
    (from compiler in compilers
     from mode in (string[])["on", "off"]
     from configuration in compiler.Version == "" ? (string[])["Debug", "Release"] : ["Release"]
     select (compiler, mode, configuration)).ToArray();

// One restore per compiler, then every variant is compiled from scratch (--no-incremental, see stale-build.cs).
var results = new Result[builds.Length];
try
{
    var options = new ParallelOptions { MaxDegreeOfParallelism = jobs };
    await Parallel.ForEachAsync(builds.Index().GroupBy(b => b.Item.compiler), options, async (group, _) =>
    {
        string output = Path.Combine(work, group.Key.Version is "" ? "sdk" : group.Key.Version);
        string[] common = [Path.Combine(root, "cases"), "-nodeReuse:false", "-p:UseSharedCompilation=false",
            $"-p:CompilerVersion={group.Key.Version}", "--artifacts-path", output];
        var restore = await Exec("dotnet", ["restore", .. common]);
        if (restore.ExitCode != 0)
            throw new InvalidOperationException(restore.Output);

        foreach (var (i, (compiler, mode, configuration)) in group)
        {
            var build = await Exec("dotnet", ["build", .. common, "-c", configuration, "--no-restore", "--no-incremental",
                "--nologo", "-v", "q", $"-p:RuntimeAsync={mode}"]);
            string[] errors = [.. Regex.Matches(build.Output, @"(\w+\.cs\(\d+,\d+\): )?error (?<code>\w+)")
                .DistinctBy(m => m.Value).Select(m => m.Groups["code"].Value)];
            string[] rows = [];
            if (build.ExitCode == 0)
            {
                string dll = Path.Combine(output, "bin", "Cases", configuration.ToLowerInvariant(), "Cases.dll");
                var run = await Exec("dotnet", dll);
                if (run.ExitCode != 0)
                    throw new InvalidOperationException(run.Output);
                rows = run.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            }

            results[i] = new(compiler.Label, mode, configuration, build.ExitCode, errors, rows);
        }
    });
}
finally
{
    Directory.Delete(work, recursive: true);
}

var report = new StringBuilder();
report.AppendLine($"# Results on {RuntimeInformation.OSDescription.Trim()} ({RuntimeInformation.OSArchitecture})");
report.AppendLine();
report.AppendLine($"Written by `dotnet run matrix.cs` on {DateTime.UtcNow:yyyy-MM-dd}. SDK {sdk}, runtime {Environment.Version}.");
report.AppendLine();
report.AppendLine("| Compiler | runtime-async | Configuration | Build | foreach over a span (15) | same loop, nothing suspends (15) | text argument before an await (5) | index into a span (15) | own ref struct (42) | control: array (15) |");
report.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
foreach (Result r in results)
{
    string build = r.ExitCode == 0 ? "**succeeds**" : "rejected: " + string.Join(", ", r.Errors.CountBy(e => e).Select(g => $"{g.Value}× {g.Key}"));
    string[] cells = r.ExitCode == 0 ? [.. r.Rows.Select(row => row.Split('|')[2])] : ["–", "–", "–", "–", "–", "–"];
    report.AppendLine($"| {r.Compiler} | {r.Mode} | {r.Configuration} | {build} | {string.Join(" | ", cells)} |");
}

string os = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";
Directory.CreateDirectory(Path.Combine(root, "results"));
await File.WriteAllTextAsync(Path.Combine(root, "results", os + ".md"), report.Replace("\r\n", "\n").ToString());
Console.WriteLine(report);

static async Task<(int ExitCode, string Output)> Exec(string file, params string[] arguments)
{
    var start = new ProcessStartInfo(file, arguments) { RedirectStandardOutput = true, RedirectStandardError = true };
    start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
    start.Environment["DOTNET_NOLOGO"] = "1";
    using var process = Process.Start(start)!;
    var output = process.StandardOutput.ReadToEndAsync();
    var error = process.StandardError.ReadToEndAsync();
    await process.WaitForExitAsync();
    return (process.ExitCode, await output + await error);
}

record Result(string Compiler, string Mode, string Configuration, int ExitCode, string[] Errors, string[] Rows);
