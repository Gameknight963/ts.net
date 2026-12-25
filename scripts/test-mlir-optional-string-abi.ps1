$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
$directory = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-optional-string-' + [guid]::NewGuid().ToString('N'))
try {
    dotnet build compiler -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE) { throw 'Compiler build failed.' }
    dotnet build runtime -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE) { throw 'Runtime build failed.' }
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    Copy-Item 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll' $directory
    $runtimeConfig = Join-Path $directory 'runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig, '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    $expected = ((& node --experimental-strip-types 'tests/mlir-optional-string-abi.ts') -join "`n").Trim()
    if ($LASTEXITCODE) { throw 'Node failed.' }

    foreach ($mode in @('default', 'strict')) {
        $arguments = @('--backend', 'mlir')
        if ($mode -eq 'strict') { $arguments += '--no-dynamic' }
        $mlir = Join-Path $directory "$mode.mlir"
        $assembly = Join-Path $directory "$mode.dll"
        & dotnet 'compiler/bin/Release/net10.0/tsnetc.dll' @arguments --emit-mlir $mlir `
            'tests/mlir-optional-string-abi.ts' $assembly
        if ($LASTEXITCODE) { throw "$mode compilation failed." }
        $actual = ((& dotnet exec --runtimeconfig $runtimeConfig $assembly) -join "`n").Trim()
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "$mode output differs from Node." }
    }
    if ([IO.File]::ReadAllText((Join-Path $directory 'default.mlir')) -cne
        [IO.File]::ReadAllText((Join-Path $directory 'strict.mlir'))) {
        throw 'Default and --no-dynamic emitted different MLIR.'
    }
    $mlirText = [IO.File]::ReadAllText((Join-Path $directory 'strict.mlir'))
    if ($mlirText -notmatch 'func.func @identity_f\d+\([^\r\n]+: !tsnet.optional_string\) -> !tsnet.optional_string' -or
        $mlirText -notmatch 'memref<1x!tsnet.string>' -or $mlirText -notmatch 'memref<1xi1>') {
        throw 'Optional strings did not use a paired ABI and typed local storage.'
    }
    Write-Output "Optional string ABI passed: $expected"
}
finally {
    if (Test-Path -LiteralPath $directory) { Remove-Item -LiteralPath $directory -Recurse -Force }
    Pop-Location
}
