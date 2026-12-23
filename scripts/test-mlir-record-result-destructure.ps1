$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
$directory = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-record-result-destructure-' + [guid]::NewGuid().ToString('N'))
try {
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $nodeDirectory = Join-Path $directory 'node'
    [IO.Directory]::CreateDirectory($nodeDirectory) | Out-Null
    [IO.File]::WriteAllText((Join-Path $nodeDirectory 'package.json'), '{"type":"commonjs"}')
    $source = 'tests/mlir-record-result-destructure.ts'
    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'TypeScript reference compilation failed' }
    $expected = ((& node (Join-Path $nodeDirectory 'mlir-record-result-destructure.js')) -join "`n").Trim()
    if ($LASTEXITCODE) { throw 'Node reference execution failed' }

    $modes = @{}
    foreach ($mode in @('strict', 'default')) {
        $arguments = @('--backend', 'mlir', '--emit-mlir', (Join-Path $directory "$mode.mlir"))
        if ($mode -eq 'strict') { $arguments += '--no-dynamic' }
        $arguments += @($source, (Join-Path $directory "$mode.dll"))
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if ($LASTEXITCODE) { throw "$mode compilation failed" }
        $modes[$mode] = [IO.File]::ReadAllText((Join-Path $directory "$mode.mlir"))
        [IO.File]::WriteAllText((Join-Path $directory "$mode.runtimeconfig.json"),
            '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    }
    if ($modes.strict -cne $modes.default) { throw 'Default and strict modes emitted different MLIR' }
    if ($modes.strict -notmatch 'tsnet\.clr_record_read' -or $modes.strict -match 'func\.call @__tsnet_destructure_read') {
        throw 'Returned record fields did not use direct CLR reads'
    }
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
    foreach ($mode in @('strict', 'default')) {
        $actual = ((& dotnet (Join-Path $directory "$mode.dll")) -join "`n").Trim()
        if ($LASTEXITCODE -or $actual -cne $expected) {
            throw "$mode result differs from Node`nExpected: $expected`nActual: $actual"
        }
    }

    $fallback = Join-Path $directory 'default-pattern.ts'
    [IO.File]::WriteAllText($fallback, @'
function make(): { text: string } { return { text: "present" }; }
const { text = "fallback" } = make();
console.log(text);
'@)
    tsc.cmd $fallback --strict --target ES2022 --module commonjs --outDir $nodeDirectory
    if ($LASTEXITCODE) { throw 'Fallback TypeScript reference compilation failed' }
    $expectedFallback = ((& node (Join-Path $nodeDirectory 'default-pattern.js')) -join "`n").Trim()
    if ($LASTEXITCODE) { throw 'Fallback Node reference execution failed' }
    $previous = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic `
            $fallback (Join-Path $directory 'rejected.dll') 2>&1) -join "`n"
        $status = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previous }
    if ($status -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
        throw 'A destructuring default without a typed proof should be rejected'
    }
    & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir `
        $fallback (Join-Path $directory 'fallback.dll')
    if ($LASTEXITCODE) { throw 'Compatibility compilation failed for a destructuring default' }
    [IO.File]::WriteAllText((Join-Path $directory 'fallback.runtimeconfig.json'),
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')
    $actual = ((& dotnet (Join-Path $directory 'fallback.dll')) -join "`n").Trim()
    if ($LASTEXITCODE -or $actual -cne $expectedFallback) { throw 'Compatibility destructuring differed from TypeScript' }

    Write-Output "Record result destructuring passed: $expected"
}
finally {
    Pop-Location
    $resolved = [IO.Path]::GetFullPath($directory)
    $parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolved.StartsWith($parent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
