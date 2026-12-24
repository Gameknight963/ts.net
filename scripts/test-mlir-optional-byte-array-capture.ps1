$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $directory = Join-Path $env:TEMP 'tsnet-mlir-optional-byte-array-capture'
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = 'tests/mlir-optional-byte-array-capture.ts'

    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir "$directory/node"
    if ($LASTEXITCODE) { throw 'Node compilation failed' }
    $expected = (& node "$directory/node/mlir-optional-byte-array-capture.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node execution failed' }

    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir', '--emit-mlir', "$directory/$mode.mlir")
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $arguments += @($source, "$directory/$mode.dll")
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if ($LASTEXITCODE) { throw "$mode compilation failed" }
    }
    $typed = [IO.File]::ReadAllText("$directory/typed.mlir")
    if ($typed -cne [IO.File]::ReadAllText("$directory/default.mlir")) {
        throw 'Default and typed-only compilation emitted different code'
    }
    if ($typed -notmatch 'func\.func private @ensure_f\d+\(%capture\d+: memref<1x!tsnet\.uint8_array, "tsnet\.byref">' -or
        $typed -match 'func\.func private @ensure_f\d+\([^)]*!tsnet\.value') {
        throw 'The closure did not receive the optional array through a typed by-reference slot'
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

    $unsafe = Join-Path $directory 'conditional-init.ts'
    [IO.File]::WriteAllText($unsafe, 'function read(bytes?: Uint8Array, initialize: boolean = false): number { const ensure = (): void => { if (initialize) bytes = new Uint8Array(1); }; ensure(); return bytes![0]; } console.log(read(undefined, true));')
    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic `
            $unsafe "$directory/rejected.dll" 2>&1) -join "`n"
        $status = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previous }
    if ($status -eq 0 -or $diagnostic -notmatch 'runtime lexical frame') {
        throw "A conditional initializer must not establish presence unconditionally`n$diagnostic"
    }
    Write-Host "PASS optional typed-array closure capture vs Node: $expected"
} finally { Pop-Location }
