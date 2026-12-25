# Reading the results

[Overview](../README.md) · [Polski](../README.pl.md) · [Windows table](../results/windows.md) · [Ubuntu table](../results/linux.md)

The two tables are a snapshot of **23 December 2026**, using SDK 11.0.101 and runtime 11.0.1 on x64. All ten data rows match between Windows and Ubuntu, including the control values. On both systems six configurations stopped with the expected diagnostic CS4007. The four that compiled produced some unexpected values.

![Windows and Ubuntu x64. Rows 1, 2, 5 and 7 compiled. The other six were rejected with CS4007.](builds.svg)

## Three distinctions worth keeping

1. **A row is a configuration.** It records a compiler, feature setting and build configuration. The ten rows have different inputs. Counting them does not give a failure rate for real applications.
2. **The build and the run are separate observations.** A rejected build has no result to report. A dash in those columns means the case did not run. A recorded zero is a value.
3. **A checked-in table has a date.** The daily compiler and the compiler bundled with the SDK are different builds. The observations do not establish which later SDKs contain a fix or what happens on other architectures.

## Reading the columns

Start with the three configuration columns and the build outcome. For rows that ran, the numbers in parentheses in the column headings give the expected values. The array control returned the stated value in every row that ran on both machines.

## Source material

The compilation notes record separate observations outside the ten-row count. This guide summarizes the existing reports and adds no new measurements.

- [Windows results](../results/windows.md)
- [Ubuntu results](../results/linux.md)
- [Separate compilation notes](../results/compiled-code.md)
