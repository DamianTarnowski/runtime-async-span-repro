# Results on Microsoft Windows 10.0.26300 (X64)

Written by `dotnet run matrix.cs` on 2026-12-23. SDK 11.0.101, runtime 11.0.1.

| Compiler | runtime-async | Configuration | Build | foreach over a span (15) | same loop, nothing suspends (15) | text argument before an await (5) | index into a span (15) | own ref struct (42) | control: array (15) |
|---|---|---|---|---|---|---|---|---|---|
| in SDK 11.0.101 | on | Debug | **succeeds** | 1 | 15 | 0 | IndexOutOfRangeException | 0 | 15 |
| in SDK 11.0.101 | on | Release | **succeeds** | 1 | 15 | 0 | IndexOutOfRangeException | 0 | 15 |
| in SDK 11.0.101 | off | Debug | rejected: 6× CS4007 | – | – | – | – | – | – |
| in SDK 11.0.101 | off | Release | rejected: 6× CS4007 | – | – | – | – | – | – |
| 5.12.0 | on | Release | **succeeds** | 1 | 15 | 0 | IndexOutOfRangeException | 0 | 15 |
| 5.12.0 | off | Release | rejected: 6× CS4007 | – | – | – | – | – | – |
| 5.13.0 | on | Release | **succeeds** | 1 | 15 | 0 | IndexOutOfRangeException | 0 | 15 |
| 5.13.0 | off | Release | rejected: 6× CS4007 | – | – | – | – | – | – |
| 5.16.0-1.26622.106 (daily, has the fix) | on | Release | rejected: 6× CS4007 | – | – | – | – | – | – |
| 5.16.0-1.26622.106 (daily, has the fix) | off | Release | rejected: 6× CS4007 | – | – | – | – | – | – |
