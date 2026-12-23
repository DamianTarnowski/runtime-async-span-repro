# How common is it?

On 23 December 2026 a scanner searched the source of 1,274 public repositories for spans and other ref structs that are
created before an `await` and used after it. It only reads source archives. It never builds or runs the code.

**These totals are preliminary.** They come from the first version of the scanner. A second scan with the corrected version is not finished yet.
After 755 of the 1,274 repositories it has found the same 49 places in the same 10 repositories. Its totals will replace the table.

| | |
|---|---|
| repositories read | 1,274 |
| with at least one project whose build files turn runtime async on | 1,229 |
| projects whose build files turn it on | 37,384, of which 21,836 are in dotnet/runtime and three copies of it |
| `async` methods, lambdas and local functions checked | 897,963 |
| places that the compiler should have rejected | 49 |
| repositories with such places | 10 |

Claude, which also wrote the scanner, then read every reported place in the source. 10 are in application or library code
(6 repositories), and 39 are in tests (5 repositories; one has both).

None of the programs was built or run. In all 10 repositories the feature is turned on without a condition, and none of the projects
with such places excludes files from the build. Whether an `await` suspends in the real program depends on its I/O. If it does, the
span is lost, and the result is wrong, an exception, or right by accident: [the result can change while the program runs](../README.md#the-result-can-change-while-the-program-runs).

The places, and what the code does there, are not described here, because the authors should hear about it first.

## Limits

- The repositories come from GitHub code search for `runtime-async=on` in project files, without forks. GitHub returns at most
  1000 results per query, so the list is not complete.
- The scanner does not download NuGet packages. It cannot see spans that come from package types, or code written by source
  generators, so it can miss places.
- It does not evaluate MSBuild conditions or properties. A project counts as "on" when any of its build files can turn the
  feature on, so 1,229 can be too high. The target framework is not checked, so projects that do not
  target .NET 11 are counted too.
- It reads every C# file under a project, also one that the project excludes from the build, and it assumes a Release build for
  `#if`.
- It reads the default branch, not published packages.

## Run it

```bash
dotnet run -c Release -- repos.txt results.jsonl --jobs 4 --cache cache    # one owner/name or folder per line
dotnet run -c Release -- --summary results.jsonl
bash check.sh                                                              # compares the scanner with the compiler
```

To check your own project, use the compiler instead: [Check your own project](../README.md#check-your-own-project).

`check.sh` compiles 103 small patterns with the feature off and compares the errors with the scanner's answer. They agree on
all 56 bad and 47 good ones.
