$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
$directory = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-regexp-record-' + [guid]::NewGuid().ToString('N'))
try {
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    $compiler = 'compiler/bin/Release/net10.0/tsnetc.dll'
    $runtimeConfig = 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    Copy-Item 'compiler/bin/Release/net10.0/Tsnet.Runtime.dll' $directory

    function Compile([string]$source, [string]$output, [bool]$typed) {
        $options = if ($typed) { @('--backend', 'mlir', '--no-dynamic') } else { @('--backend', 'mlir') }
        & dotnet $compiler @options --emit-mlir "$directory/$output.mlir" "tests/$source.ts" "$directory/$output.dll"
        return $LASTEXITCODE
    }
    function Run([string]$name) {
        return ((& dotnet exec --runtimeconfig $runtimeConfig "$directory/$name.dll") -join "`n").Trim()
    }

    $source = 'mlir-typed-regexp-method-record'
    & tsc.cmd "tests/$source.ts" --strict --target ES2022 --module commonjs --outDir $directory
    if ($LASTEXITCODE) { throw 'TypeScript reference compilation failed' }
    if ((Compile $source 'strict' $true) -ne 0 -or (Compile $source 'default' $false) -ne 0) {
        throw 'A closed RegExp result was rejected'
    }
    $mlir = [IO.File]::ReadAllText("$directory/strict.mlir")
    if ($mlir -cne [IO.File]::ReadAllText("$directory/default.mlir")) {
        throw 'The modes emitted different MLIR'
    }
    if ($mlir -notmatch 'tsnet\.clr_record_write.*!tsnet\.regexp' -or
        $mlir -match 'func\.call @__tsnet_frame_' -or $mlir -match 'tsnet\.make_function') {
        throw 'Expected a direct CLR RegExp field and typed closures'
    }
    $expected = ((& node "$directory/$source.js") -join "`n").Trim()
    if ((Run 'strict') -cne $expected -or (Run 'default') -cne $expected) {
        throw 'Closed RegExp result differed from Node'
    }

    $local = 'mlir-typed-regexp-local-record'
    & tsc.cmd "tests/$local.ts" --strict --target ES2022 --module commonjs --outDir $directory
    if ($LASTEXITCODE) { throw 'Local TypeScript reference compilation failed' }
    if ((Compile $local 'local-strict' $true) -ne 0 -or (Compile $local 'local-default' $false) -ne 0) {
        throw 'A closed local RegExp result was rejected'
    }
    $localMlir = [IO.File]::ReadAllText("$directory/local-strict.mlir")
    if ($localMlir -cne [IO.File]::ReadAllText("$directory/local-default.mlir") -or
        $localMlir -notmatch 'tsnet\.clr_record_write.*!tsnet\.regexp') {
        throw 'The local RegExp field did not use the same typed code'
    }
    $expected = ((& node "$directory/$local.js") -join "`n").Trim()
    if ((Run 'local-strict') -cne $expected -or (Run 'local-default') -cne $expected) {
        throw 'Local RegExp result differed from Node'
    }

    $forwarded = 'mlir-typed-regexp-forwarded-record'
    & tsc.cmd "tests/$forwarded.ts" --strict --target ES2022 --module commonjs --outDir $directory
    if ($LASTEXITCODE) { throw 'Forwarded TypeScript reference compilation failed' }
    if ((Compile $forwarded 'forwarded-strict' $true) -ne 0 -or
        (Compile $forwarded 'forwarded-default' $false) -ne 0) {
        throw 'A forwarded RegExp result was rejected'
    }
    $forwardedMlir = [IO.File]::ReadAllText("$directory/forwarded-strict.mlir")
    if ($forwardedMlir -cne [IO.File]::ReadAllText("$directory/forwarded-default.mlir") -or
        $forwardedMlir -notmatch 'tsnet\.clr_record_write.*!tsnet\.regexp') {
        throw 'The forwarded RegExp field did not use the same typed code'
    }
    $expected = ((& node "$directory/$forwarded.js") -join "`n").Trim()
    if ((Run 'forwarded-strict') -cne $expected -or (Run 'forwarded-default') -cne $expected) {
        throw 'Forwarded RegExp result differed from Node'
    }

    foreach ($fallback in @('mlir-typed-regexp-record-results-mixed', 'mlir-typed-regexp-false-result')) {
        & tsc.cmd "tests/$fallback.ts" --strict --target ES2022 --module commonjs --outDir $directory
        if ($LASTEXITCODE) { throw "Fallback reference compilation failed: $fallback" }
        $ErrorActionPreference = 'Continue'
        try {
            Compile $fallback "$fallback-strict" $true 2> "$directory/$fallback-rejection.txt" | Out-Null
            $rejected = $LASTEXITCODE
        }
        finally { $ErrorActionPreference = 'Stop' }
        if ($rejected -eq 0) { throw "An unproved RegExp result used the typed path: $fallback" }
        if ((Compile $fallback "$fallback-default" $false) -ne 0) {
            throw "Compatibility compilation failed: $fallback"
        }
        $expected = ((& node "$directory/$fallback.js") -join "`n").Trim()
        if ((Run "$fallback-default") -cne $expected) {
            throw "Compatibility result differed from Node: $fallback"
        }
    }
    Write-Output 'RegExp record results passed'
}
finally {
    Pop-Location
    $resolved = [IO.Path]::GetFullPath($directory)
    $parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolved.StartsWith($parent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
