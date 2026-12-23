# Runtime async accepts code that C# should reject, and the code gives wrong answers

.NET 11 can run `async` methods in the runtime itself instead of through compiler-generated state machines.
You turn this on per project with `<Features>runtime-async=on</Features>`. It is off by default,
and Microsoft documents it as a [preview feature](https://learn.microsoft.com/dotnet/csharp/asynchronous-programming/runtime-async).

With the feature on, the C# compiler in the current SDK (11.0.101) no longer reports
[CS4007](https://learn.microsoft.com/dotnet/csharp/language-reference/compiler-messages/async-await-errors)
when a `Span<T>`, `ReadOnlySpan<T>` or another `ref struct` is used after an `await`. The code compiles without
a warning. At run time the span is empty once an `await` has suspended the method:

```csharp
static async Task<int> Sum(int[] data)
{
    int sum = 0;
    foreach (int x in new ReadOnlySpan<int>(data))
    {
        await Task.Yield();
        sum += x;
    }

    return sum;
}

// Sum([1, 2, 3, 4, 5]) returns 1, not 15. No exception.
```

A plain call is enough too. Here `Write` receives an empty text:

```csharp
Write("hello", await NextAsync());   // void Write(ReadOnlySpan<char> text, int number)
```

With the feature off, neither example compiles, which is correct.

**Tests can miss it.** The span is lost only when the `await` really suspends the method. If the awaited work is already
finished, as with a write to a `MemoryStream`, the answer is right. The same code then fails with real I/O.

- Reported in [dotnet/roslyn#86469](https://github.com/dotnet/roslyn/issues/86469) on 14 November 2026.
- Fixed in [dotnet/roslyn#86486](https://github.com/dotnet/roslyn/pull/86486) by akasakariko, merged on 17 November 2026.
- On 23 December 2026 the fix is in the source of the 11.0.2xx preview branch, but not in the 11.0.1xx branch that
  SDK 11.0.101 comes from.

## Results

Windows and Linux give the same results.

| Compiler | runtime async on | runtime async off |
|---|---|---|
| SDK 11.0.101 | compiles, wrong results | rejected with CS4007 |
| Microsoft.Net.Compilers.Toolset 5.12.0 | compiles, wrong results | rejected with CS4007 |
| Microsoft.Net.Compilers.Toolset 5.13.0 | compiles, wrong results | rejected with CS4007 |
| Toolset 5.16.0-1.26622.106 (daily build with the fix) | rejected with CS4007 | rejected with CS4007 |

Full tables: [Windows](results/windows.md), [Linux](results/linux.md).

What the wrong results look like on SDK 11.0.101:

| Case | Expected | Debug | Release |
|---|---|---|---|
| `foreach` over a span | 15 | 1 | 1 |
| the same `foreach`, but nothing suspends | 15 | 15 | 15 |
| text passed as `ReadOnlySpan<char>`, next argument awaits | 5 characters | 0 | 0 |
| index into a span | 15 | `IndexOutOfRangeException` | `IndexOutOfRangeException` |
| field of your own `ref struct` | 42 | 0 | 0 |
| the same `foreach` over an array | 15 | 15 | 15 |

## Run it

You need the .NET 11 SDK. No other setup.

```bash
dotnet run --project cases       # the wrong results
dotnet run matrix.cs             # every compiler, on and off; writes results/<os>.md
dotnet run stale-build.cs        # the trap described below
```

## Check your own project

Compile once with the feature off, into a separate folder:

```bash
dotnet build -p:Features=runtime-async=off --artifacts-path ./artifacts-check
```

CS4007 in that build marks the affected code. If your project sets other compiler features, repeat them in the
command, because `-p:Features` replaces the whole list. The documentation also names a `UseRuntimeAsync` property, but
SDK 11.0.101 does not know it: with `UseRuntimeAsync=false` and the feature on, the cases here still compile. A project that also targets .NET 10 or older with the feature
off gets this check for free from that target.

**Use a separate folder or `--no-incremental`.** Without it, the check can pass without compiling anything. MSBuild
decides whether to recompile from a hash of the compiler inputs, and `Features` is not part of that hash:

| Step, same output folder | Result |
|---|---|
| build with `runtime-async=on` | succeeds, compiled |
| switch to `off` on the command line | **succeeds, not compiled** |
| the same command with `--no-incremental` | rejected with CS4007 |
| change the value inside the project file instead | rejected with CS4007 |

`dotnet run stale-build.cs` reproduces this table. [dotnet/msbuild#15882](https://github.com/dotnet/msbuild/issues/15882)
describes the same gap for `Optimize`. Until it is closed, this in `Directory.Build.targets` makes a change of `Features`
trigger a compile:

```xml
<ItemGroup>
  <CoreCompileCache Include="$(Features)" />
</ItemGroup>
```

## Limits

- Only projects that turn runtime async on are affected.
- The daily compiler comes from the .NET team's public feed. Old daily builds may disappear from it.
- Tested on x64 only.

The scripts and the first version of this page were prepared with Claude. The bug was found while testing a real
application, and every number here comes from the scripts in this repository.

MIT licence.
