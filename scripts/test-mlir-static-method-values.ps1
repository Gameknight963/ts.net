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

    $source = 'tests/mlir-static-method-values.ts'
    $work = Join-Path $env:TEMP ("tsnet-static-method-values-" + [guid]::NewGuid().ToString('N'))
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
    foreach ($operation in @('tsnet.static_initialize', 'tsnet.static_read', 'tsnet.clr_delegate_call')) {
        if (-not $typed.Contains($operation)) { throw "Typed MLIR is missing $operation." }
    }
    'Static method callbacks match Node, and default mode emits the same typed MLIR.'
} finally {
    $tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    $fullWork = if ($work) { [IO.Path]::GetFullPath($work) } else { '' }
    if ($fullWork -and $fullWork.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -and
        $fullWork.Contains('tsnet-static-method-values-')) {
        Remove-Item -LiteralPath $fullWork -Recurse -Force -ErrorAction SilentlyContinue
    }
    Pop-Location
}
