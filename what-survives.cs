#:property Features=runtime-async=on
// What is left of a span and of an own ref struct after an await that suspends.
//   dotnet run what-survives.cs
//   dotnet publish what-survives.cs -o native      (Native AOT; needs a C compiler), then run native/what-survives
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

await Show([1, 2, 3]);

static async Task Show(int[] data)
{
    ReadOnlySpan<int> span = data;
    var own = new Own { Number = 42, Span = data };
    await Task.Yield();
    Console.WriteLine($"span: length {span.Length}, {Target(span)}");
    Console.WriteLine($"own ref struct: number {own.Number}, span length {own.Span.Length}, {Target(own.Span)}");
}

static string Target(ReadOnlySpan<int> span) =>
    Unsafe.IsNullRef(ref MemoryMarshal.GetReference(span)) ? "points to nothing" : "points to something";

ref struct Own
{
    public int Number;
    public ReadOnlySpan<int> Span;
}
