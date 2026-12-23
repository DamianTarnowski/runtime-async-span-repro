// On its own, because the compiler does not get to lambda bodies while the project has other CS4007 errors.
static class PatternsInLambda
{
    static Task<int> Next() => Task.FromResult(1);
    static int Use(ReadOnlySpan<char> text) => text.Length;

    public static async Task Bad09_Lambda(string s) { Func<Task> f = async () => { var t = s.AsSpan(); await Next(); Use(t); }; await f(); }
    public static async Task Ok13_Lambda(string s) { Func<Task> f = async () => { var t = s.AsSpan(); Use(t); await Next(); }; await f(); }
}
