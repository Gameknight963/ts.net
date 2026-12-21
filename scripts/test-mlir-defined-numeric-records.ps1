$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
$directory = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-defined-numbers-' + [guid]::NewGuid().ToString('N'))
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
    function Run([string]$output) {
        return ((& dotnet exec --runtimeconfig $runtimeConfig "$directory/$output.dll") -join "`n").Trim()
    }

    $positive = 'mlir-typed-defined-numeric-records'
    & tsc.cmd "tests/$positive.ts" --strict --target ES2022 --module commonjs --outDir $directory
    if ($LASTEXITCODE) { throw 'TypeScript reference compilation failed' }
    if ((Compile $positive 'strict' $true) -ne 0 -or (Compile $positive 'default' $false) -ne 0) {
        throw 'Defined numeric record fields were rejected'
    }
    $strictMlir = [IO.File]::ReadAllText("$directory/strict.mlir")
    if ($strictMlir -cne [IO.File]::ReadAllText("$directory/default.mlir")) {
        throw 'The two modes emitted different MLIR'
    }
    if ($strictMlir -notmatch 'tsnet\.clr_record<\{[^}]*= f64\}') {
        throw 'The proven numeric field did not use double storage'
    }
    $expected = ((& node "$directory/$positive.js") -join "`n").Trim()
    if ((Run 'strict') -cne $expected -or (Run 'default') -cne $expected) {
        throw 'Defined numeric results differed from Node'
    }

    $mapped = 'mlir-typed-mapped-defined-numeric-records'
    & tsc.cmd "tests/$mapped.ts" --strict --target ES2022 --module commonjs --outDir $directory
    if ($LASTEXITCODE) { throw 'Mapped record reference compilation failed' }
    if ((Compile $mapped 'mapped-strict' $true) -ne 0 -or (Compile $mapped 'mapped-default' $false) -ne 0) {
        throw 'Mapped records with defined numeric fields were rejected'
    }
    $mappedMlir = [IO.File]::ReadAllText("$directory/mapped-strict.mlir")
    if ($mappedMlir -cne [IO.File]::ReadAllText("$directory/mapped-default.mlir")) {
        throw 'Mapped record builds emitted different MLIR'
    }
    if ($mappedMlir -notmatch '(?s)clr_record_list<.*= f64') {
        throw 'A mapped record field with proven numeric values did not use double storage'
    }
    $expected = ((& node "$directory/$mapped.js") -join "`n").Trim()
    if ((Run 'mapped-strict') -cne $expected -or (Run 'mapped-default') -cne $expected) {
        throw 'Mapped record results differed from Node'
    }

    $overwrite = 'mlir-typed-mapped-numeric-overwrite'
    & tsc.cmd "tests/$overwrite.ts" --strict --target ES2022 --module commonjs --outDir $directory
    if ($LASTEXITCODE) { throw 'Mapped numeric overwrite reference compilation failed' }
    $ErrorActionPreference = 'Continue'
    try {
        $strictOutput = @(& dotnet $compiler --backend mlir --no-dynamic `
            "tests/$overwrite.ts" "$directory/overwrite-strict.dll" 2>&1 | ForEach-Object { $_.ToString() })
        $strictExitCode = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = 'Stop' }
    if ($strictExitCode -eq 0 -or ($strictOutput -join "`n") -notmatch 'Dynamic code is disabled') {
        throw 'A mapped field overwrite should require compatibility mode until its result layout is proved.'
    }
    if ((Compile $overwrite 'overwrite-default' $false) -ne 0) {
        throw 'Compatibility compilation failed for a mapped numeric overwrite'
    }
    $expected = ((& node "$directory/$overwrite.js") -join "`n").Trim()
    if ((Run 'overwrite-default') -cne $expected) {
        throw 'Compatibility result for a mapped numeric overwrite differed from Node'
    }

    $fallback = 'mlir-typed-maybe-undefined-numeric-record'
    & tsc.cmd "tests/$fallback.ts" --strict --target ES2022 --module commonjs --outDir $directory
    if ($LASTEXITCODE) { throw 'Fallback reference compilation failed' }
    $ErrorActionPreference = 'Continue'
    try {
        Compile $fallback 'fallback-strict' $true 2> "$directory/rejection.txt" | Out-Null
        $rejected = $LASTEXITCODE
    }
    finally { $ErrorActionPreference = 'Stop' }
    if ($rejected -eq 0) { throw 'An unproved numeric field used the typed path' }
    if ((Compile $fallback 'fallback-default' $false) -ne 0) {
        throw 'Compatibility compilation failed'
    }
    $expected = ((& node "$directory/$fallback.js") -join "`n").Trim()
    if ((Run 'fallback-default') -cne $expected) {
        throw 'Compatibility result differed from Node'
    }
    Write-Output 'Defined numeric record fields passed'
}
finally {
    Pop-Location
    $resolved = [IO.Path]::GetFullPath($directory)
    $parent = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if ($resolved.StartsWith($parent, [StringComparison]::OrdinalIgnoreCase)) {
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
