param([Parameter(Mandatory)][string]$Framework)

$ErrorActionPreference = 'Stop'
$source = 'tests/dotnet-tuples'
$root = 'artifacts/dotnet-exports/tuples'
$compiler = 'compiler/bin/Release/net10.0/tsnetc.dll'
$runtime = 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
$roslyn = dotnet msbuild tests/dotnet-exports/Consumer.csproj -nologo -getProperty:RoslynTargetsPath
$reference = "$Framework/System.Runtime.dll"
foreach ($mode in 'default', 'typed', 'debug') {
    $output = "$root/$mode"
    [IO.Directory]::CreateDirectory($output) | Out-Null
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $output -Force
    $options = @()
    if ($mode -eq 'typed') { $options += '--no-dynamic' }
    if ($mode -eq 'debug') { $options += '--debug', '--no-optimize' }
    dotnet $compiler @options -r $reference --emit-mlir "$output/Pairs.mlir" "$source/pairs.ts" "$output/Pairs.dll"
    if ($LASTEXITCODE) { throw "Tuple export failed in $mode" }
    dotnet "$roslyn/bincore/csc.dll" -nologo -optimize+ -target:library "-r:$reference" "-r:$output/Pairs.dll" "-out:$output/Bridge.dll" "$source/Bridge.cs"
    if ($LASTEXITCODE) { throw "C# could not consume tuple names in $mode" }
    dotnet $compiler @options -r $reference -r "$output/Pairs.dll" -r "$output/Bridge.dll" --emit-reference-types "$output/refs.d.ts" --emit-mlir "$output/Use.mlir" "$source/imports.ts" "$output/Use.dll"
    if ($LASTEXITCODE) { throw "Tuple import failed in $mode" }
    $actual = (& dotnet exec --runtimeconfig $runtime "$output/Use.dll") -join '|'
    if ($LASTEXITCODE -or $actual -cne '41 42 answer 41|3 three|3 4 three 7 5 nine') { throw "Incorrect tuples in ${mode}: $actual" }
}
foreach ($name in 'Pairs.mlir','Use.mlir','refs.d.ts') {
    if ((Get-FileHash "$root/default/$name").Hash -ne (Get-FileHash "$root/typed/$name").Hash) {
        throw "Default and --no-dynamic tuple output differ for $name"
    }
}
$types = Get-Content "$root/default/refs.d.ts" -Raw
foreach ($labels in '["a", "b", "c", "d", "e", "f", "g", "h", "last", "id", "name"]', '[null, "text"]', '["amount", "caption"]', '["index", "text"]', '["balance", "note"]', '["start", "text"]', '["number", "description"]', '["id", "data", "code", null]') {
    if (!$types.Contains($labels)) { throw "Missing tuple labels $labels" }
}
tsc.cmd --noEmit --strict --target es2022 --module commonjs frontend/dotnet.d.ts "$root/default/refs.d.ts" "$source/imports.ts"
if ($LASTEXITCODE) { throw 'Invalid tuple declarations' }
