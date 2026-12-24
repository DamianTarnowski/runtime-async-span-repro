# The same code, compiled in different ways

Run by hand on 2026-12-23 and 2026-12-24 with SDK 11.0.101 and runtime 11.0.1 on Windows 11 (x64) and Ubuntu 24.04 (x64).

## What is left after the `await`

From `what-survives.cs`. Both systems give the same results.

| | Release, first call | Release, optimized from the start | Native AOT |
|---|---|---|---|
| span of 3 elements | length 0, points to nothing | length 3, points to nothing | length 3, points to nothing |
| own ref struct with a number and a span | number 0, span length 0, points to nothing | number 42, span length 3, points to nothing | number 42, span length 3, points to nothing |

```bash
dotnet run -c Release what-survives.cs
DOTNET_TieredCompilation=0 dotnet run -c Release what-survives.cs
dotnet publish what-survives.cs -o native
```

In PowerShell, set `$env:DOTNET_TieredCompilation=0` in a separate session, because it stays set for the commands that follow.

## The change during one run

From `changes-while-running.cs`. Each case is called again and again for three seconds. Both systems give the same results.

| Case | Expected | Debug | Release | Release, optimized from the start | Native AOT |
|---|---|---|---|---|---|
| foreach over an array as a span | 1,2,3 | 1 | 1, later NullReferenceException | NullReferenceException | NullReferenceException |
| text argument before an await | 5 | 0 | 0, later 5 | 5 | 5 |
| array argument before an await | 16 | 10 | 10, later NullReferenceException | NullReferenceException | NullReferenceException |
| control: foreach over an array | 1,2,3 | 1,2,3 | 1,2,3 | 1,2,3 | 1,2,3 |

In Release the change came between calls 75 and 104 on the Windows laptop, and between calls 237 and 946 on a busy Linux server. The
script waits a millisecond between calls. In a tight loop without that pause it took over a million calls. The JIT prepares the
optimized version in the background, so the number differs from run to run.

The text argument is right in optimized code only by accident, because the method reads nothing but the length.

With ReadyToRun (`-p:PublishAot=false -p:PublishReadyToRun=true`) these cases gave the same results as in Release. The change
came between calls 45 and 53 on Windows, and between calls 240 and 994 on Linux. Not every method behaves like this. In another small
program compiled with ReadyToRun, the first calls threw and later ones gave the right result.

```bash
dotnet run changes-while-running.cs
dotnet run -c Release changes-while-running.cs
DOTNET_TieredCompilation=0 dotnet run -c Release changes-while-running.cs
dotnet publish changes-while-running.cs -o native
```

## The cases from `cases/` in Native AOT

| Case | Expected | Release, first call | Native AOT |
|---|---|---|---|
| foreach over a span | 15 | 1 | NullReferenceException |
| same loop, nothing suspends | 15 | 15 | 15 |
| text argument before an await | 5 | 0 | 5, because only the length is read |
| index into a span | 15 | IndexOutOfRangeException | NullReferenceException |
| own ref struct | 42 | 0 | 42 |
| control: array | 15 | 15 | 15 |

```bash
dotnet publish cases -r win-x64 -p:PublishAot=true -o native      # or linux-x64
```

Native AOT needs the C++ build tools on Windows, or clang on Linux. With gcc, add `-p:CppCompilerAndLinker=gcc`.
