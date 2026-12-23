// Looks for the affected pattern in public repositories. It downloads source archives and reads them.
// It never builds or runs the downloaded code.
//   dotnet run -- repos.txt results.jsonl [--jobs 4] [--cache folder]
//       one owner/name or local folder per line; finished ones are skipped on a restart, failed ones are tried again
//   dotnet run -- --check check
//       scan every C# file in a folder, whatever its projects say
//   dotnet run -- --summary results.jsonl
using System.Text.Json;

if (args is ["--check", var folder])
{
    string[] files = [.. Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories)
        .Where(f => !Path.GetRelativePath(folder, f).Split('\\', '/').Any(p => p is "bin" or "obj"))];
    var (bodies, candidates) = Finder.Scan(Finder.Compile("check", files.Select(f => Finder.Parse(f, File.ReadAllText(f))), []), []);
    Console.WriteLine($"{bodies} async bodies, {candidates.Count} candidates");
    candidates.ForEach(Console.WriteLine);
    return;
}

if (args is ["--summary", var saved])
{
    RepoResult[] all = [.. File.ReadLines(saved).Select(l => JsonSerializer.Deserialize<RepoResult>(l)!)];
    RepoResult[] on = [.. all.Where(r => r.Projects > 0)];
    Console.WriteLine($"""
        repositories read: {all.Count(r => r.Error is null)} of {all.Length}
        repositories where a project turns the feature on: {on.Length}
        projects with the feature on: {on.Sum(r => r.Projects)}
        async bodies checked: {on.Sum(r => r.AsyncBodies)}
        findings: {on.Sum(r => r.Candidates!.Count)} in {on.Count(r => r.Candidates!.Count > 0)} repositories
        """);
    foreach (RepoResult r in all.Where(r => r.Error is not null))
        Console.WriteLine($"not read: {r.Repo}: {r.Error}");
    foreach (var (r, c) in on.SelectMany(r => r.Candidates!.Select(c => (r, c))))
        Console.WriteLine($"{r.Repo} {c.Path}:{c.Line} {c.Kind} {c.Type} [{c.Targets}] {c.Text}");
    return;
}

string output = args[1];
var options = args.Skip(2).Chunk(2).ToDictionary(o => o[0], o => o[1]);
int jobs = int.Parse(options.GetValueOrDefault("--jobs", "4"));
string? cache = options.GetValueOrDefault("--cache");
if (cache is not null)
    Directory.CreateDirectory(cache);

string[] finishedLines = File.Exists(output)
    ? [.. File.ReadLines(output).Where(l => JsonSerializer.Deserialize<RepoResult>(l) is { Error: null or "too large" })] : [];
File.WriteAllLines(output, finishedLines);
HashSet<string> done = [.. finishedLines.Select(l => JsonSerializer.Deserialize<RepoResult>(l)!.Repo)];
string[] repos = [.. File.ReadLines(args[0]).Select(l => l.Trim()).Where(l => l.Length > 0 && !done.Contains(l)).Distinct()];
using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(4) };
http.DefaultRequestHeaders.UserAgent.ParseAdd("source-survey/1.0");
var gate = new Lock();
int finished = 0;

await Parallel.ForEachAsync(repos, new ParallelOptions { MaxDegreeOfParallelism = jobs }, async (repo, _) =>
{
    RepoResult result;
    try
    {
        result = Survey(repo, await Repository.Load(repo, cache, http));
    }
    catch (Exception e)
    {
        result = new(repo, Error: e is InvalidDataException ? e.Message : e.GetType().Name + ": " + e.Message);
    }

    lock (gate)
    {
        File.AppendAllText(output, JsonSerializer.Serialize(result) + "\n");
        Console.WriteLine($"{++finished}/{repos.Length} {repo} projects={result.Projects} async={result.AsyncBodies} "
            + $"candidates={result.Candidates?.Count} {result.Error}");
    }
});

static RepoResult Survey(string name, Repository repository)
{
    string[] on = [.. repository.Projects.Where(p => repository.Switches(p).Length > 0)];
    int bodies = 0;
    var candidates = new List<Candidate>();
    var scanned = new HashSet<string>();
    foreach (string project in on)
    {
        var (count, found) = Finder.Scan(repository.Compilation(project)!, scanned);
        bodies += count;
        candidates.AddRange(found.Select(c => c with { Project = project, Targets = repository.Targets(project) }));
        scanned.UnionWith(repository.Files(project));
        repository.Release(project);
    }

    return new(name, repository.Commit, on.Length, [.. on.Select(repository.Targets).Distinct()],
        [.. on.SelectMany(repository.Switches).Distinct()], scanned.Count, bodies, candidates);
}

record RepoResult(string Repo, string Commit = "", int Projects = 0, string[]? Targets = null,
    string[]? Switches = null, int Files = 0, int AsyncBodies = 0, List<Candidate>? Candidates = null, string? Error = null);
