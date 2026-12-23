// Shows that switching runtime async on the command line does not recompile the project.
// A check that relies on it reports success without compiling anything.
//   dotnet run stale-build.cs
using System.Diagnostics;
using System.Text.RegularExpressions;

string root = Path.GetDirectoryName(AppContext.GetData("EntryPointFilePath") as string)!;
string work = Directory.CreateTempSubdirectory("stale-build-").FullName;
foreach (string file in (string[])["Cases.csproj", "Program.cs"])
    File.Copy(Path.Combine(root, "cases", file), Path.Combine(work, file));
string dll = Path.Combine(work, "bin", "Release", "net11.0", "Cases.dll");

await Step("1. build with runtime-async=on", "-p:RuntimeAsync=on");
await Step("2. same folder, only LangVersion changes (control)", "-p:RuntimeAsync=on", "-p:LangVersion=14");
await Step("3. back to the default language version", "-p:RuntimeAsync=on");
await Step("4. same folder, only runtime-async changes to off", "-p:RuntimeAsync=off");
await Step("5. the same command with --no-incremental", "-p:RuntimeAsync=off", "--no-incremental");

await Step("6. clean state again, runtime-async=on", "-p:RuntimeAsync=on", "--no-incremental");
string project = Path.Combine(work, "Cases.csproj");
File.WriteAllText(project, File.ReadAllText(project).Replace(">on</RuntimeAsync>", ">off</RuntimeAsync>"));
await Step("7. runtime-async changed to off inside the project file");

Directory.Delete(work, recursive: true);

async Task Step(string name, params string[] arguments)
{
    DateTime before = File.Exists(dll) ? File.GetLastWriteTimeUtc(dll) : default;
    var start = new ProcessStartInfo("dotnet",
        ["build", work, "-c", "Release", "--nologo", "-v", "q", "-nodeReuse:false", "-p:UseSharedCompilation=false", .. arguments])
    {
        RedirectStandardOutput = true,
    };
    start.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
    using var process = Process.Start(start)!;
    string output = await process.StandardOutput.ReadToEndAsync();
    await process.WaitForExitAsync();

    string result = process.ExitCode != 0
        ? "rejected with " + string.Join(", ", Regex.Matches(output, @"error (\w+)").Select(m => m.Groups[1].Value).Distinct())
        : File.GetLastWriteTimeUtc(dll) > before ? "succeeds, compiled" : "succeeds, NOT compiled";
    Console.WriteLine($"{name,-58} {result}");
}
