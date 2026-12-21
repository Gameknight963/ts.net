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

    $work = Join-Path $env:TEMP ('tsnet-shared-callback-state-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($work) | Out-Null
    Copy-Item -LiteralPath (Join-Path $root 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll') -Destination $work
    $runtime = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    $source = 'tests/mlir-shared-callback-state.ts'
    $nodeDir = Join-Path $work 'node'
    New-Item -ItemType Directory -Path $nodeDir | Out-Null
    & tsc --target ES2022 --module commonjs --strict --outDir $nodeDir $source
    if ($LASTEXITCODE) { throw 'TypeScript failed to compile the Node reference.' }
    $nodeOutput = @(& node (Join-Path $nodeDir 'mlir-shared-callback-state.js') 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE) { throw 'Node failed to run the shared callback state case.' }

    foreach ($mode in @('typed', 'default')) {
        $arguments = @('--backend', 'mlir', '--emit-mlir', (Join-Path $work "$mode.mlir"))
        if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
        $assembly = Join-Path $work "$mode.dll"
        $arguments += @($source, $assembly)
        & dotnet $CompilerPath @arguments
        if ($LASTEXITCODE) { throw "$mode compilation failed." }
        $output = @(& dotnet exec --runtimeconfig $runtime $assembly 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
        if ($LASTEXITCODE -or $output -cne $nodeOutput) {
            throw "$mode output differs from Node.`nActual:`n$output`nNode:`n$nodeOutput"
        }
    }
    $typed = [IO.File]::ReadAllText((Join-Path $work 'typed.mlir'))
    $default = [IO.File]::ReadAllText((Join-Path $work 'default.mlir'))
    if ($typed -cne $default) { throw 'Default and --no-dynamic emitted different MLIR.' }
    if ($typed -match 'func.call @__tsnet_frame_') { throw 'The shared callback state still uses runtime lexical-frame calls.' }
    foreach ($operation in @('tsnet.clr_record_new', 'tsnet.clr_record_read', 'tsnet.clr_record_write', 'tsnet.clr_delegate_call')) {
        if (-not $typed.Contains($operation)) { throw "The shared callback state is missing $operation." }
    }

    $fallback = 'tests/mlir-retained-callback-fallback.ts'
    $previousErrorActionPreference = $ErrorActionPreference
    try {
        $ErrorActionPreference = 'Continue'
        $strictErrors = @(& dotnet $CompilerPath --backend mlir --no-dynamic $fallback (Join-Path $work 'retained.strict.dll') 2>&1 | ForEach-Object { $_.ToString() })
        $strictExitCode = $LASTEXITCODE
    } finally { $ErrorActionPreference = $previousErrorActionPreference }
    if ($strictExitCode -eq 0) { throw '--no-dynamic accepted a callback retained by a global.' }
    if (($strictErrors -join "`n") -notmatch 'runtime lexical frame') {
        throw "The retained callback was rejected for an unexpected reason.`n$($strictErrors -join "`n")"
    }
    $compatAssembly = Join-Path $work 'retained.default.dll'
    & dotnet $CompilerPath --backend mlir $fallback $compatAssembly
    if ($LASTEXITCODE) { throw 'Default compatibility compilation failed for the retained callback.' }
    $fallbackNodeDir = Join-Path $work 'node-retained'
    New-Item -ItemType Directory -Path $fallbackNodeDir | Out-Null
    & tsc --target ES2022 --module commonjs --strict --outDir $fallbackNodeDir $fallback
    if ($LASTEXITCODE) { throw 'TypeScript failed to compile the retained callback reference.' }
    $fallbackNode = @(& node (Join-Path $fallbackNodeDir 'mlir-retained-callback-fallback.js') 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE) { throw 'Node failed to run the retained callback reference.' }
    $fallbackOutput = @(& dotnet exec --runtimeconfig $runtime $compatAssembly 2>&1 | ForEach-Object { $_.ToString() }) -join "`n"
    if ($LASTEXITCODE -or $fallbackOutput -cne $fallbackNode) {
        throw "Compatibility output differs from Node.`nActual:`n$fallbackOutput`nNode:`n$fallbackNode"
    }
    'Direct callbacks share typed caller state; retained callbacks remain on compatibility mode.'
} finally {
    $tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    $fullWork = if ($work) { [IO.Path]::GetFullPath($work) } else { '' }
    if ($fullWork -and $fullWork.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase) -and
        $fullWork.Contains('tsnet-shared-callback-state-')) {
        Remove-Item -LiteralPath $fullWork -Recurse -Force -ErrorAction SilentlyContinue
    }
    Pop-Location
}
