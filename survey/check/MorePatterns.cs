ref struct Guard : IDisposable
{
    public int Value;
    public void Dispose() { }
}

struct Box { public int Value; }

ref struct Holder
{
    public ReadOnlySpan<char> Text;
    public int Value;
}

static class MorePatterns
{
    static Task<int> Next() => Task.FromResult(1);
    static Task<bool> Check() => Task.FromResult(true);
    static int Use(ReadOnlySpan<char> text, int n = 0) => text.Length + n;
    static int Many(params ReadOnlySpan<int> items) => items.Length;
    static void Get(out Span<int> span) => span = default;

    public static async Task Bad12_SelfAssign(string s) { var t = s.AsSpan(); await Next(); t = t[1..]; Use(t); }
    public static async Task Bad13_MaybeOverwritten(string s, bool b) { var t = s.AsSpan(); await Next(); if (b) t = "x"; Use(t); }
    public static async Task Bad14_AwaitUsingBlock(string s) { var t = s.AsSpan(); { await using var m = new MemoryStream(); } Use(t); }
    public static async Task Bad15_AwaitUsingInForeach(string s) { foreach (var c in s.AsSpan()) { await using var m = new MemoryStream(); } }
    public static async Task Bad16_UsingVar() { using var g = new Guard(); await Next(); }
    public static async Task Bad17_UsingStatement() { using (new Guard()) { await Next(); } }
    public static async Task Bad18_ForSlices(string s) { for (var t = s.AsSpan(); !t.IsEmpty; t = t[1..]) { await Next(); } }
    public static async Task Bad19_AwaitInCondition(string s) { var t = s.AsSpan(); if (await Check()) { } else { Use(t); } }
    public static async Task Bad20_AwaitInConditional(string s) { var t = s.AsSpan(); _ = await Check() ? t.Length : 0; }
    public static async Task Bad21_AwaitInSwitch(string s) { var t = s.AsSpan(); switch (await Next()) { case 1: Use(t); break; } }
    public static async Task Bad22_ReturnThenFinally(string s) { var t = s.AsSpan(); try { await Next(); return; } finally { Use(t); } }
    public static async Task Bad23_BreakThenUse(string s, bool b) { var t = s.AsSpan(); while (b) { if (s.Length > 1) { await Next(); break; } } Use(t); }
    public static async Task Bad24_IndexArgument(string s) { _ = s.AsSpan()[await Next()]; }
    public static async Task Bad25_StoreIntoElement(int[] d) { d.AsSpan()[0] = await Next(); }
    public static async Task Ok14_StoreIntoField() { var g = new Guard(); g.Value = await Next(); }
    public static async Task Ok15_ObjectInitializer() { var g = new Guard { Value = await Next() }; }
    public static async Task Bad26_ImplicitFromArray(char[] a) { Use(a, await Next()); }
    public static async Task Bad27_ImplicitFromString(string s) { Use(s, await Next()); }
    public static async Task Bad28_Constant() { Use("abc", await Next()); }
    public static async Task Bad29_Default() { Use(default, await Next()); }
    public static async Task Ok16_ParamsSpan() { Many(1, await Next(), 3); }
    public static async Task Bad30_CollectionArgument() { Use(['a', 'b'], await Next()); }
    public static async Task Bad31_CatchUses(string s) { var t = s.AsSpan(); try { await Next(); } catch { Use(t); } }
    public static async Task Bad32_OutThenAwait() { Get(out var t); await Next(); _ = t.Length; }
    public static async Task Ok17_OutOverwrites() { Get(out var t); _ = t.Length; await Next(); Get(out t); _ = t.Length; }
    public static async Task Ok18_AwaitForeachBodyOnly(IAsyncEnumerable<int> e, string s) { await foreach (var x in e) { var t = s.AsSpan(); Use(t); } }
    public static async Task Ok19_LocalFunction(string s) { async Task F() { var t = s.AsSpan(); Use(t); await Next(); } await F(); }
    public static async Task Ok20_AssignedInBothArms(string s, bool b) { ReadOnlySpan<char> t; await Next(); if (b) t = s; else t = "x"; Use(t); }
    public static async Task Ok21_UsingScopeEndsBefore() { using (var g = new Guard()) { _ = g.Value; } await Next(); }
    public static async Task Bad33_ForeachCastCollection() { foreach (var x in (ReadOnlySpan<int>)[1, 2]) { await Next(); } }
    public static async Task Ok22_ArrayAfterAwait(char[] a) { Use(a); await Next(); Use(a); }
    public static async Task Ok23_AwaitAfterLoop(string s) { foreach (var c in s.AsSpan()) { Use(s); } await Next(); Use(s); }
    public static async Task Ok24_LoopBreaksAfterAwait(string s) { foreach (var c in s.AsSpan()) { await Next(); break; } }
    public static async Task Bad34_BinaryOperator(string s) { _ = s.AsSpan() == (await Next()).ToString().AsSpan(); }
    public static async Task Bad35_StoreIntoLocalSpan(int[] d) { var t = d.AsSpan(); t[0] = await Next(); }
    public static async Task Bad36_IndexLocalSpan(string s) { var t = s.AsSpan(); _ = t[await Next()]; }
    public static async Task Bad37_LocalArgument(string s) { var t = s.AsSpan(); Use(t, await Next()); }
    public static async Task Ok25_FieldPlusAwait() { var g = new Guard(); _ = g.Value + await Next(); }
    public static async Task Bad38_SliceArgument(string s) { var t = s.AsSpan(); Use(t.Slice(1), await Next()); }
    public static async Task Bad39_TernaryAwait(string s, bool b) { var t = s.AsSpan(); Use(t, b ? await Next() : 0); }
    public static async Task Ok26_LambdaInTry(string s) { try { Func<Task> f = async () => { try { await Next(); } finally { Use(s); } }; await f(); } finally { Use(s); } }
    public static async Task Bad40_LocalAwaitedInArgumentThenUsed(string s) { var t = s.AsSpan(); Use(s, await Next()); Use(t); }
    static bool TryGet(out Span<int> span) { span = default; return true; }
    static (int, int) Two() => (1, 2);

    public static async Task Ok27_OutVarInLoop(bool b) { while (b) { await Next(); if (TryGet(out var t)) _ = t.Length; } }
    public static async Task Bad41_OutVarThenAwaitThenUse(bool b) { while (b) { if (TryGet(out var t)) { await Next(); _ = t.Length; } } }
    public static async Task Ok28_SpreadIntoImmutableArray() { System.Collections.Immutable.ImmutableArray<int> a = [.. new int[await Next()]]; _ = a; }
    public static async Task Ok29_UsingBeforeAwaitInLoop(string s, bool b) { while (b) { ReadOnlySpan<char> t; if (s.Length > 1) { using var m = new MemoryStream(); if (m.Length > 0) throw new Exception(); t = s; } else t = "x"; Use(t); await Next(); } }
    public static async Task Ok30_ReturnThroughFinally(string s, bool b) { ReadOnlySpan<char> t = s; try { if (b) { await Next(); return; } } finally { Use(s); } Use(t); }
    public static async Task Bad42_AwaitInFinallyThenUse(string s) { var t = s.AsSpan(); try { Use(s); } finally { await Next(); } Use(t); }
    public static async Task Ok31_AwaitInFinallyUseBefore(string s) { var t = s.AsSpan(); try { Use(t); } finally { await Next(); } }
    public static async Task Bad43_InterpolatedArgument(string s) { Use($"a{s}", await Next()); }
    public static async Task Bad44_LoopCondition(string s, int n) { var t = s.AsSpan(); while (n < t.Length) { n += await Next(); } }
    public static async Task Ok32_AwaitInCatch(string s) { var t = s.AsSpan(); try { Use(t); } catch { await Next(); } }
    public static async Task Bad45_AwaitInCatchThenUse(string s) { var t = s.AsSpan(); try { Use(s); } catch { await Next(); } Use(t); }
    public static async Task Ok33_SwitchPattern(string s, object o) { var t = s.AsSpan(); switch (o) { case int n when n > 1: await Next(); break; case string: Use(t); break; } }
    public static async Task Bad46_ForeachOverSpanOfTasks(Task[] d) { foreach (var x in d.AsSpan()) { await x; } }
    public static async Task Ok34_WhenAllSpan(Task a, Task b) { await Task.WhenAll(a, b); await Task.WhenAll([a, b]); }
    public static async Task Ok35_ConfigureAwaitInside(string s) { var t = s.AsSpan(); var n = t.Length; await Next().ConfigureAwait(false); _ = n; }
    public static async Task Ok36_NestedCallBeforeAwait(string s) { _ = Use(s.AsSpan()) + await Next(); }
    public static async Task Ok37_DiscardOut() { TryGet(out _); await Next(); }
    public static async Task Bad47_ConcatSpans(string s) { _ = string.Concat(s.AsSpan(), (await Next()).ToString()); }
    static readonly Lock Gate = new();

    public static async Task Ok38_LockThenAwait() { lock (Gate) { _ = 1; } await Next(); }
    public static async Task Ok39_LockInLoop(bool b) { while (b) { await Next(); lock (Gate) { if (b) continue; } await Next(); } }
    public static async Task Ok40_LockWithReturn(bool b) { await Next(); lock (Gate) { if (b) return; } await Next(); lock (Gate) { _ = 1; } }
    public static async Task Ok41_LockInTryCatch(bool b) { try { await Next(); lock (Gate) { _ = 1; } } catch { lock (Gate) { _ = 2; } throw; } await Next(); }
    public static async Task Ok42_LockInFinally(bool b) { try { await Next(); } finally { lock (Gate) { _ = 1; } } await Next(); }
    public static async Task Ok43_ScopeThenAwaitInTry(bool b) { try { using (Gate.EnterScope()) { _ = 1; } await Next(); } finally { _ = 2; } }
    public static async Task Bad48_EnterScopeAcross() { using (Gate.EnterScope()) { await Next(); } }
    public static async Task Bad49_ReadThenOverwriteInFinally(string s) { var t = s.AsSpan(); try { await Next(); } finally { Use(t); t = default; } }
    public static async Task Ok44_OverwriteThenReadInFinally(string s) { var t = s.AsSpan(); Use(t); try { await Next(); } finally { t = s; Use(t); } }
    public static async Task Bad50_FieldOfElement(Box[] d) { var t = d.AsSpan(); t[0].Value = await Next(); }
    public static async Task Ok45_PropertyOfObjectInSpan(MemoryStream[] d) { var t = d.AsSpan(); t[0].Position = await Next(); }
    public static async Task Bad51_UsingWithInitializer() { using (new Guard { Value = 1 }) { await Next(); } }
    public static async Task Bad52_InitializerWithSpan(string s) { var h = new Holder { Text = s, Value = await Next() }; Use(h.Text); }
    public static async Task Bad53_AllowsRefStruct<T>() where T : IDisposable, new(), allows ref struct { using var g = new T(); await Next(); }
    public static async Task Ok46_AssignedInFinally(string s) { ReadOnlySpan<char> t; try { await Next(); } finally { t = s; } Use(t); }
    public static async Task Ok47_ListPatternAfterAwait(int[] d) { await Next(); if (d.AsSpan() is [1, 2] t) { _ = t.Length; } }
    public static async Task Bad54_ReadInOuterFinally(string s) { var t = s.AsSpan(); try { try { await Next(); } finally { Use(s); } } finally { Use(t); } }
    public static async Task Bad56_ReplacedInInnerFinally(string s) { var t = s.AsSpan(); Use(t); try { try { await Next(); } finally { t = s; } } finally { Use(t); } }
    public static async Task Bad55_MaybeReplacedInFinally(string s, bool b) { var t = s.AsSpan(); try { await Next(); } finally { if (b) t = s; } Use(t); }
}
