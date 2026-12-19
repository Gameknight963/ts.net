$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $compiler = 'compiler/bin/Release/net10.0/tsnetc.dll'
    $runtimeConfig = 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    $directory = 'artifacts/inline-class-record-lists'
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    Copy-Item 'compiler/bin/Release/net10.0/Tsnet.Runtime.dll' $directory -Force

    function Compile([string]$name, [string]$mode, [string]$output) {
        $options = if ($mode -eq 'strict') { @('--backend', 'mlir', '--no-dynamic') } else { @('--backend', 'mlir') }
        & dotnet $compiler @options --emit-mlir "$directory/$output.mlir" "tests/$name.ts" "$directory/$output.dll"
        return $LASTEXITCODE
    }
    function Run([string]$name) {
        return ((& dotnet exec --runtimeconfig $runtimeConfig "$directory/$name.dll") -join "`n").Trim()
    }

    $typed = 'mlir-typed-inline-class-record-lists'
    tsc.cmd "tests/$typed.ts" --strict --target ES2022 --module commonjs --outDir $directory
    if ($LASTEXITCODE) { throw 'TypeScript reference compilation failed' }
    if ((Compile $typed 'strict' 'Strict') -ne 0) { throw 'Typed compilation failed' }
    if ((Compile $typed 'default' 'Default') -ne 0) { throw 'Default compilation failed' }
    $strictMlir = [IO.File]::ReadAllText("$directory/Strict.mlir")
    if ($strictMlir -cne [IO.File]::ReadAllText("$directory/Default.mlir")) { throw 'The modes emitted different MLIR' }
    if ($strictMlir -notmatch '"tsnet\.clr_record_read"\(' -or
        $strictMlir -notmatch '"tsnet\.clr_list_read"\(' -or
        $strictMlir -match 'func\.call @__tsnet_record_field\(' -or
        $strictMlir -match 'tsnet\.make_function') { throw 'Expected direct typed list and record operations' }
    $expected = ((& node "$directory/$typed.js") -join "`n").Trim()
    if ((Run 'Strict') -cne $expected -or (Run 'Default') -cne $expected) { throw 'Typed output differs from Node' }

    $fallback = 'mlir-typed-inline-class-record-lists-fallback'
    tsc.cmd "tests/$fallback.ts" --strict --target ES2022 --module commonjs --outDir $directory
    if ($LASTEXITCODE) { throw 'Fallback reference compilation failed' }
    if ((Compile $fallback 'strict' 'Rejected') -eq 0) { throw 'A mutating callback used the typed path' }
    if ((Compile $fallback 'default' 'Compatible') -ne 0) { throw 'Compatibility compilation failed' }
    $expectedFallback = ((& node "$directory/$fallback.js") -join "`n").Trim()
    if ((Run 'Compatible') -cne $expectedFallback) { throw 'Compatibility output differs from Node' }
    Write-Output 'Inline class record lists passed'
}
finally {
    Pop-Location
}
