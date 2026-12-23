$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$output = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-class-reference-callbacks-' + [guid]::NewGuid().ToString('N'))
Push-Location $repoRoot
New-Item -ItemType Directory -Path $output | Out-Null
try {
    dotnet build compiler -c Release --nologo -v quiet -p:UseSharedCompilation=false
    if ($LASTEXITCODE) { throw 'Compiler build failed' }
    dotnet build runtime -c Release --nologo -v quiet -p:UseSharedCompilation=false
    if ($LASTEXITCODE) { throw 'Runtime build failed' }

    $source = 'tests/mlir-class-reference-callbacks.ts'
    $nodeDirectory = Join-Path $output 'node'
    tsc.cmd $source --strict --target ES2022 --module commonjs --lib ESNext,DOM --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'TypeScript reference compilation failed' }
    $expected = (& node (Join-Path $nodeDirectory 'mlir-class-reference-callbacks.js')) -join "`n"
    if ($LASTEXITCODE) { throw 'Node failed' }

    $typedMlir = Join-Path $output 'typed.mlir'
    $defaultMlir = Join-Path $output 'default.mlir'
    $typedAssembly = Join-Path $output 'Typed.dll'
    & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic --emit-mlir $typedMlir $source $typedAssembly
    if ($LASTEXITCODE) { throw '--no-dynamic compilation failed' }
    & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir $defaultMlir $source (Join-Path $output 'Default.dll')
    if ($LASTEXITCODE) { throw 'Default compilation failed' }
    if ((Get-FileHash $typedMlir).Hash -ne (Get-FileHash $defaultMlir).Hash) {
        throw 'Default and --no-dynamic emitted different MLIR'
    }

    $ir = [IO.File]::ReadAllText($typedMlir)
    if (!$ir.Contains('!tsnet.clr_delegate<(!tsnet.error, !tsnet.uint8_array, !tsnet.optional_boolean) -> ()>') -or
        !$ir.Contains('"tsnet.clr_delegate_call"(') -or
        !$ir.Contains('"tsnet.clr_record_read"(') -or
        $ir.Contains('func.call @__tsnet_resolve_this(')) {
        throw 'Expected typed Error/Uint8Array delegate calls and direct class field reads'
    }

    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $output -Force
    [IO.File]::WriteAllText((Join-Path $output 'Typed.runtimeconfig.json'),
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    $actual = (& dotnet $typedAssembly) -join "`n"
    if ($LASTEXITCODE -or $actual -cne $expected) {
        throw "Node and ts.net output differed`nNode:`n$expected`nts.net:`n$actual"
    }
    Write-Output "PASS class callback output: $actual"

    $directSource = 'tests/mlir-class-void-callback-direct-result.ts'
    $directNodeDirectory = Join-Path $output 'direct-node'
    tsc.cmd $directSource --strict --target ES2022 --module commonjs --lib ESNext,DOM --outDir $directNodeDirectory
    if ($LASTEXITCODE) { throw 'Direct-call TypeScript reference compilation failed' }
    $directExpected = (& node (Join-Path $directNodeDirectory 'mlir-class-void-callback-direct-result.js')) -join "`n"
    if ($LASTEXITCODE) { throw 'Node failed for direct-call callback case' }
    $savedErrorActionPreference = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic $directSource (Join-Path $output 'DirectStrict.dll') *> $null
        $strictExitCode = $LASTEXITCODE
    } finally {
        $ErrorActionPreference = $savedErrorActionPreference
    }
    $strictRejected = $strictExitCode -ne 0
    if (!$strictRejected) { throw '--no-dynamic changed a direct call result to void' }
    $directAssembly = Join-Path $output 'DirectDefault.dll'
    & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir $directSource $directAssembly
    if ($LASTEXITCODE) { throw 'Default direct-call compilation failed' }
    [IO.File]::WriteAllText((Join-Path $output 'DirectDefault.runtimeconfig.json'),
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    $directActual = (& dotnet $directAssembly) -join "`n"
    if ($LASTEXITCODE -or $directActual -cne $directExpected) {
        throw "Node and ts.net direct-call output differed`nNode:`n$directExpected`nts.net:`n$directActual"
    }
    Write-Output "PASS direct-call callback result: $directActual"
} finally {
    Pop-Location
    $resolvedOutput = [IO.Path]::GetFullPath($output)
    $resolvedParent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolvedOutput.StartsWith($resolvedParent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolvedOutput -Recurse -Force
    }
}
