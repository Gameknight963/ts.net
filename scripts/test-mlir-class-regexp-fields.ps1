param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
$directory = $null
try {
    if (-not $SkipBuild) {
        dotnet build compiler -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
        dotnet build runtime -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Runtime build failed' }
    }

    $directory = Join-Path $env:TEMP ('tsnet-class-regexp-fields-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = 'tests/mlir-class-regexp-fields.ts'
    $nodeDirectory = Join-Path $directory 'node'
    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'TypeScript compilation failed' }
    $expected = (& node (Join-Path $nodeDirectory 'mlir-class-regexp-fields.js')) -join "`n"
    if ($LASTEXITCODE) { throw 'Node execution failed' }

    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir', '--emit-mlir', (Join-Path $directory "$mode.mlir"))
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @($source, (Join-Path $directory "$mode.dll"))
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if ($LASTEXITCODE) { throw "$mode compilation failed" }
    }

    $typedMlir = [IO.File]::ReadAllText((Join-Path $directory 'typed.mlir'))
    if ($typedMlir -cne [IO.File]::ReadAllText((Join-Path $directory 'default.mlir'))) {
        throw 'Typed and default modes emitted different MLIR'
    }
    if ($typedMlir -notmatch 'func\.call @__tsnet_regexp_test' -or
        $typedMlir -match 'func\.call @__tsnet_resolve_this|tsnet\.make_function|func\.call @__tsnet_get_property') {
        throw 'Expected direct typed RegExp tests on class fields'
    }

    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    [IO.File]::WriteAllText((Join-Path $directory 'typed.runtimeconfig.json'),
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    $actual = (& dotnet (Join-Path $directory 'typed.dll')) -join "`n"
    if ($LASTEXITCODE -or $actual -cne $expected) {
        throw "Output differs from Node`nNode:`n$expected`nts.net:`n$actual"
    }
    $actual
} finally {
    if ($directory) {
        $resolved = [IO.Path]::GetFullPath($directory)
        $tempParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
        if ($resolved.StartsWith($tempParent, [StringComparison]::OrdinalIgnoreCase)) {
            Remove-Item -LiteralPath $resolved -Recurse -Force
        }
    }
    Pop-Location
}
