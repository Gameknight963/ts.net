param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not $SkipBuild) {
        dotnet build compiler -c Release --no-restore --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
        dotnet build runtime -c Release --no-restore --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Runtime build failed' }
    }

    $directory = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-optional-callback-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    try {
        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory
        $config = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
        foreach ($name in @(
            'mlir-typed-callback-records',
            'mlir-typed-callback-records-missing',
            'mlir-empty-options-prototype-callback',
            'mlir-shape-callback-signatures',
            'mlir-typed-callback-mixed-omission',
            'mlir-typed-callback-explicit-undefined',
            'mlir-default-captured-visitor-list',
            'mlir-nested-typed-callback-record-state',
            'mlir-typed-callback-own-key',
            'mlir-captured-supplied-list-escape'
        )) {
            $source = "tests/$name.ts"
            $rejectTyped = $name -in @('mlir-typed-callback-own-key', 'mlir-captured-supplied-list-escape',
                'mlir-empty-options-prototype-callback')
            $nodeDirectory = Join-Path $directory "$name-node"
            tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
            if ($LASTEXITCODE) { throw "TypeScript failed: $name" }
            $expected = (& node (Join-Path $nodeDirectory "$name.js")) -join "`n"
            if ($LASTEXITCODE) { throw "Node failed: $name" }

            foreach ($mode in @('typed', 'default')) {
                $assembly = Join-Path $directory "$name-$mode.dll"
                $mlir = Join-Path $directory "$name-$mode.mlir"
                $arguments = @('--backend', 'mlir', '--emit-mlir', $mlir)
                if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
                if ($name -eq 'mlir-nested-typed-callback-record-state') {
                    $arguments += @('--project', "tests/$name.tsconfig.json")
                }
                $arguments += @($source, $assembly)
                $previousPreference = $ErrorActionPreference
                try {
                    if ($rejectTyped -and $mode -eq 'typed') {
                        $ErrorActionPreference = 'Continue'
                    }
                    $diagnostic = (& dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments 2>&1) -join "`n"
                }
                finally { $ErrorActionPreference = $previousPreference }
                if ($rejectTyped -and $mode -eq 'typed') {
                    if ($LASTEXITCODE -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
                        throw "$name should retain the compatibility path"
                    }
                    continue
                }
                if ($LASTEXITCODE) { throw "$name $mode compilation failed: $diagnostic" }
                [IO.File]::WriteAllText((Join-Path $directory "$name-$mode.runtimeconfig.json"), $config)
                $actual = (& dotnet $assembly) -join "`n"
                if ($LASTEXITCODE -or $actual -cne $expected) {
                    throw "$name $mode differs from Node: $actual (expected $expected)"
                }
            }
            if (-not $rejectTyped) {
                $typed = [IO.File]::ReadAllText((Join-Path $directory "$name-typed.mlir"))
                if ($typed -cne [IO.File]::ReadAllText((Join-Path $directory "$name-default.mlir"))) {
                    throw 'Default and --no-dynamic emitted different code'
                }
            }
            if ($name -eq 'mlir-typed-callback-explicit-undefined') {
                $typed = [IO.File]::ReadAllText((Join-Path $directory "$name-typed.mlir"))
                $method = [regex]::Match($typed, '(?ms)^  func.func (?:private )?@invoke_f\d+\(.*?^  \}').Value
                if ($method -notmatch '"tsnet.clr_record_read"\(' -or
                    $method -notmatch '"tsnet.clr_delegate_present"\(' -or
                    $method -notmatch '"tsnet.clr_delegate_call"\(' -or
                    $method -notmatch '(?s)cf\.cond_br.*call @argument_f\d+') {
                    throw 'Optional callback did not use a typed delegate with lazy arguments'
                }
            }
            if ($name -eq 'mlir-typed-callback-records-missing') {
                $typed = [IO.File]::ReadAllText((Join-Path $directory "$name-typed.mlir"))
                $method = [regex]::Match($typed, '(?ms)^  func.func (?:private )?@visit_f\d+\(.*?^  \}').Value
                if ($method -match '@__tsnet_(index_get|method|nullish)') {
                    throw 'An absent optional callback still uses a dynamic property or nullish lookup'
                }
            }
            Write-Output "$name matches Node"
        }
    }
    finally {
        $target = [IO.Path]::GetFullPath($directory)
        $temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
        if ($target.StartsWith($temp, [StringComparison]::OrdinalIgnoreCase)) {
            Remove-Item -LiteralPath $target -Recurse -Force
        }
    }
}
finally { Pop-Location }
