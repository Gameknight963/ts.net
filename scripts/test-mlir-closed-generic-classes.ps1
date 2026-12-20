param([switch]$SkipBuild)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
$scratch = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-generic-' + [guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($scratch) | Out-Null
try {
    if (-not $SkipBuild) {
        dotnet build compiler/Tsnet.Compiler.csproj -c Release --nologo -v quiet
        if ($LASTEXITCODE) { throw 'Compiler build failed' }
    }
    $compiler = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.dll'
    $config = Join-Path $root 'compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json'
    foreach ($name in @('closed', 'mixed', 'any', 'identity')) {
        $source = "tests/mlir-typed-generic-class-$name.ts"
        $directory = Join-Path $scratch $name
        [IO.Directory]::CreateDirectory($directory) | Out-Null
        Copy-Item 'compiler/bin/Release/net10.0/Tsnet.Runtime.dll' $directory
        tsc.cmd $source --strict --target ES2022 --module commonjs --outDir "$directory/node"
        if ($LASTEXITCODE) { throw "TypeScript check failed: $name" }
        $expected = (& node "$directory/node/mlir-typed-generic-class-$name.js") -join "`n"
        if ($LASTEXITCODE) { throw "Node failed: $name" }

        dotnet $compiler --emit-mlir "$directory/default.mlir" $source "$directory/default.dll"
        if ($LASTEXITCODE) { throw "Default compilation failed: $name" }
        $actual = (& dotnet exec --runtimeconfig $config "$directory/default.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "Default output differs from Node: $name" }

        $ErrorActionPreference = 'Continue'
        dotnet $compiler --no-dynamic --emit-mlir "$directory/typed.mlir" $source "$directory/typed.dll" 2> "$directory/rejection.txt"
        $ErrorActionPreference = 'Stop'
        if ($name -eq 'closed') {
            if ($LASTEXITCODE) { throw 'Closed generic class was rejected' }
            $ir = [IO.File]::ReadAllText("$directory/typed.mlir")
            if ($ir -cne [IO.File]::ReadAllText("$directory/default.mlir") -or
                $ir -notmatch '"tsnet.clr_record_new"\(' -or
                $ir -notmatch '"tsnet.clr_record_read"\(' -or
                $ir -match 'func.call @__tsnet_resolve_this\(|func.call @__tsnet_create_class\(') {
                throw 'Closed generic class did not use the same direct class code in both modes'
            }
            $actual = (& dotnet exec --runtimeconfig $config "$directory/typed.dll") -join "`n"
            if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Typed output differs from Node' }
            dotnet $compiler --no-dynamic --no-optimize $source "$directory/unoptimized.dll"
            if ($LASTEXITCODE) { throw 'Unoptimized compilation failed' }
            $actual = (& dotnet exec --runtimeconfig $config "$directory/unoptimized.dll") -join "`n"
            if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Unoptimized output differs from Node' }
        } elseif (-not $LASTEXITCODE) {
            throw "Unsafe generic class was accepted: $name"
        }
    }
    foreach ($name in @('mlir-typed-generic-constructor-arrays',
        'mlir-typed-generic-constructor-arrays-reassign',
        'mlir-typed-generic-constructor-arrays-order')) {
        $source = "tests/$name.ts"
        $directory = Join-Path $scratch $name
        [IO.Directory]::CreateDirectory($directory) | Out-Null
        Copy-Item 'compiler/bin/Release/net10.0/Tsnet.Runtime.dll' $directory
        tsc.cmd $source --strict --target ES2022 --module commonjs --outDir "$directory/node"
        if ($LASTEXITCODE) { throw "TypeScript check failed: $name" }
        $expected = (& node "$directory/node/$name.js") -join "`n"
        if ($LASTEXITCODE) { throw "Node failed: $name" }
        dotnet $compiler --emit-mlir "$directory/default.mlir" $source "$directory/default.dll"
        if ($LASTEXITCODE) { throw "Default compilation failed: $name" }
        $actual = (& dotnet exec --runtimeconfig $config "$directory/default.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "Default output differs from Node: $name" }

        $ErrorActionPreference = 'Continue'
        dotnet $compiler --no-dynamic --emit-mlir "$directory/typed.mlir" $source "$directory/typed.dll" 2> "$directory/rejection.txt"
        $ErrorActionPreference = 'Stop'
        if ($name -eq 'mlir-typed-generic-constructor-arrays') {
            if ($LASTEXITCODE) { throw 'Constructor array fields were rejected' }
            $ir = [IO.File]::ReadAllText("$directory/typed.mlir")
            if ($ir -cne [IO.File]::ReadAllText("$directory/default.mlir") -or
                $ir -notmatch '"tsnet.clr_record_write"\(' -or
                $ir -match 'func.call @__tsnet_resolve_this\(|func.call @__tsnet_create_class\(') {
                throw 'Constructor array fields did not use direct class code in both modes'
            }
            $actual = (& dotnet exec --runtimeconfig $config "$directory/typed.dll") -join "`n"
            if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Typed constructor array output differs from Node' }
            dotnet $compiler --no-dynamic --no-optimize $source "$directory/unoptimized.dll"
            if ($LASTEXITCODE) { throw 'Unoptimized constructor array compilation failed' }
            $actual = (& dotnet exec --runtimeconfig $config "$directory/unoptimized.dll") -join "`n"
            if ($LASTEXITCODE -or $actual -cne $expected) {
                throw 'Unoptimized constructor array output differs from Node'
            }
        } elseif (-not $LASTEXITCODE) {
            throw "Unsafe constructor array field was accepted: $name"
        }
    }
    $name = 'mlir-typed-generic-array-locals'
    $source = "tests/$name.ts"
    $directory = Join-Path $scratch $name
    [IO.Directory]::CreateDirectory($directory) | Out-Null
    Copy-Item 'compiler/bin/Release/net10.0/Tsnet.Runtime.dll' $directory
    tsc.cmd $source --strict --target ES2022 --module commonjs --outDir "$directory/node"
    if ($LASTEXITCODE) { throw 'TypeScript check failed for generic array locals' }
    $expected = (& node "$directory/node/$name.js") -join "`n"
    if ($LASTEXITCODE) { throw 'Node failed for generic array locals' }
    dotnet $compiler --emit-mlir "$directory/default.mlir" $source "$directory/default.dll"
    if ($LASTEXITCODE) { throw 'Default generic array local compilation failed' }
    $actual = (& dotnet exec --runtimeconfig $config "$directory/default.dll") -join "`n"
    if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Default generic array local output differs from Node' }
    dotnet $compiler --no-dynamic --emit-mlir "$directory/typed.mlir" $source "$directory/typed.dll"
    if ($LASTEXITCODE) { throw 'Typed generic array local compilation failed' }
    $ir = [IO.File]::ReadAllText("$directory/typed.mlir")
    if ($ir -cne [IO.File]::ReadAllText("$directory/default.mlir") -or
        $ir -match 'func.call @__tsnet_box_nullable\(|func.call @__tsnet_resolve_this\(|func.call @__tsnet_create_class\(') {
        throw 'Generic array locals did not use the same typed code in both modes'
    }
    $actual = (& dotnet exec --runtimeconfig $config "$directory/typed.dll") -join "`n"
    if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Typed generic array local output differs from Node' }
    dotnet $compiler --no-dynamic --no-optimize $source "$directory/unoptimized.dll"
    if ($LASTEXITCODE) { throw 'Unoptimized generic array local compilation failed' }
    $actual = (& dotnet exec --runtimeconfig $config "$directory/unoptimized.dll") -join "`n"
    if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Unoptimized generic array local output differs from Node' }
    foreach ($name in @('mlir-typed-generic-optional-returns', 'mlir-typed-generic-optional-returns-null',
        'mlir-typed-generic-array-return-locals',
        'mlir-typed-generic-array-return-locals-reassigned',
        'mlir-typed-generic-mutable-array-locals',
        'mlir-typed-generic-mutable-array-locals-fallback',
        'mlir-typed-generic-heap')) {
        $source = "tests/$name.ts"
        $directory = Join-Path $scratch $name
        [IO.Directory]::CreateDirectory($directory) | Out-Null
        Copy-Item 'compiler/bin/Release/net10.0/Tsnet.Runtime.dll' $directory
        tsc.cmd $source --strict --target ES2022 --module commonjs --outDir "$directory/node"
        if ($LASTEXITCODE) { throw "TypeScript check failed: $name" }
        $expected = (& node "$directory/node/$name.js") -join "`n"
        if ($LASTEXITCODE) { throw "Node failed: $name" }
        dotnet $compiler --emit-mlir "$directory/default.mlir" $source "$directory/default.dll"
        if ($LASTEXITCODE) { throw "Default compilation failed: $name" }
        $actual = (& dotnet exec --runtimeconfig $config "$directory/default.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "Default output differs from Node: $name" }

        $ErrorActionPreference = 'Continue'
        dotnet $compiler --no-dynamic --emit-mlir "$directory/typed.mlir" $source "$directory/typed.dll" 2> "$directory/rejection.txt"
        $ErrorActionPreference = 'Stop'
        if ($name -notin @('mlir-typed-generic-optional-returns-null',
            'mlir-typed-generic-mutable-array-locals-fallback')) {
            if ($LASTEXITCODE) { throw 'Optional generic return was rejected' }
            $ir = [IO.File]::ReadAllText("$directory/typed.mlir")
            if ($ir -cne [IO.File]::ReadAllText("$directory/default.mlir") -or
                $ir -notmatch '-> !tsnet.number' -or
                $name -notin @('mlir-typed-generic-array-return-locals-reassigned',
                    'mlir-typed-generic-heap') -and
                    $ir -notmatch '-> !tsnet.optional_string' -or
                $ir -match 'func.call @__tsnet_resolve_this\(|func.call @__tsnet_create_class\(') {
                throw 'Optional generic return did not use the same typed code in both modes'
            }
            $actual = (& dotnet exec --runtimeconfig $config "$directory/typed.dll") -join "`n"
            if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Typed optional generic return differs from Node' }
            dotnet $compiler --no-dynamic --no-optimize $source "$directory/unoptimized.dll"
            if ($LASTEXITCODE) { throw 'Unoptimized optional generic return compilation failed' }
            $actual = (& dotnet exec --runtimeconfig $config "$directory/unoptimized.dll") -join "`n"
            if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Unoptimized optional generic return differs from Node' }
        } elseif (-not $LASTEXITCODE) {
            throw "A generic array fallback was accepted: $name"
        }
    }
    foreach ($name in @('mlir-typed-defined-constructor-fields',
        'mlir-typed-defined-constructor-fields-fallback',
        'mlir-typed-defined-constructor-fields-initializer',
        'mlir-typed-defined-constructor-fields-missing-write')) {
        $source = "tests/$name.ts"
        $directory = Join-Path $scratch $name
        [IO.Directory]::CreateDirectory($directory) | Out-Null
        Copy-Item 'compiler/bin/Release/net10.0/Tsnet.Runtime.dll' $directory
        tsc.cmd $source --strict --target ES2022 --module commonjs --outDir "$directory/node"
        if ($LASTEXITCODE) { throw "TypeScript check failed: $name" }
        $expected = (& node "$directory/node/$name.js") -join "`n"
        if ($LASTEXITCODE) { throw "Node failed: $name" }
        dotnet $compiler --emit-mlir "$directory/default.mlir" $source "$directory/default.dll"
        if ($LASTEXITCODE) { throw "Default compilation failed: $name" }
        $actual = (& dotnet exec --runtimeconfig $config "$directory/default.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw "Default output differs from Node: $name" }
        $ErrorActionPreference = 'Continue'
        dotnet $compiler --no-dynamic --emit-mlir "$directory/typed.mlir" $source "$directory/typed.dll" 2> "$directory/rejection.txt"
        $ErrorActionPreference = 'Stop'
        if ($name.EndsWith('-initializer') -or $name.EndsWith('-missing-write')) {
            if (-not $LASTEXITCODE) { throw 'An unproved constructor field was accepted' }
            continue
        }
        if ($LASTEXITCODE) { throw 'A defined constructor field was rejected' }
        $ir = [IO.File]::ReadAllText("$directory/typed.mlir")
        $fieldStorage = if ($name.EndsWith('-fallback')) {
            '"\63\6F\75\6E\74" = !tsnet.number'
        } else {
            '"\63\6F\75\6E\74" = f64'
        }
        if ($ir -cne [IO.File]::ReadAllText("$directory/default.mlir") -or
            -not $ir.Contains($fieldStorage) -or
            $ir -match 'func.call @__tsnet_resolve_this\(|func.call @__tsnet_create_class\(') {
            throw 'A defined constructor field did not use the same plain storage in both modes'
        }
        $actual = (& dotnet exec --runtimeconfig $config "$directory/typed.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Typed constructor field differs from Node' }
        dotnet $compiler --no-dynamic --no-optimize $source "$directory/unoptimized.dll"
        if ($LASTEXITCODE) { throw 'Unoptimized constructor field compilation failed' }
        $actual = (& dotnet exec --runtimeconfig $config "$directory/unoptimized.dll") -join "`n"
        if ($LASTEXITCODE -or $actual -cne $expected) { throw 'Unoptimized constructor field differs from Node' }
    }
    $global:LASTEXITCODE = 0
} finally {
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
    $resolved = [IO.Path]::GetFullPath($scratch)
    if (-not $resolved.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to remove a directory outside the temporary root: $resolved"
    }
    Remove-Item -LiteralPath $resolved -Recurse -Force
    Pop-Location
}
