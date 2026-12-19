param(
    [string]$MlirSdk,
    [string]$LlvmSdk,
    [string]$MlirConfigDirectory,
    [string]$Generator,
    [switch]$SkipNativeBuild
)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$build=Join-Path $root 'artifacts/mlir-native/build'
Push-Location $root
try {
    if(-not $SkipNativeBuild) {
        $options=@('-S','backend/mlir/native','-B',$build)
        if($Generator){$options+=@('-G',$Generator)}
        if($MlirConfigDirectory){$options+="-DMLIR_DIR=$MlirConfigDirectory"}
        if(-not $MlirSdk -and -not $MlirConfigDirectory -and (Test-Path 'artifacts/mlir-native/deps/mlir/Library')) {
            $MlirSdk=Join-Path $root 'artifacts/mlir-native/deps/mlir/Library'
            $LlvmSdk=Join-Path $root 'artifacts/mlir-native/deps/llvm/Library'
        }
        if($MlirSdk -or $LlvmSdk) {
            if(-not $MlirSdk -or -not $LlvmSdk){throw 'Supply both -MlirSdk and -LlvmSdk'}
            $options+=@("-DTSNET_MLIR_SDK=$MlirSdk","-DTSNET_LLVM_SDK=$LlvmSdk")
        }
        cmake @options
        if($LASTEXITCODE){throw 'MLIR bridge configuration failed (LLVM/MLIR 19.1.7 development libraries are required)'}
        cmake --build $build --config Release --parallel 2
        if($LASTEXITCODE){throw 'MLIR bridge build failed'}
    }
    $native=if($env:OS -eq 'Windows_NT') {
        Join-Path $build 'Release/tsnet_mlir.dll'
    } elseif(Test-Path (Join-Path $build 'libtsnet_mlir.dylib')) {
        Join-Path $build 'libtsnet_mlir.dylib'
    } else {
        Join-Path $build 'libtsnet_mlir.so'
    }
    if(-not (Test-Path -LiteralPath $native)){throw "Native library not found: $native"}
    dotnet build tests/mlir-bridge -c Release --nologo -v quiet -m:1 -p:UseSharedCompilation=false "-p:TsnetMlirNativeLibrary=$native"
    if($LASTEXITCODE){throw 'Managed MLIR bridge build failed'}
    dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll tests/mlir-bridge/fixtures artifacts/mlir-native/output
    if($LASTEXITCODE){throw 'MLIR bridge checks failed'}
} finally { Pop-Location }
