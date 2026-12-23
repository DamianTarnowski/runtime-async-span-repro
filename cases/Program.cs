int[] data = [1, 2, 3, 4, 5];

await Run("foreach over a span", 15, () => Illegal.ForeachOverSpan(data));
await Run("index into a span", 15, Illegal.IndexIntoSpan);
await Run("own ref struct", 42, Illegal.OwnRefStruct);
await Run("control: foreach over an array", 15, () => Legal.ForeachOverArray(data));

static async Task Run(string name, int expected, Func<Task<int>> body)
{
    string actual;
    try
    {
        actual = (await body()).ToString();
    }
    catch (Exception e)
    {
        actual = e.GetType().Name;
    }

    Console.WriteLine($"{name}|{expected}|{actual}");
}

/// <summary>
/// Each method keeps a span or another ref struct alive across an await. The C# compiler must reject that
/// with CS4007. With runtime-async=on, affected compilers accept it.
/// </summary>
static class Illegal
{
    public static async Task<int> ForeachOverSpan(int[] data)
    {
        int sum = 0;
        foreach (int x in new ReadOnlySpan<int>(data))
        {
            await Task.Yield();
            sum += x;
        }

        return sum;
    }

    public static async Task<int> IndexIntoSpan()
    {
        Span<int> span = stackalloc int[] { 1, 2, 3, 4, 5 };
        int sum = 0;
        for (int i = 0; i < span.Length; i++)
        {
            await Task.Yield();
            sum += span[i];
        }

        return sum;
    }

    public static async Task<int> OwnRefStruct()
    {
        var holder = new Holder { Value = 42 };
        await Task.Yield();
        return holder.Value;
    }
}

/// <summary>The same loop over an array. It must give the right answer with every compiler and setting.</summary>
static class Legal
{
    public static async Task<int> ForeachOverArray(int[] data)
    {
        int sum = 0;
        foreach (int x in data)
        {
            await Task.Yield();
            sum += x;
        }

        return sum;
    }
}

ref struct Holder
{
    public int Value;
}
