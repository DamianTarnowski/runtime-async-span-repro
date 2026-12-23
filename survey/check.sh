#!/usr/bin/env bash
# Compares the scanner with the compiler. Both must name exactly the methods called Bad*.
set -euo pipefail
cd "$(dirname "$0")"
export DOTNET_CLI_UI_LANGUAGE=en
work=$(mktemp -d); trap 'rm -rf "$work"' EXIT
names() { while IFS=: read -r file line; do sed -n "${line}p" "$file" | grep -oE '(Bad|Ok)[0-9]+_[A-Za-z]+' || echo "no pattern at $file:$line"; done | sort -u; }

compile() {
  dotnet build "$1" --nologo -v q -nodeReuse:false -p:UseSharedCompilation=false --artifacts-path "$work/$2" > "$work/$2.log" 2>&1 || true
  tr '\\' '/' < "$work/$2.log" | grep -oE '[A-Za-z]+\.cs\([0-9]+,[0-9]+\): error CS[0-9]+' | sort -u > "$work/$2.errors"
}
compile check patterns &
compile check/lambda lambda &
wait

# Any other error would hide some of the reports this comparison needs.
if cat "$work"/*.errors | grep -v CS4007; then echo "the patterns have other errors"; exit 1; fi
sed -E 's/\(([0-9]+),.*/:\1/; s#^#check/#' "$work/patterns.errors" | names > "$work/compiler.part"
sed -E 's/\(([0-9]+),.*/:\1/; s#^#check/lambda/#' "$work/lambda.errors" | names >> "$work/compiler.part"
sort -u "$work/compiler.part" > "$work/compiler"
dotnet run -c Release -- --check check | tr '\\' '/' | sed -nE 's/.*Path = ([^,]+), Line = ([0-9]+).*/\1:\2/p' | names > "$work/scanner"
grep -ohE 'Bad[0-9]+_[A-Za-z]+' check/*.cs check/lambda/*.cs | sort -u > "$work/expected"
diff "$work/expected" "$work/compiler"
diff "$work/expected" "$work/scanner"
echo "compiler and scanner agree on $(wc -l < "$work/expected") bad and $(grep -ohE 'Ok[0-9]+_' check/*.cs check/lambda/*.cs | sort -u | wc -l) good patterns"

# Not findings: a type written by a source generator, which the scanner can only guess, and an async void method,
# which the compiler rejects with the feature on too.
mkdir "$work/unresolved"
cat > "$work/unresolved/Generated.cs" <<'EOF2'
readonly ref struct Result { public Result() { } }
static class Extensions { public static Result Build(this string text) => new(); }
class C
{
    async Task M(int kind)
    {
        using var schedule = Generated.Create().Build();
        using var other = kind switch { 1 => Generated.Create().Build(), _ => Generated.Create().Add().Build() };
        await Task.Yield();
        schedule.Run();
        other.Run();
    }

    async void Handler(int[] data)
    {
        ReadOnlySpan<int> values = data;
        await Task.Yield();
        Console.WriteLine(values.Length);
    }
}
EOF2
dotnet run -c Release -- --check "$work/unresolved" | grep -x '2 async bodies, 0 candidates'
