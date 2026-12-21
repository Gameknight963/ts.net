param([switch]$SkipBuild)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if(-not $SkipBuild) {
        dotnet build compiler -c Release --nologo -v quiet
        if($LASTEXITCODE){throw 'Compiler build failed'}
        dotnet build runtime -c Release --nologo -v quiet
        if($LASTEXITCODE){throw 'Runtime build failed'}
    }
    $destination=Join-Path $root 'artifacts/mlir-native/closed-scalar-assertions'
    [IO.Directory]::CreateDirectory($destination) | Out-Null
    $runtimeConfig='{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}'
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $destination -Force

    $safe='mlir-closed-scalar-assertion-safe'
    $safeDir=Join-Path $destination $safe
    [IO.Directory]::CreateDirectory($safeDir) | Out-Null
    tsc.cmd "tests/$safe.ts" --strict --target ES2022 --module commonjs --outDir "$safeDir/node"
    if($LASTEXITCODE){throw 'Node compilation failed for the safe assertion'}
    $safeExpected=(& node "$safeDir/node/$safe.js") -join "`n"
    if($LASTEXITCODE){throw 'Node failed for the safe assertion'}
    foreach($mode in @('typed','default')) {
        $arguments=@('--backend','mlir','--emit-mlir',"$safeDir/$mode.mlir")
        if($mode -eq 'typed'){$arguments+= '--no-dynamic'}
        $arguments+= @("tests/$safe.ts", "$safeDir/$mode.dll")
        dotnet compiler/bin/Release/net10.0/tsnetc.dll @arguments
        if($LASTEXITCODE){throw "$mode compilation failed for a definitely defined assertion"}
        $runtimePath="$safeDir/$mode.runtimeconfig.json"
        [IO.File]::WriteAllText($runtimePath,$runtimeConfig)
        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $safeDir -Force
        $actual=(& dotnet "$safeDir/$mode.dll") -join "`n"
        if($LASTEXITCODE -or $actual -cne $safeExpected){throw "$mode output differs from Node for a definitely defined assertion"}
    }
    if([IO.File]::ReadAllText("$safeDir/typed.mlir") -cne [IO.File]::ReadAllText("$safeDir/default.mlir")) {
        throw 'Default and no-dynamic emitted different code for a definitely defined assertion'
    }

    $unsafe='mlir-closed-scalar-assertion-undefined'
    $unsafeDir=Join-Path $destination $unsafe
    [IO.Directory]::CreateDirectory($unsafeDir) | Out-Null
    tsc.cmd "tests/$unsafe.ts" --strict --target ES2022 --module commonjs --outDir "$unsafeDir/node"
    if($LASTEXITCODE){throw 'Node compilation failed for the possibly undefined assertion'}
    $unsafeExpected=(& node "$unsafeDir/node/$unsafe.js") -join "`n"
    if($LASTEXITCODE){throw 'Node failed for the possibly undefined assertion'}
    dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir "$unsafeDir/default.mlir" "tests/$unsafe.ts" "$unsafeDir/default.dll"
    if($LASTEXITCODE){throw 'Compatibility compilation failed for the possibly undefined assertion'}
    [IO.File]::WriteAllText("$unsafeDir/default.runtimeconfig.json",$runtimeConfig)
    Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $unsafeDir -Force
    $actual=(& dotnet "$unsafeDir/default.dll") -join "`n"
    if($LASTEXITCODE -or $actual -cne $unsafeExpected){throw 'Compatibility mode changed the erased assertion result'}

    $sentinel='keep previous outputs'
    [IO.File]::WriteAllText("$unsafeDir/rejected.dll",$sentinel)
    [IO.File]::WriteAllText("$unsafeDir/rejected.mlir",$sentinel)
    $previous=$ErrorActionPreference
    try {
        $ErrorActionPreference='Continue'
        $diagnostic=(& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic --emit-mlir "$unsafeDir/rejected.mlir" "tests/$unsafe.ts" "$unsafeDir/rejected.dll" 2>&1) -join "`n"
        if($LASTEXITCODE -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
            throw 'The possibly undefined assertion should not authorize scalar specialization'
        }
    } finally {$ErrorActionPreference=$previous}
    if([IO.File]::ReadAllText("$unsafeDir/rejected.dll") -cne $sentinel -or
        [IO.File]::ReadAllText("$unsafeDir/rejected.mlir") -cne $sentinel) {
        throw 'Typed rejection overwrote an existing output'
    }

    $defaulted='mlir-closed-scalar-assertion-default'
    $defaultedDir=Join-Path $destination $defaulted
    [IO.Directory]::CreateDirectory($defaultedDir) | Out-Null
    tsc.cmd "tests/$defaulted.ts" --strict --target ES2022 --module commonjs --outDir "$defaultedDir/node"
    if($LASTEXITCODE){throw 'Node compilation failed for the unsafe default assertion'}
    $defaultedExpected=(& node "$defaultedDir/node/$defaulted.js") -join "`n"
    if($LASTEXITCODE -or $defaultedExpected -cne 'undefined') {
        throw 'Node did not preserve the erased default assertion'
    }
    [IO.File]::WriteAllText("$defaultedDir/rejected.dll",$sentinel)
    [IO.File]::WriteAllText("$defaultedDir/rejected.mlir",$sentinel)
    try {
        $ErrorActionPreference='Continue'
        $diagnostic=(& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --no-dynamic --emit-mlir "$defaultedDir/rejected.mlir" "tests/$defaulted.ts" "$defaultedDir/rejected.dll" 2>&1) -join "`n"
        if($LASTEXITCODE -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled') {
            throw 'An unsafe default should not authorize scalar specialization'
        }
    } finally {$ErrorActionPreference=$previous}
    if([IO.File]::ReadAllText("$defaultedDir/rejected.dll") -cne $sentinel -or
        [IO.File]::ReadAllText("$defaultedDir/rejected.mlir") -cne $sentinel) {
        throw 'Typed rejection overwrote an existing default assertion output'
    }
    'PASS closed scalar assertions'
} finally {Pop-Location}
