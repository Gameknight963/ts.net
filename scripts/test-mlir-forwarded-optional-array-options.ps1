$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $directory = Join-Path $env:TEMP 'tsnet-mlir-forwarded-optional-array-options'
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $source = 'tests/mlir-forwarded-optional-array-options.ts'

    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir "$directory/node"
    if ($LASTEXITCODE) { throw 'Node compilation failed' }
    $expected = (& node "$directory/node/mlir-forwarded-optional-array-options.js") -join "`n"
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

    $openSource = 'tests/mlir-open-optional-record-compatibility.ts'
    tsc.cmd $openSource --strict --target ES2022 --module commonjs --outDir "$directory/open/node"
    if ($LASTEXITCODE) { throw 'Node compilation failed for the open-record case' }
    $openExpected = (& node "$directory/open/node/mlir-open-optional-record-compatibility.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node execution failed for the open-record case' }
    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic `
            $openSource "$directory/open/Typed.dll" 2>&1) -join "`n"
        $status = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previous }
    if ($status -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
        throw "Expected --no-dynamic to reject the supplied optional record`n$diagnostic"
    }
    dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir `
        "$directory/open/Default.mlir" $openSource "$directory/open/Default.dll"
    if ($LASTEXITCODE) { throw 'Compatibility compilation failed for the open-record case' }
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll "$directory/open" -Force
    [IO.File]::WriteAllText("$directory/open/Default.runtimeconfig.json", $runtimeConfig)
    $openActual = (& dotnet "$directory/open/Default.dll") -join "`n"
    if ($LASTEXITCODE -or $openActual -cne $openExpected) {
        throw "Compatibility output differs from Node`nExpected:`n$openExpected`nActual:`n$openActual"
    }
    Write-Host "PASS forwarded optional array options vs Node: $expected"
    Write-Host "PASS open optional record compatibility path vs Node: $openExpected"
} finally {
    Pop-Location
}
