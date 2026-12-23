#:property Features=runtime-async=on
// The same method can give a different wrong result later in the same run. Each case is called again and again for three
// seconds, and a line shows every call at which the result changed.
//   dotnet run changes-while-running.cs                    Debug: the code is never optimized
//   dotnet run -c Release changes-while-running.cs         compiled quickly first, optimized by the JIT after some calls
//   dotnet publish changes-while-running.cs -o native      Native AOT: optimized from the start; then run native/changes-while-running
// With DOTNET_TieredCompilation=0 in the environment, the Release run is optimized from the first call too.
using System.Diagnostics;

await Show("foreach over an array as a span", "1,2,3", () => LoopOverArray([1, 2, 3]));
await Show("text argument before an await", "5", TextArgument);
await Show("array argument before an await", "16", () => Argument([1, 2, 3]));
await Show("control: foreach over an array", "1,2,3", () => Control([1, 2, 3]));

static async Task Show(string name, string expected, Func<Task<string>> body)
{
    Console.WriteLine($"{name}, expected {expected}");
    string last = "";
    var time = Stopwatch.StartNew();
    for (int call = 1; time.Elapsed < TimeSpan.FromSeconds(3); call++)
    {
        string now;
        try
        {
            now = await body();
        }
        catch (Exception e)
        {
            now = e.GetType().Name;
        }

        if (now != last)
            Console.WriteLine($"  from call {call}: {now}");
        last = now;
        await Task.Delay(1);
    }
}

static async Task<string> LoopOverArray(int[] data)
{
    var seen = new List<int>();
    foreach (int x in new ReadOnlySpan<int>(data))
    {
        seen.Add(x);
        await Task.Yield();
    }

    return string.Join(",", seen);
}

// Only the length of the text is read.
static async Task<string> TextArgument()
{
    return Length("hello", await One());

    static string Length(ReadOnlySpan<char> text, int times) => (text.Length * times).ToString();

    static async Task<int> One()
    {
        await Task.Yield();
        return 1;
    }
}

// 1 + 2 + 3 + 10. The first argument becomes a span before the second one is awaited.
static async Task<string> Argument(int[] data)
{
    return Sum(data, await Ten());

    static string Sum(ReadOnlySpan<int> numbers, int sum)
    {
        foreach (int x in numbers)
            sum += x;
        return sum.ToString();
    }

    static async Task<int> Ten()
    {
        await Task.Yield();
        return 10;
    }
}

static async Task<string> Control(int[] data)
{
    var seen = new List<int>();
    foreach (int x in data)
    {
        seen.Add(x);
        await Task.Yield();
    }

    return string.Join(",", seen);
}
