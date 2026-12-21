$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $repoRoot 'compiler/bin/Release/net10.0/tsnetc.dll'
$runtime = Join-Path $repoRoot 'runtime/bin/Release/net10.0/Tsnet.Runtime.dll'
$tempRoot = Join-Path ([IO.Path]::GetTempPath()) ('tsnet-visitor-record-array-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $tempRoot | Out-Null
try {
    Copy-Item -LiteralPath $runtime -Destination $tempRoot
    $runtimeConfig = Join-Path $tempRoot 'app.runtimeconfig.json'
    [IO.File]::WriteAllText($runtimeConfig, '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}')

    $positive = Join-Path $repoRoot 'tests/mlir-visitor-captured-record-array.ts'
    $strictMlir = Join-Path $tempRoot 'strict.mlir'
    $defaultMlir = Join-Path $tempRoot 'default.mlir'
    $strictAssembly = Join-Path $tempRoot 'strict.dll'
    $defaultAssembly = Join-Path $tempRoot 'default.dll'
    & dotnet $compiler --backend mlir --no-dynamic --emit-mlir $strictMlir $positive $strictAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The typed record-list callback capture was rejected with --no-dynamic.' }
    & dotnet $compiler --backend mlir --emit-mlir $defaultMlir $positive $defaultAssembly
    if ($LASTEXITCODE -ne 0) { throw 'The typed record-list callback capture failed in default mode.' }
    if ((Get-FileHash $strictMlir -Algorithm SHA256).Hash -ne (Get-FileHash $defaultMlir -Algorithm SHA256).Hash) {
        throw 'The record-list callback capture emitted different MLIR with --no-dynamic.'
    }
    $mlir = Get-Content -LiteralPath $strictMlir -Raw
    if ($mlir -notmatch '!tsnet\.clr_record_list<' -or $mlir -notmatch '"tsnet\.clr_list_read"' -or
        $mlir -match 'func\.call @__tsnet_frame_(read|write)_slot') {
        throw 'The record-list callback capture did not use a typed list without lexical-frame access.'
    }

    $nodeOutput = Join-Path $tempRoot 'node'
    New-Item -ItemType Directory -Path $nodeOutput | Out-Null
    & tsc --strict --target ES2022 --module ES2022 --outDir $nodeOutput $positive
    if ($LASTEXITCODE -ne 0) { throw 'TypeScript failed to compile the record-list Node reference.' }
    $nodeLines = @(& node (Join-Path $nodeOutput 'mlir-visitor-captured-record-array.js') 2>&1 | ForEach-Object { $_.ToString() })
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the record-list callback test.' }
    foreach ($assembly in @($strictAssembly, $defaultAssembly)) {
        $actual = @(& dotnet exec --runtimeconfig $runtimeConfig $assembly 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0 -or ($actual -join "`n") -ne ($nodeLines -join "`n")) {
            throw "Output differed from Node for $([IO.Path]::GetFileName($assembly))."
        }
    }

    $single = Join-Path $repoRoot 'tests/mlir-visitor-captured-record-array-single.ts'
    $singleStrictMlir = Join-Path $tempRoot 'single.strict.mlir'
    $singleDefaultMlir = Join-Path $tempRoot 'single.default.mlir'
    $singleStrictAssembly = Join-Path $tempRoot 'single.strict.dll'
    $singleDefaultAssembly = Join-Path $tempRoot 'single.default.dll'
    & dotnet $compiler --backend mlir --no-dynamic --emit-mlir $singleStrictMlir $single $singleStrictAssembly
    if ($LASTEXITCODE -ne 0) { throw 'A single typed record-list callback was rejected with --no-dynamic.' }
    & dotnet $compiler --backend mlir --emit-mlir $singleDefaultMlir $single $singleDefaultAssembly
    if ($LASTEXITCODE -ne 0) { throw 'A single typed record-list callback failed in default mode.' }
    if ((Get-FileHash $singleStrictMlir -Algorithm SHA256).Hash -ne
        (Get-FileHash $singleDefaultMlir -Algorithm SHA256).Hash) {
        throw 'The single callback emitted different MLIR with --no-dynamic.'
    }
    $singleMlir = Get-Content -LiteralPath $singleStrictMlir -Raw
    if ($singleMlir -notmatch '!tsnet\.clr_record_list<' -or
        $singleMlir -match 'func\.call @__tsnet_frame_(read|write)_slot') {
        throw 'The single callback did not use typed record-list state without lexical-frame access.'
    }
    $singleNodeOutput = Join-Path $tempRoot 'single-node'
    New-Item -ItemType Directory -Path $singleNodeOutput | Out-Null
    & tsc --strict --target ES2022 --module ES2022 --outDir $singleNodeOutput $single
    if ($LASTEXITCODE -ne 0) { throw 'TypeScript failed to compile the single-callback Node reference.' }
    $singleNode = @(& node (Join-Path $singleNodeOutput 'mlir-visitor-captured-record-array-single.js') 2>&1 |
        ForEach-Object { $_.ToString() })
    if ($LASTEXITCODE -ne 0) { throw 'Node failed to run the single-callback record-list test.' }
    foreach ($assembly in @($singleStrictAssembly, $singleDefaultAssembly)) {
        $actual = @(& dotnet exec --runtimeconfig $runtimeConfig $assembly 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0 -or ($actual -join "`n") -ne ($singleNode -join "`n")) {
            throw "Output differed from Node for $([IO.Path]::GetFileName($assembly))."
        }
    }

    foreach ($name in @('mlir-visitor-captured-record-array-rebind', 'mlir-visitor-captured-record-array-escape')) {
        $source = Join-Path $repoRoot "tests/$name.ts"
        $previousPreference = $ErrorActionPreference
        try {
            $ErrorActionPreference = 'Continue'
            $rejected = @(& dotnet $compiler --backend mlir --no-dynamic $source (Join-Path $tempRoot "$name.strict.dll") 2>&1 | ForEach-Object { $_.ToString() })
            $rejectedExitCode = $LASTEXITCODE
        }
        finally { $ErrorActionPreference = $previousPreference }
        if ($rejectedExitCode -eq 0 -or ($rejected -join "`n") -notmatch 'Dynamic code is disabled') {
            throw "$name should retain the compatibility-only path."
        }
        $compatAssembly = Join-Path $tempRoot "$name.compat.dll"
        & dotnet $compiler --backend mlir $source $compatAssembly
        if ($LASTEXITCODE -ne 0) { throw "The compatibility path failed for $name." }
        $nodeDirectory = Join-Path $tempRoot "$name-node"
        New-Item -ItemType Directory -Path $nodeDirectory | Out-Null
        & tsc --strict --target ES2022 --module ES2022 --outDir $nodeDirectory $source
        if ($LASTEXITCODE -ne 0) { throw "TypeScript failed to compile $name." }
        $node = @(& node (Join-Path $nodeDirectory "$name.js") 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0) { throw "Node failed to run $name." }
        $compat = @(& dotnet exec --runtimeconfig $runtimeConfig $compatAssembly 2>&1 | ForEach-Object { $_.ToString() })
        if ($LASTEXITCODE -ne 0 -or ($compat -join "`n") -ne ($node -join "`n")) {
            throw "Compatibility output differed from Node for $name."
        }
        Write-Output "${name}: rejected by --no-dynamic; compatibility matches Node"
    }
    Write-Output 'visitor captured record list: paired MLIR and Node output match; typed row fields and shared mutation pass'
}
finally {
    Remove-Item -LiteralPath $tempRoot -Recurse -Force -ErrorAction SilentlyContinue
}
