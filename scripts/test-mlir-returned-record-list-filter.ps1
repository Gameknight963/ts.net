param([switch]$SkipBuild)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if(-not $SkipBuild) {
        & "$PSScriptRoot/test-mlir-bridge.ps1"
        if($LASTEXITCODE){throw 'MLIR bridge build failed'}
        $native=Join-Path $root 'artifacts/mlir-native/build/Release/tsnet_mlir.dll'
        dotnet build compiler -c Release --nologo -v quiet "-p:TsnetMlirNativeLibrary=$native"
        if($LASTEXITCODE){throw 'Compiler build failed'}
        dotnet build runtime -c Release --nologo -v quiet
        if($LASTEXITCODE){throw 'Runtime build failed'}
    }

    $destination=Join-Path $root 'artifacts/mlir-native/returned-record-list-filter'
    [IO.Directory]::CreateDirectory($destination) | Out-Null
    $runtimeConfig='{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
    $positive='mlir-typed-union-record-list-field-filter-return'
    $positiveDir=Join-Path $destination $positive
    [IO.Directory]::CreateDirectory($positiveDir) | Out-Null
    $positiveSource="tests/$positive.ts"
    tsc.cmd $positiveSource --strict --target ES2022 --module commonjs --outDir "$positiveDir/node"
    if($LASTEXITCODE){throw 'Node compilation failed for the returned-list case'}
    $expected=(& node "$positiveDir/node/$positive.js") -join "`n"
    if($LASTEXITCODE){throw 'Node failed for the returned-list case'}

    foreach($mode in @('typed','default')) {
        $arguments=@('--backend','mlir','--emit-mlir',"$positiveDir/$mode.mlir")
        if($mode -eq 'typed'){$arguments+= '--no-dynamic'}
        $arguments+= @($positiveSource,"$positiveDir/$mode.dll")
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if($LASTEXITCODE){throw "$mode compilation failed for the returned-list case"}
    }
    $typed=[IO.File]::ReadAllText("$positiveDir/typed.mlir")
    if($typed -cne [IO.File]::ReadAllText("$positiveDir/default.mlir")){
        throw 'Default and typed-only compilation emitted different code'
    }
    if($typed -notmatch '!tsnet\.clr_record_list<' -or
        $typed -notmatch 'func.call @__tsnet_regexp_test\(' -or
        $typed.Contains('tsnet.make_function') -or $typed.Contains('func.call @__tsnet_call_function(') -or
        $typed.Contains('func.call @__tsnet_property_get(')){
        throw 'Expected typed returned rows and direct filter/predicate loops'
    }

    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $positiveDir -Force
    foreach($mode in @('typed','default')) {
        [IO.File]::WriteAllText("$positiveDir/$mode.runtimeconfig.json",$runtimeConfig)
        $actual=(& dotnet "$positiveDir/$mode.dll") -join "`n"
        if($LASTEXITCODE -or $actual -cne $expected){
            throw "$mode output differs from Node for the returned-list case`nExpected:`n$expected`nActual:`n$actual"
        }
    }

    $returnedUnion='mlir-typed-returned-union-list-filter'
    $returnedUnionDir=Join-Path $destination $returnedUnion
    [IO.Directory]::CreateDirectory($returnedUnionDir) | Out-Null
    $returnedUnionSource="tests/$returnedUnion.ts"
    tsc.cmd $returnedUnionSource --strict --target ES2022 --module commonjs --outDir "$returnedUnionDir/node"
    if($LASTEXITCODE){throw 'Node compilation failed for the returned union-list case'}
    $returnedUnionExpected=(& node "$returnedUnionDir/node/$returnedUnion.js") -join "`n"
    if($LASTEXITCODE){throw 'Node failed for the returned union-list case'}
    foreach($mode in @('typed','default')) {
        $arguments=@('--backend','mlir','--emit-mlir',"$returnedUnionDir/$mode.mlir")
        if($mode -eq 'typed'){$arguments+= '--no-dynamic'}
        $arguments+= @($returnedUnionSource,"$returnedUnionDir/$mode.dll")
        & dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if($LASTEXITCODE){throw "$mode compilation failed for the returned union-list case"}
    }
    $returnedUnionTyped=[IO.File]::ReadAllText("$returnedUnionDir/typed.mlir")
    if($returnedUnionTyped -cne [IO.File]::ReadAllText("$returnedUnionDir/default.mlir")){
        throw 'Default and typed-only compilation emitted different code for the returned union-list case'
    }
    if($returnedUnionTyped -notmatch '!tsnet\.clr_record_list<' -or
        $returnedUnionTyped -notmatch '"tsnet\.clr_record_read"' -or
        $returnedUnionTyped.Contains('tsnet.make_function') -or
        $returnedUnionTyped.Contains('func.call @__tsnet_call_function(')){
        throw 'Expected typed returned union rows and a direct filter predicate'
    }
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $returnedUnionDir -Force
    foreach($mode in @('typed','default')) {
        [IO.File]::WriteAllText("$returnedUnionDir/$mode.runtimeconfig.json",$runtimeConfig)
        $actual=(& dotnet "$returnedUnionDir/$mode.dll") -join "`n"
        if($LASTEXITCODE -or $actual -cne $returnedUnionExpected){
            throw "$mode output differs from Node for the returned union-list case`nExpected:`n$returnedUnionExpected`nActual:`n$actual"
        }
    }

    $open='mlir-typed-union-record-list-field-filter-open'
    $openDir=Join-Path $destination $open
    [IO.Directory]::CreateDirectory($openDir) | Out-Null
    $openSource="tests/$open.ts"
    tsc.cmd $openSource --strict --target ES2022 --module commonjs --outDir "$openDir/node"
    if($LASTEXITCODE){throw 'Node compilation failed for the open-list control'}
    $openExpected=(& node "$openDir/node/$open.js") -join "`n"
    if($LASTEXITCODE){throw 'Node failed for the open-list control'}
    $previous=$ErrorActionPreference
    try {
        $ErrorActionPreference='Continue'
        $diagnostic=(& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic $openSource "$openDir/Rejected.dll" 2>&1) -join "`n"
        $status=$LASTEXITCODE
    } finally { $ErrorActionPreference=$previous }
    if($status -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled'){
        throw 'The open-list control should be rejected in typed-only mode'
    }
    & dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir "$openDir/default.mlir" $openSource "$openDir/Default.dll"
    if($LASTEXITCODE){throw 'Compatibility compilation failed for the open-list control'}
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $openDir -Force
    [IO.File]::WriteAllText("$openDir/Default.runtimeconfig.json",$runtimeConfig)
    $openActual=(& dotnet "$openDir/Default.dll") -join "`n"
    if($LASTEXITCODE -or $openActual -cne $openExpected){
        throw "Compatibility output differs from Node for the open-list control`nExpected:`n$openExpected`nActual:`n$openActual"
    }
} finally { Pop-Location }
