param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-forwarded-record-callbacks-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($scratch) | Out-Null
Push-Location $root
try {
    if (-not $SkipBuild) {
        dotnet build compiler/Tsnet.Compiler.csproj -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
    }
    $compiler = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll'
    $config = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    $runtime = Join-Path $root 'compiler/bin/Release/net10.0/Tsnet.Runtime.dll'
    Copy-Item $runtime $scratch
    '{"type":"commonjs"}' | Set-Content -LiteralPath (Join-Path $scratch 'package.json') -Encoding UTF8

    $source = 'tests/codegen-quality/argumentcalls.ts'
    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir (Join-Path $scratch 'node')
    if ($LASTEXITCODE) { throw 'TypeScript check failed' }
    $expected = (& node (Join-Path $scratch 'node/argumentcalls.js')) -join "`n"
    if ($LASTEXITCODE) { throw 'Node failed' }

    dotnet $compiler --backend mlir --emit-mlir (Join-Path $scratch 'default.mlir') $source (Join-Path $scratch 'default.dll')
    if ($LASTEXITCODE) { throw 'Default compilation failed' }
    dotnet $compiler --backend mlir --no-dynamic --emit-mlir (Join-Path $scratch 'typed.mlir') $source (Join-Path $scratch 'typed.dll')
    if ($LASTEXITCODE) { throw '--no-dynamic compilation failed' }
    if ((Get-FileHash (Join-Path $scratch 'default.mlir') -Algorithm SHA256).Hash -ne
        (Get-FileHash (Join-Path $scratch 'typed.mlir') -Algorithm SHA256).Hash) {
        throw 'Default and --no-dynamic compilation emitted different MLIR'
    }

    $ir = [IO.File]::ReadAllText((Join-Path $scratch 'typed.mlir'))
    if ($ir -notmatch '!tsnet\.clr_delegate<' -or $ir -notmatch '!tsnet\.clr_record<' -or
        $ir -notmatch 'func\.call @callback_f\d+\(' -or $ir -notmatch '"tsnet\.clr_record_read"' -or
        $ir -match 'func\.call @__tsnet_(?:call_value_number|frame_[^(]+)\(') {
        throw 'Forwarded callback and record arguments did not use the typed call path'
    }

    foreach ($mode in @('default', 'typed')) {
        $actual = (& dotnet exec --runtimeconfig $config (Join-Path $scratch "$mode.dll")) -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "$mode output differs from Node" }
    }
    Write-Output 'Forwarded record callback matches Node and emits identical typed MLIR in both modes.'
}
finally {
    Pop-Location
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar)
    $target = [IO.Path]::GetFullPath($scratch)
    if (-not $target.StartsWith($tempRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Temporary directory is outside the system temp directory'
    }
    Remove-Item -LiteralPath $target -Recurse -Force
}
