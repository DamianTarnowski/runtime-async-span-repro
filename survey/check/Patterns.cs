static class Patterns
{
    static Task<int> Next() => Task.FromResult(1);
    static int Use(ReadOnlySpan<char> text, int n = 0) => text.Length + n;

    public static async Task Bad01_EnumerateLines(string s) { foreach (var line in s.AsSpan().EnumerateLines()) await Next(); }
    public static async Task Bad02_ForeachAsSpan(byte[] b) { foreach (ref readonly byte x in b.AsSpan()) { await Next(); } }
    public static async Task Bad03_LocalAfter(string s) { var t = s.AsSpan(1); await Next(); Use(t); }
    public static async Task Bad04_LoopCarried(string s) { ReadOnlySpan<char> t = s; while (s.Length > 0) { Use(t); await Next(); } }
    public static async Task Bad05_Argument(string s) { Use(s.AsSpan(), await Next()); }
    public static async Task Bad06_AwaitInIfThenUse(string s, bool b) { var t = s.AsSpan(); if (b) { await Next(); } Use(t); }
    public static async Task Bad07_AwaitForeach(IAsyncEnumerable<int> e, string s) { var t = s.AsSpan(); await foreach (var x in e) { } Use(t); }
    public static async Task Bad08_Split(string s) { foreach (var r in s.AsSpan().Split(',')) { await Next(); } }
    public static async Task Bad10_ReceiverThenArgument(string s) { _ = s.AsSpan().Slice(await Next()).Length; }
    public static async Task Bad11_ExtensionReceiver(string s) { _ = s.AsSpan().SequenceEqual((await Next()).ToString()); }

    public static async Task Ok01_UsedBefore(string s) { var t = s.AsSpan(); Use(t); await Next(); }
    public static async Task Ok02_Reassigned(string s) { var t = s.AsSpan(); Use(t); await Next(); t = s; Use(t); }
    public static async Task Ok03_OtherBranch(string s, bool b) { var t = s.AsSpan(); if (b) { await Next(); } else { Use(t); } }
    public static async Task Ok04_AwaitThenReturn(string s, bool b) { var t = s.AsSpan(); if (b) { await Next(); return; } Use(t); }
    public static async Task Ok05_FreshEachTurn(string s) { while (s.Length > 0) { var t = s.AsSpan(); Use(t); await Next(); } }
    public static async Task Ok06_ForeachNoAwait(string s) { foreach (var c in s.AsSpan()) { Use(s); } await Next(); }
    public static async Task Ok07_NestedLambda(string s) { foreach (var c in s.AsSpan()) { Func<Task> f = async () => await Next(); _ = f; } await Next(); }
    public static async Task Ok08_AwaitFirst(string s) { Use(await Next() > 0 ? s : ""); Use(s.AsSpan(), 1); }
    public static async Task Ok09_Block(string s) { { var t = s.AsSpan(); Use(t); } await Next(); { var t = s.AsSpan(); Use(t); } }
    public static async Task Ok10_Using(string s) { await using var m = new MemoryStream(); var t = s.AsSpan(); Use(t); }
    public static async Task Ok11_SwitchArms(string s, int n) { var t = s.AsSpan(); switch (n) { case 1: await Next(); break; default: Use(t); break; } }
    public static async Task Ok12_ReassignedInLoop(string s) { ReadOnlySpan<char> t; while (s.Length > 0) { t = s; Use(t); await Next(); } }
}
