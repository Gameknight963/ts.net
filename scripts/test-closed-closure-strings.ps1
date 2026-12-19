$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $compiler = 'compiler/bin/Release/net10.0/tsnetc.dll'
    $runtimeConfig = 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    $directory = 'artifacts/closed-closure-strings'
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    Copy-Item 'compiler/bin/Release/net10.0/Tsnet.Runtime.dll' $directory -Force

    function Compile([string]$source, [string]$output, [bool]$typed) {
        $options = if ($typed) { @('--backend', 'mlir', '--no-dynamic') } else { @('--backend', 'mlir') }
        & dotnet $compiler @options --emit-mlir "$directory/$output.mlir" "tests/$source.ts" "$directory/$output.dll"
        return $LASTEXITCODE
    }
    function Run([string]$name) {
        return ((& dotnet exec --runtimeconfig $runtimeConfig "$directory/$name.dll") -join "`n").Trim()
    }

    foreach ($source in @('mlir-typed-closed-closure-strings', 'mlir-typed-closed-closure-strings-mixed')) {
        tsc.cmd "tests/$source.ts" --strict --target ES2022 --module commonjs --outDir $directory
        if ($LASTEXITCODE) { throw "TypeScript reference compilation failed: $source" }
        $strict = "$source-strict"
        $default = "$source-default"
        if ((Compile $source $strict $true) -ne 0 -or (Compile $source $default $false) -ne 0) {
            throw "Compiler rejected $source"
        }
        $mlir = [IO.File]::ReadAllText("$directory/$strict.mlir")
        if ($mlir -cne [IO.File]::ReadAllText("$directory/$default.mlir")) {
            throw "The modes emitted different MLIR: $source"
        }
        $replace = [regex]::Match($mlir, '(?m)^  func.func private @replace_f\d+\([^\r\n]+').Value
        if (!$replace -or $mlir -match 'func.call @__tsnet_frame_' -or $mlir -match 'tsnet.make_function') {
            throw "Expected a typed closure method: $source"
        }
        if ($source -eq 'mlir-typed-closed-closure-strings') {
            if ($replace -match '!tsnet.string_or_regexp' -or
                $replace -notmatch '!tsnet.optional_string|!tsnet.string') {
                throw 'Expected a string parameter for closed string callers'
            }
        } elseif ($replace -notmatch '!tsnet.string_or_regexp') {
            throw 'Expected a union parameter for mixed callers'
        }
        $expected = ((& node "$directory/$source.js") -join "`n").Trim()
        if ((Run $strict) -cne $expected -or (Run $default) -cne $expected) {
            throw "Output differs from Node: $source"
        }
    }

    $escape = 'mlir-typed-closed-closure-strings-escape'
    tsc.cmd "tests/$escape.ts" --strict --target ES2022 --module commonjs --outDir $directory
    if ($LASTEXITCODE) { throw 'Escape reference compilation failed' }
    $ErrorActionPreference = 'Continue'
    Compile $escape 'escape-strict' $true 2> "$directory/escape-rejection.txt" | Out-Null
    $rejected = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    if ($rejected -eq 0) { throw 'An escaped method used the closed path' }
    if ((Compile $escape 'escape-default' $false) -ne 0) { throw 'Compatibility compilation failed' }
    $expected = ((& node "$directory/$escape.js") -join "`n").Trim()
    if ((Run 'escape-default') -cne $expected) { throw 'Escaped method output differs from Node' }
    Write-Output 'Closed closure strings passed'
}
finally { Pop-Location }
