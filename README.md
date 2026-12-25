# .NET 11 runtime async and CS4007

**[Guide to the tables from 23 December 2026](docs/reading-results.md)** · [Polski](README.pl.md) · [Windows](results/windows.md) · [Ubuntu](results/linux.md)

The Windows and Ubuntu reports agree on all ten configurations. Six stopped with the expected CS4007 diagnostic. Four built, but some values computed by the resulting programs differed from the expected values.

![The ten rows agree on Windows and Ubuntu x64. Rows 1, 2, 5 and 7 built. The others were rejected with CS4007.](docs/builds.svg)

## What was observed

.NET 11 can run `async` methods in the runtime itself instead of through compiler-generated state machines.
You turn this on per project with `<Features>runtime-async=on</Features>`. It is off by default,
and Microsoft documents it as a [preview feature](https://learn.microsoft.com/dotnet/csharp/asynchronous-programming/runtime-async).

With the feature on, the C# compiler bundled with SDK 11.0.101 did not report
[CS4007](https://learn.microsoft.com/dotnet/csharp/language-reference/compiler-messages/async-await-errors)
when a `Span<T>`, `ReadOnlySpan<T>` or another `ref struct` is created before an `await` and used after it. The code
compiles without a warning. At run time the span is lost once the `await` has suspended the method:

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

// The first calls of Sum([1, 2, 3, 4, 5]) return 1, not 15. No exception.
```

A plain call is enough too. Here `Write` receives an empty text in its first calls:

```csharp
Write("hello", await NextAsync());   // void Write(ReadOnlySpan<char> text, int number)
```

With the feature off, neither example compiles, which is correct.

## The result can change while the program runs

By default, a Release build first compiles a method quickly, with few optimizations. After a number of calls the JIT compiles it
again, optimized. The two versions lose different parts of the span, so the same method first gives a wrong answer in silence and
later throws, or even starts to work. In one run the change came at the 78th call, but the number varies widely:

| How the method is compiled | `foreach` over an array as a span, expected 15 | length of `"hello"`, passed next to an awaited argument, expected 5 |
|---|---|---|
| Debug, and the first calls in Release | 1 | 0 |
| optimized by the JIT, later in the same run | `NullReferenceException` | 5, by accident |
| Native AOT | `NullReferenceException` | 5, by accident |

A separate probe, `what-survives.cs`, shows why. In the first version the whole span is gone. In the optimized one the span keeps its
length but points to nothing. The [JIT source](https://github.com/dotnet/runtime/blob/ff7c4eac04300c190b7d1eb00a88148432228e10/src/coreclr/jit/asyncanalysis.cpp#L778-L792)
says that managed references into memory (byrefs) and ref structs are not saved when a method suspends, and that the JIT expects the
byrefs to be unused by then. As I read it, optimized code keeps the length because the JIT has split the span into separate
variables. Measurements, also for ReadyToRun: [results/compiled-code.md](results/compiled-code.md).

**Tests can miss it.** The span is lost only when the `await` really suspends the method. If the awaited work is already
finished, as with a write to a `MemoryStream`, the answer is right. The same code then fails with real I/O. With the default settings,
a test that calls the method once also misses what the optimized version does.

**It happens in real code.** Of 1,227 public repositories whose build files turn the feature on, 10 have code that the compiler
should have rejected. How this was counted, and its limits: [survey](survey/README.md).

- Reported in [dotnet/roslyn#86469](https://github.com/dotnet/roslyn/issues/86469) on 14 November 2026.
- Fixed in [dotnet/roslyn#86486](https://github.com/dotnet/roslyn/pull/86486) by akasakariko, merged on 17 November 2026.
- On 23 December 2026 the fix is in the Roslyn branches `main`, `release/insiders` and `release/stable`, but not in
  `release/11.0.1xx`, which SDK 11.0.101 comes from.

## Results

The recorded Windows and Ubuntu x64 tables agree. See the [reading guide](docs/reading-results.md) for what the rows count.

| Compiler | runtime async on | runtime async off |
|---|---|---|
| SDK 11.0.101 | compiles, wrong results | rejected with CS4007 |
| Microsoft.Net.Compilers.Toolset 5.12.0 (the compiler of SDK 11.0.100) | compiles, wrong results | rejected with CS4007 |
| Microsoft.Net.Compilers.Toolset 5.13.0 | compiles, wrong results | rejected with CS4007 |
| Toolset 5.16.0-1.26622.106 (daily build with the fix) | rejected with CS4007 | rejected with CS4007 |

Full tables: [Windows](results/windows.md), [Linux](results/linux.md).

What the wrong results look like on SDK 11.0.101. Each case is called once, so Release shows the first,
quickly compiled version:

| Case | Expected | Debug | Release |
|---|---|---|---|
| `foreach` over a span | 15 | 1 | 1 |
| the same `foreach`, but nothing suspends | 15 | 15 | 15 |
| text passed as `ReadOnlySpan<char>`, next argument awaits | 5 characters | 0 | 0 |
| index into a span | 15 | `IndexOutOfRangeException` | `IndexOutOfRangeException` |
| field of your own `ref struct` | 42 | 0 | 0 |
| the same `foreach` over an array | 15 | 15 | 15 |

On runtime 11.0.0 the field case still gives 42. Since [dotnet/runtime#136166](https://github.com/dotnet/runtime/pull/136166),
which is part of 11.0.1, a `ref struct` is never saved as a whole, though optimized code can still keep its plain fields. One that also
holds a span is emptied on 11.0.0 too.

## Run it

You need the .NET 11 SDK. No other setup.

```bash
dotnet run --project cases                        # the wrong results
dotnet run -c Release changes-while-running.cs    # how they change during one run
dotnet run matrix.cs                              # every compiler, on and off; writes results/<os>.md
dotnet run stale-build.cs                         # the trap described below
dotnet run what-survives.cs                       # what is left of a span after an await
```

## Check your own project

Compile once with the feature off, into a separate folder:

```bash
dotnet build -p:Features=runtime-async=off --artifacts-path ./obj/artifacts-check
```

Keep the folder inside `obj`, which the SDK leaves out when it collects source files. From a folder such as `./artifacts-check` the next
ordinary build picks up generated files and fails.

CS4007 in that build marks affected code. The compiler can stop before it has reported every place, so fix and repeat
until the build is clean. The check covers one configuration: code inside `#if` needs its own run, for example with
`-c Release`. If your project sets other compiler features, repeat them, because `-p:Features` replaces the whole list. On the
command line they are separated with `%3B`: `-p:Features=strict%3Bruntime-async=off`.

The documentation also names a `UseRuntimeAsync` property. No file of SDK 11.0.101 contains that name, and with
`UseRuntimeAsync=false` and the feature on, the cases here still compile.

A project that also targets .NET 10 or older, with the feature off there, gets this check for free from that target. That
covers the code compiled for the older target, not code inside `#if NET11_0_OR_GREATER`.

The compiler with the fix will reject this code too, so an affected project will stop building after that SDK update.

**Use a separate folder.** Without it, the check can pass without compiling anything. To notice changed
settings, MSBuild compares a hash of the compiler inputs, and `Features` is not part of that hash:

| Step, same output folder | Result |
|---|---|
| build with `runtime-async=on` | succeeds, compiled |
| switch to `off` on the command line | **succeeds, not compiled** |
| the same command with `--no-incremental` | rejected with CS4007 |
| change the value inside the project file instead | rejected with CS4007 |

`--no-incremental` forces the compile too, but it works in your normal output folder. If the check passes, the next ordinary
build keeps the output that was made without the feature, for the same reason.

`dotnet run stale-build.cs` reproduces this table. [dotnet/msbuild#15882](https://github.com/dotnet/msbuild/issues/15882)
describes the same gap for `Optimize`. Until MSBuild adds `Features` to the hash, this inside the `Project` element of
`Directory.Build.targets` makes a change of `Features` trigger a compile:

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
application. The compiler tables are written by `matrix.cs`. The other results were run by hand with the commands shown next to them.

MIT licence.
