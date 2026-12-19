$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $directory = Join-Path $env:TEMP ('tsnet-captured-array-closures-' + [guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    try {
        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
        $runtimeConfig = '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
        $compiler = 'compiler/bin/Release/net10.0/tsnetc.dll'

        $source = 'tests/mlir-captured-array-closures.ts'
        $nodeDirectory = Join-Path $directory 'node'
        [IO.Directory]::CreateDirectory($nodeDirectory) | Out-Null
        tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $nodeDirectory
        if ($LASTEXITCODE) { throw 'Node reference compilation failed for captured array closures.' }
        $expected = (& node (Join-Path $nodeDirectory 'mlir-captured-array-closures.js')) -join "`n"
        if ($LASTEXITCODE) { throw 'Node reference failed for captured array closures.' }

        foreach ($mode in @('typed', 'default')) {
            $arguments = @('--backend', 'mlir', '--emit-mlir', (Join-Path $directory "$mode.mlir"))
            if ($mode -eq 'typed') { $arguments += '--no-dynamic' }
            $arguments += @($source, (Join-Path $directory "$mode.dll"))
            & dotnet $compiler @arguments
            if ($LASTEXITCODE) { throw "$mode compilation failed for captured array closures." }
            [IO.File]::WriteAllText((Join-Path $directory "$mode.runtimeconfig.json"), $runtimeConfig)
            $actual = (& dotnet (Join-Path $directory "$mode.dll")) -join "`n"
            if ($LASTEXITCODE -or $actual -cne $expected) {
                throw "$mode output differs from Node. Expected [$expected], actual [$actual]."
            }
        }
        if ((Get-FileHash (Join-Path $directory 'typed.mlir')).Hash -ne
            (Get-FileHash (Join-Path $directory 'default.mlir')).Hash) {
            throw 'Default and --no-dynamic emitted different code for captured array closures.'
        }
        $mlir = [IO.File]::ReadAllText((Join-Path $directory 'typed.mlir'))
        $lengthReader = [regex]::Match($mlir, '(?ms)^  func.func (?:private )?@count_f\d+\(.*?^  \}').Value
        $indexReader = [regex]::Match($mlir, '(?ms)^  func.func (?:private )?@read_f\d+\(.*?^  \}').Value
        $allLengthReaders = [regex]::Matches($mlir, '(?ms)^  func.func (?:private )?@count_f\d+\(.*?^  \}')
        $badLengthReader = $allLengthReaders | Where-Object {
            !$_.Value.Contains('!tsnet.numeric_array') -or $_.Value.Contains('__tsnet_frame_') -or
                $_.Value.Contains('tsnet.make_function')
        }
        if (!$lengthReader.Contains('!tsnet.numeric_array') -or !$indexReader.Contains('!tsnet.numeric_array') -or
            $mlir -notmatch 'func\.call @count_f\d+' -or $mlir -notmatch 'func\.call @read_f\d+' -or
            $lengthReader.Contains('__tsnet_frame_') -or $indexReader.Contains('__tsnet_frame_') -or
            $allLengthReaders.Count -ne 3 -or $badLengthReader) {
            throw 'Expected direct closure calls with typed numeric-array captures and no lexical frames.'
        }

        foreach ($case in @(
            @{ Name = 'mlir-captured-array-closures-alias-escape'; Error = 'Converting !tsnet.numeric_array to a general value requires the compatibility path' },
            @{ Name = 'mlir-captured-array-closures-rebind'; Error = 'runtime lexical frame' },
            @{ Name = 'mlir-captured-array-closures-escape'; Error = 'runtime lexical frame' }
        )) {
            $name = $case.Name
            $fallbackSource = "tests/$name.ts"
            $fallbackNode = Join-Path $directory "$name-node"
            [IO.Directory]::CreateDirectory($fallbackNode) | Out-Null
            tsc.cmd $fallbackSource --strict --target ES2022 --module commonjs --outDir $fallbackNode
            if ($LASTEXITCODE) { throw "Node reference compilation failed for $name." }
            $fallbackExpected = (& node (Join-Path $fallbackNode "$name.js")) -join "`n"
            if ($LASTEXITCODE) { throw "Node reference failed for $name." }
            $previousPreference = $ErrorActionPreference
            try {
                $ErrorActionPreference = 'Continue'
                $strictOutput = @(& dotnet $compiler --backend mlir --no-dynamic $fallbackSource `
                    (Join-Path $directory "$name-strict.dll") 2>&1 | ForEach-Object { $_.ToString() })
                $strictExit = $LASTEXITCODE
            } finally { $ErrorActionPreference = $previousPreference }
            if ($strictExit -eq 0 -or ($strictOutput -join "`n") -notmatch [regex]::Escape($case.Error)) {
                throw "$name should stay on the compatibility path because its array capture is not closed and read-only."
            }
            & dotnet $compiler --backend mlir $fallbackSource (Join-Path $directory "$name-default.dll")
            if ($LASTEXITCODE) { throw "Compatibility compilation failed for $name." }
            [IO.File]::WriteAllText((Join-Path $directory "$name-default.runtimeconfig.json"), $runtimeConfig)
            $fallbackActual = (& dotnet (Join-Path $directory "$name-default.dll")) -join "`n"
            if ($LASTEXITCODE -or $fallbackActual -cne $fallbackExpected) {
                throw "$name compatibility output differs from Node. Expected [$fallbackExpected], actual [$fallbackActual]."
            }
        }
        Write-Output "PASS captured array closures: typed and default match Node [$expected]; escaped arrays and closures keep compatibility behavior"
    } finally { Remove-Item -LiteralPath $directory -Recurse -Force }
} finally { Pop-Location }
