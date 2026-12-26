param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        foreach ($project in 'compiler', 'runtime') {
            dotnet build $project -c Release --nologo -v quiet
            if ($LASTEXITCODE) { throw "Build failed for $project" }
        }
    }
    $compiler = 'compiler/bin/Release/net10.0/tsnetc.dll'
    $config = 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    $output = Join-Path $root 'artifacts/jsx'
    [IO.Directory]::CreateDirectory($output) | Out-Null
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $output -Force
    $tsc = if (Get-Command tsc.cmd -ErrorAction SilentlyContinue) { 'tsc.cmd' } else { 'tsc' }

    foreach ($project in 'examples/jsx', 'tests/jsx') {
        & $tsc --project $project --outDir "$output/node" --noEmitOnError
        if ($LASTEXITCODE) { throw "TypeScript failed to compile $project" }
        foreach ($source in Get-ChildItem -LiteralPath $project -Filter '*.tsx') {
            $name = $source.BaseName
            $expected = (& node "$output/node/$name.js") -join "`n"
            if ($LASTEXITCODE) { throw "Node failed for $name" }
            $modes = @('default', 'il')
            if ($name -eq 'typed') { $modes += 'typed' }
            foreach ($mode in $modes) {
                $options = @('--project', $project)
                $target = "$output/$name-$mode"
                if ($mode -eq 'il') { $options += @('--backend', 'il') }
                else { $options += @('--emit-mlir', "$target.mlir") }
                if ($mode -eq 'typed') { $options += '--no-dynamic' }
                dotnet $compiler @options $source.FullName "$target.dll"
                if ($LASTEXITCODE) { throw "JSX compilation failed for $name ($mode)" }
                $actual = (& dotnet exec --runtimeconfig $config "$target.dll") -join "`n"
                if ($LASTEXITCODE -or $actual -cne $expected) {
                    throw "JSX mismatch for $name ($mode)`nNode: $expected`nts.net: $actual"
                }
            }
            Write-Host "$name matches Node ($($modes -join ', '))"
        }
    }
    $typed = [IO.File]::ReadAllText("$output/typed-typed.mlir")
    if ($typed -cne [IO.File]::ReadAllText("$output/typed-default.mlir") -or
        $typed -notmatch 'func.call @heading_f\d+\(' -or $typed -notmatch 'tsnet.clr_record_read') {
        throw 'Both modes must call the imported factory directly with typed attributes.'
    }
} finally {
    Pop-Location
}
