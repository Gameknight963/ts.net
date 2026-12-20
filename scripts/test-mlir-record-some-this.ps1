param(
    [switch]$SkipBuild,
    [string]$CompilerPath
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$work = $null
Push-Location $root
try {
    if (-not $CompilerPath) { $CompilerPath = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll' }
    if (-not $SkipBuild) {
        dotnet build compiler -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed.' }
    }

    $source = 'tests/mlir-record-some-this.ts'
    $work = Join-Path $env:TEMP ("tsnet-record-some-this-" + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($work) | Out-Null
    Copy-Item (Join-Path $root 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll') $work
    $runtime = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    $expected = (& node $source) -join "`n"
    if ($LASTEXITCODE) { throw 'Node execution failed.' }

    foreach ($mode in @('typed', 'default')) {
        $args = @('--backend', 'mlir', '--emit-mlir', (Join-Path $work "$mode.mlir"))
        if ($mode -eq 'typed') { $args += '--no-dynamic' }
        $assembly = Join-Path $work "$mode.dll"
        $args += @($source, $assembly)
        & dotnet $CompilerPath @args
        if ($LASTEXITCODE) { throw "$mode compilation failed." }
        $actual = (& dotnet exec --runtimeconfig $runtime $assembly) -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) {
            throw "$mode output differs from Node.`nActual:`n$actual`nNode:`n$expected"
        }
    }

    $typed = [IO.File]::ReadAllText((Join-Path $work 'typed.mlir'))
    $default = [IO.File]::ReadAllText((Join-Path $work 'default.mlir'))
    if ($typed -cne $default) { throw 'Default and --no-dynamic emitted different MLIR.' }
    $match = [regex]::Match($typed, '(?s)func\.func private @Rules_hasLarge[^\{]*\{.*?\n  \}')
    if (-not $match.Success) { throw 'Typed MLIR is missing Rules.hasLarge.' }
    if ($match.Value.Contains('tsnet.clr_delegate_call') -or $match.Value.Contains('tsnet.frame_')) {
        throw 'Rules.hasLarge retained a delegate call or runtime lexical frame.'
    }
    foreach ($operation in @('tsnet.clr_list_read', 'tsnet.clr_record_read')) {
        if (-not $match.Value.Contains($operation)) { throw "Rules.hasLarge is missing $operation." }
    }
    'Record .some predicates reading scalar class fields match Node and lower without a delegate or lexical frame.'
} finally {
    $tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    $fullWork = if ($work) { [IO.Path]::GetFullPath($work) } else { '' }
    if ($fullWork -and $fullWork.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -and
        $fullWork.Contains('tsnet-record-some-this-')) {
        Remove-Item -LiteralPath $fullWork -Recurse -Force -ErrorAction SilentlyContinue
    }
    Pop-Location
}
