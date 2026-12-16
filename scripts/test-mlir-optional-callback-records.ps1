$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $directory = Join-Path $env:TEMP 'tsnet-mlir-optional-callback-records'
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = 'tests/mlir-optional-callback-records.ts'

    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir "$directory/node"
    if ($LASTEXITCODE) { throw 'Node compilation failed' }
    $expected = (& node "$directory/node/mlir-optional-callback-records.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node execution failed' }

    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir', '--emit-mlir', "$directory/$mode.mlir")
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @($source, "$directory/$mode.dll")
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if ($LASTEXITCODE) { throw "$mode compilation failed" }
    }
    if ([IO.File]::ReadAllText("$directory/typed.mlir") -cne
        [IO.File]::ReadAllText("$directory/default.mlir")) {
        throw 'Default and typed-only compilation emitted different code'
    }

    $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    foreach ($mode in @('typed', 'default')) {
        [IO.File]::WriteAllText("$directory/$mode.runtimeconfig.json", $runtimeConfig)
        $actual = (& dotnet "$directory/$mode.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) {
            throw "$mode output differs from Node`nExpected:`n$expected`nActual:`n$actual"
        }
    }
    Write-Host "PASS optional callback records vs Node: $expected"
} finally {
    Pop-Location
}
