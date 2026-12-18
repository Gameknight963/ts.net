param([switch]$SkipBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
$directory = $null
try {
    if (-not $SkipBuild) {
        dotnet build compiler -c Release --no-restore --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed.' }
        dotnet build runtime -c Release --no-restore --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Runtime build failed.' }
    }

    $directory = Join-Path $env:TEMP ('tsnet-regexp-record-rule-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = 'tests/mlir-typed-regexp-record-rule.ts'
    $expected = @(& node --experimental-strip-types $source)
    if ($LASTEXITCODE) { throw 'Node execution failed.' }

    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir', '--emit-mlir', (Join-Path $directory "$mode.mlir"))
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @($source, (Join-Path $directory "$mode.dll"))
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if ($LASTEXITCODE) { throw "$mode compilation failed." }
    }

    $typedMlir = [IO.File]::ReadAllText((Join-Path $directory 'typed.mlir'))
    if ($typedMlir -cne [IO.File]::ReadAllText((Join-Path $directory 'default.mlir'))) {
        throw 'Typed and default modes emitted different MLIR.'
    }
    if ($typedMlir -notmatch 'func\.call @exec_f\d+\(\)' -or $typedMlir -match 'tsnet\.get_property') {
        throw 'Expected a direct call to the asserted record method without dynamic property lookup.'
    }

    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    [IO.File]::WriteAllText((Join-Path $directory 'typed.runtimeconfig.json'),
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    $runtimeConfig = Join-Path $directory 'typed.runtimeconfig.json'
    foreach ($mode in @('typed', 'default')) {
        $assembly = Join-Path $directory "$mode.dll"
        $actual = @(& dotnet exec --runtimeconfig $runtimeConfig $assembly)
        if ($LASTEXITCODE -or ($actual -join "`n") -cne ($expected -join "`n")) {
            throw "$mode output differs from Node.`nNode:`n$($expected -join "`n")`nts.net:`n$($actual -join "`n")"
        }
    }

    'Node output, direct method calls, and paired MLIR match.'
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
