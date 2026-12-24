using System.Formats.Tar;
using System.IO.Compression;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

/// <summary>
/// The C# and MSBuild files of a repository. It works out which projects turn runtime async on by following
/// Directory.Build.* files and imports in the text. It does not evaluate conditions, so a project counts as on
/// when any of its files can turn the feature on.
/// </summary>
partial class Repository
{
    static readonly string[] AutoImported = ["Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props"];

    readonly Dictionary<string, string> _build = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, string> _sources = new(StringComparer.OrdinalIgnoreCase);
    readonly Dictionary<string, SyntaxTree> _trees = [];
    readonly Dictionary<string, CSharpCompilation?> _compilations = [];
    readonly Dictionary<string, List<string>> _files = [];
    readonly Dictionary<string, List<string>> _inputs = [];

    public string Commit { get; private set; } = "";

    public string[] Projects => field ??= [.. _build.Keys.Where(IsProject)];

    // For each project, the projects that reference it.
    ILookup<string, string> Users => field ??= Projects.SelectMany(p => References(p).Select(r => (Used: r, By: p)))
        .ToLookup(x => x.Used, x => x.By, StringComparer.OrdinalIgnoreCase);

    /// <summary>Reads a local folder, a saved copy in <paramref name="cache"/>, or the archive from GitHub.</summary>
    public static async Task<Repository> Load(string name, string? cache, HttpClient http)
    {
        var repository = new Repository();
        if (Directory.Exists(name))
        {
            foreach (string file in Directory.EnumerateFiles(name, "*", SearchOption.AllDirectories)
                .Where(f => IsWanted(f) && !Path.GetRelativePath(name, f).Split('\\', '/').Any(p => p is "bin" or "obj")))
                repository.Add(Path.GetRelativePath(name, file).Replace('\\', '/'), await File.ReadAllTextAsync(file));
            return repository;
        }

        string? saved = cache is null ? null : Path.Combine(cache, name.Replace('/', '+') + ".zip");
        if (File.Exists(saved))
        {
            using ZipArchive zip = ZipFile.OpenRead(saved);
            repository.Commit = zip.Comment;
            foreach (ZipArchiveEntry entry in zip.Entries)
                repository.Add(entry.FullName, await new StreamReader(entry.Open()).ReadToEndAsync());
            return repository;
        }

        const long MaxCharacters = 400_000_000;
        long characters = 0;
        using (Stream archive = await http.GetStreamAsync($"https://codeload.github.com/{name}/tar.gz/HEAD"))
        using (var tar = new TarReader(new GZipStream(archive, CompressionMode.Decompress)))
        {
            while (await tar.GetNextEntryAsync() is { } entry)
            {
                if (entry is PaxGlobalExtendedAttributesTarEntry header)
                    repository.Commit = header.GlobalExtendedAttributes.GetValueOrDefault("comment", "");
                if (entry.DataStream is null || entry.Length > 4_000_000 || !IsWanted(entry.Name))
                    continue;

                string text = await new StreamReader(entry.DataStream).ReadToEndAsync();
                repository.Add(entry.Name[(entry.Name.IndexOf('/') + 1)..], text);
                if ((characters += text.Length) > MaxCharacters)
                    throw new InvalidDataException("too large");
            }
        }

        if (saved is not null)
            await repository.Save(saved);
        return repository;
    }

    async Task Save(string path)
    {
        File.Delete(path + ".part");   // left by an interrupted run
        using (ZipArchive zip = ZipFile.Open(path + ".part", ZipArchiveMode.Create))
        {
            zip.Comment = Commit;
            foreach (var (name, text) in _build.Concat(_sources))
            {
                await using var writer = new StreamWriter(zip.CreateEntry(name, CompressionLevel.Fastest).Open());
                await writer.WriteAsync(text);
            }
        }

        File.Move(path + ".part", path, overwrite: true);
    }

    static bool IsWanted(string path) => Path.GetExtension(path).ToLowerInvariant() is ".cs" or ".csproj" or ".props" or ".targets";

    static bool IsProject(string path) => path.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase);

    void Add(string path, string text)
    {
        if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            _sources[path] = text;
        else
            _build[path] = Comment.Replace(text, "");
    }

    static string Folder(string path) => path[..(path.LastIndexOf('/') + 1)];

    static string Parent(string folder) => Folder(folder.TrimEnd('/'));

    /// <summary>The build files that turn the feature on for this project. Empty when nothing does.</summary>
    public string[] Switches(string project) => [.. Inputs(project).Where(f => SwitchedOn.IsMatch(_build[f]))];

    public string Targets(string project) =>
        Inputs(project).Select(f => TargetFramework.Match(_build[f])).FirstOrDefault(m => m.Success)?.Groups[1].Value.Trim() ?? "";

    // The project, the nearest Directory.Build.* files above it, and everything they import.
    List<string> Inputs(string project)
    {
        if (_inputs.TryGetValue(project, out List<string>? known))
            return known;

        List<string> inputs = _inputs[project] = [project];
        foreach (string name in AutoImported)
        {
            for (string folder = Folder(project); ; folder = Parent(folder))
            {
                if (_build.TryGetValue(folder + name, out string? text))
                {
                    inputs.Add(folder + name);
                    // MSBuild stops at the nearest file, unless that one imports the next.
                    if (!Import.Matches(text).Any(m => m.Groups[1].Value.Contains(name, StringComparison.OrdinalIgnoreCase)))
                        break;
                }

                if (folder == "")
                    break;
            }
        }

        for (int i = 0; i < inputs.Count; i++)
        {
            foreach (Match import in Import.Matches(_build[inputs[i]]))
            {
                if (Resolve(inputs[i], import.Groups[1].Value) is { } file && !inputs.Contains(file, StringComparer.OrdinalIgnoreCase))
                    inputs.Add(file);
            }
        }

        return inputs;
    }

    // A path that starts with a property, such as $(RepoRoot)eng/Common.props, is matched by its tail.
    string? Resolve(string from, string reference)
    {
        string path = reference.Replace('\\', '/');
        if (!path.Contains("$("))
            return Known(Combine(Folder(from), path));
        path = path[(path.LastIndexOf(')') + 1)..].TrimStart('/');
        return Known(Combine(Folder(from), path)) ?? Known(path)
            ?? (path.Length == 0 ? null : _build.Keys.FirstOrDefault(k => k.EndsWith("/" + path, StringComparison.OrdinalIgnoreCase)));
    }

    string? Known(string path) => _build.ContainsKey(path) ? path : null;

    static string Combine(string folder, string relative)
    {
        var parts = new List<string>(folder.Split('/', StringSplitOptions.RemoveEmptyEntries));
        foreach (string part in relative.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == ".." && parts.Count > 0)
                parts.RemoveAt(parts.Count - 1);
            else if (part is not ("." or ".."))
                parts.Add(part);
        }

        return string.Join('/', parts);
    }

    /// <summary>Files under the project folder that belong to no nested project, and files it links from elsewhere.</summary>
    public List<string> Files(string project)
    {
        if (_files.Count == 0)
        {
            foreach (string p in Projects)
                _files[p] = [];
            ILookup<string, string> byFolder = Projects.ToLookup(Folder, StringComparer.OrdinalIgnoreCase);
            foreach (string source in _sources.Keys)
            {
                for (string folder = Folder(source); ; folder = Parent(folder))
                {
                    if (byFolder.Contains(folder))
                    {
                        foreach (string p in byFolder[folder])
                            _files[p].Add(source);
                        break;
                    }

                    if (folder == "")
                        break;
                }
            }

            foreach (string p in Projects)
            {
                var known = new HashSet<string>(_files[p], StringComparer.OrdinalIgnoreCase);
                foreach (Match link in Compile.Matches(_build[p]))
                {
                    string path = link.Groups[1].Value.Replace('\\', '/');
                    int star = path.IndexOf('*');
                    string target = Combine(Folder(p), star < 0 ? path : path[..star]);
                    IEnumerable<string> linked = star >= 0 ? _sources.Keys.Where(s => s.StartsWith(target + "/", StringComparison.OrdinalIgnoreCase))
                        : _sources.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(target, out string? actual, out _) ? [actual] : [];
                    _files[p].AddRange(linked.Where(known.Add));
                }
            }
        }

        return _files[project];
    }

    /// <summary>One compilation per project, with the projects it references. Internal types are visible to the projects that reference them.</summary>
    public CSharpCompilation? Compilation(string project)
    {
        if (_compilations.TryGetValue(project, out CSharpCompilation? known))
            return known;

        _compilations[project] = null; // guards against a cycle
        List<string> inputs = Inputs(project);
        MetadataReference[] references = [.. References(project)
            .Select(Compilation).OfType<CSharpCompilation>().Select(c => c.ToMetadataReference())];
        string extra = string.Concat(inputs.SelectMany(f => Using.Matches(_build[f])).Select(m => $"global using {m.Groups[1].Value};\n").Distinct())
            + string.Concat(Users[project].Select(p => $"[assembly: System.Runtime.CompilerServices.InternalsVisibleTo(\"{AssemblyName(p)}\")]\n"));
        SyntaxTree[] trees = [.. Files(project).Select(Tree), Finder.Parse("project.cs", extra)];
        return _compilations[project] = Finder.Compile(AssemblyName(project), trees, references);
    }

    IEnumerable<string> References(string project) => Inputs(project)
        .SelectMany(f => ProjectReference.Matches(_build[f]).Select(m => Resolve(f, m.Groups[1].Value)))
        .OfType<string>().Where(IsProject).Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>Frees the compilation of a project that no other project needs. Some repositories have thousands of test projects.</summary>
    public void Release(string project)
    {
        if (!Users.Contains(project))
            _compilations.Remove(project);
    }

    SyntaxTree Tree(string path) => _trees.TryGetValue(path, out SyntaxTree? tree) ? tree : _trees[path] = Finder.Parse(path, _sources[path]);

    static string AssemblyName(string project) => Regex.Replace(project, "[^A-Za-z0-9.]", "_");

    [GeneratedRegex("<!--.*?-->", RegexOptions.Singleline)]
    private static partial Regex Comment { get; }

    [GeneratedRegex(@"runtime-async\s*=\s*(on|\$\()", RegexOptions.IgnoreCase)]
    private static partial Regex SwitchedOn { get; }

    [GeneratedRegex("<TargetFrameworks?(?:\\s[^>]*)?>([^<]+)<")]
    private static partial Regex TargetFramework { get; }

    [GeneratedRegex("<Import\\s[^>]*?Project\\s*=\\s*\"([^\"]+)\"")]
    private static partial Regex Import { get; }

    [GeneratedRegex("<ProjectReference\\s[^>]*?Include\\s*=\\s*\"([^\"]+)\"")]
    private static partial Regex ProjectReference { get; }

    [GeneratedRegex("<Compile\\s[^>]*?Include\\s*=\\s*\"([^\"]+\\.cs)\"")]
    private static partial Regex Compile { get; }

    [GeneratedRegex("<Using\\s+Include\\s*=\\s*\"([A-Za-z0-9_.]+)\"\\s*/>")]
    private static partial Regex Using { get; }
}
