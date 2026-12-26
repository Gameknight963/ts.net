param([switch]$SkipBuild)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    $native=Join-Path $root 'artifacts/mlir-native/build/Release/tsnet_mlir.dll'
    if(-not $SkipBuild) {
        & "$PSScriptRoot/test-mlir-bridge.ps1"
        dotnet build compiler -c Release --nologo -v quiet -p:UseSharedCompilation=false "-p:TsnetMlirNativeLibrary=$native"
        if($LASTEXITCODE){throw 'Compiler build failed'}
        dotnet build runtime -c Release --nologo -v quiet -p:UseSharedCompilation=false
        if($LASTEXITCODE){throw 'Runtime build failed'}
    }
    $installedNative=Join-Path $root 'compiler/bin/Release/net10.0/tsnet_mlir.dll'
    if(-not (Test-Path -LiteralPath $installedNative) -or
        (Get-FileHash -LiteralPath $native).Hash -ne (Get-FileHash -LiteralPath $installedNative).Hash) {
        Copy-Item -LiteralPath $native -Destination $installedNative -Force
    }
    $destination=Join-Path $root 'artifacts/mlir-native/frontend'
    [IO.Directory]::CreateDirectory($destination) | Out-Null
    foreach($fixture in @('mlir-numeric','mlir-numeric-edge','mlir-strings','mlir-number-operators','mlir-unary-coercions','ambient-globals','typed-number-stores','array-number-writes','mlir-values','mlir-value-operators','mlir-nullable-numbers','mlir-switch','mlir-optional-primitives','mlir-arrays','mlir-string-fallback','mlir-string-proof-fallback','mlir-parameters','mlir-parameter-strings','mlir-parameter-boundaries','mlir-objects','mlir-scalar-spreads','mlir-keycount-loops','mlir-number-pair-callbacks','mlir-constant-capture-arguments','mlir-unary-array-callbacks','mlir-unary-array-predicates','mlir-packed-numeric-pairs','mlir-string-record-reads','mlir-index-moves','mlir-builtins','mlir-runtime-jobs','mlir-builtin-writes','mlir-builtin-constructor-writes','mlir-generics-assertions','mlir-generic-strings','mlir-assertion-boundaries','mlir-var','mlir-var-strings','mlir-enums','mlir-function-values','mlir-function-strings','mlir-closures','mlir-globals','mlir-arrow-captures','mlir-captured-strings','mlir-closure-boundaries','mlir-namespaces','mlir-receivers','mlir-function-constructors','mlir-direct-arguments','mlir-classes','mlir-class-fields','mlir-class-string-writes','mlir-literal-records','mlir-class-reference-fields','mlir-infinite-loop-returns','mlir-named-properties','mlir-two-argument-functions','mlir-value-argument-functions','mlir-class-order','mlir-class-descriptors','mlir-class-boundaries','mlir-any-conversions','mlir-any-boundaries','mlir-compatibility-boolean-arguments','mlir-private','mlir-auto-accessors','mlir-private-boundaries','mlir-exceptions','mlir-exception-scalars','mlir-iteration','mlir-iterator-close','mlir-iteration-numbers','mlir-destructuring','mlir-destructuring-parameters','mlir-destructuring-order','mlir-optional-chains','mlir-optional-scalars','mlir-delete','mlir-async','mlir-async-control','mlir-async-boundaries','async-functions','async-binding-initialization','async-numeric-arguments','custom-async-iterables','mlir-generators','mlir-async-generators','generators','async-generators','generator-control-flow','generator-continuation-scopes','generator-iteration-results','async-context-reuse','csharp-backend-async','async-iterator-next','mlir-using','mlir-await-using','mlir-suspended-private','mlir-logical-assignment-strings','mlir-logical-assignment','decorators','decorator-order','decorator-context','decorator-private','mlir-decorator-initializers','tagged-templates','mlir-tagged-async','mlir-call-arity','mlir-one-argument-calls','array-push-single-argument','array-copy-within','regexp-result-arrays','mlir-regexp-match-views','mlir-typed-imported-regexp-class-store','mlir-typed-regexp-record-predicate','mlir-typed-class-constructor-reference','mlir-typed-class-constructor-reference-missing-branch','mlir-typed-class-constructor-reference-read-before-write','mlir-typed-class-constructor-reference-escape','mlir-typed-class-uninitialized-record-field','mlir-typed-regexp-callback-results','mlir-call-arguments','mlir-number0-functions','mlir-number-argument-functions','mlir-typed-forwarded-list-helper-chain','mlir-typed-forwarded-list-helper-chain-reassigned','mlir-typed-forwarded-list-helper-chain-incompatible','mlir-body-cache','mlir-numeric-properties','mlir-numeric-property-boundaries','mlir-numeric-stores','mlir-numeric-store-boundaries','stack-location-initializers','stack-locations','stack-function-names','stack-location-inlined','stack-location-native-errors','stack-location-classes','stack-location-unicode','mlir-loop-return-values','mlir-loop-record-reads','mlir-promise-append-loops','guarded-array-push-fallbacks','guarded-string-constructor-appends','mlir-null-string-assertions','direct-class-construction','class-field-state-isolation','supplied-constructor-defaults','mlir-string-length-values','date-json-null','mlir-string-null-results','mlir-string-null-adapters','mlir-string-null-inline','mlir-string-adapter-proof','mlir-numeric-keys','mlir-byte-array-reads','mlir-numeric-calls','await-expressions','mlir-await-spread','await-loops','mlir-await-loop-tdz','long-arithmetic-chains','mlir-binary-order','local-array-values','mlir-self-initializers','class-initializer-arguments','using-declarations','using-for','using-for-of','await-using','disposable-stacks','async-disposable-stacks','using-namespaces','async-generator-control-flow','mlir-typed-void-fallthrough','mlir-shape-callback-signatures','mlir-typed-callback-void-return-compat','mlir-typed-callback-void-mixed-results','mlir-nested-typed-callback-record-state','mlir-captured-supplied-list-escape')) {
        $directory=Join-Path $destination $fixture
        [IO.Directory]::CreateDirectory($directory) | Out-Null
        $referenceOptions=@(); $nodeOptions=@()
        if($fixture.StartsWith('stack-location') -or $fixture -eq 'mlir-number-pair-callbacks') { $referenceOptions=@('--sourceMap'); $nodeOptions=@('--enable-source-maps') }
        tsc.cmd "tests/$fixture.ts" --strict --target ES2022 --module commonjs --lib ESNext,DOM --outDir "$directory/node" @referenceOptions
        if($LASTEXITCODE){throw "Node compilation failed: $fixture"}
        $expected=(& node @nodeOptions "$directory/node/$fixture.js") -join "`n"
        if($LASTEXITCODE){throw "Node failed: $fixture"}
        dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir "$directory/input.mlir" "tests/$fixture.ts" "$directory/App.dll"
        if($LASTEXITCODE){throw "MLIR compilation failed: $fixture"}
        $usedFallback=([IO.File]::ReadAllText("$directory/input.mlir")).StartsWith('// General string storage fallback:')
        if($usedFallback -ne ($fixture -in @('mlir-string-record-reads','mlir-index-moves','mlir-builtins','mlir-number-pair-callbacks','mlir-promise-append-loops','guarded-string-constructor-appends','stack-locations','stack-function-names','stack-location-inlined','stack-location-native-errors','stack-location-classes','mlir-null-string-assertions','direct-class-construction','class-field-state-isolation','supplied-constructor-defaults','mlir-arrays','mlir-receivers','mlir-classes','mlir-class-fields','mlir-class-string-writes','mlir-literal-records','mlir-unary-coercions','ambient-globals','mlir-class-boundaries','mlir-optional-chains','async-generators','mlir-logical-assignment','decorator-private','date-json-null','mlir-string-null-results','local-array-values','long-arithmetic-chains','await-loops','await-expressions','mlir-string-fallback','mlir-parameter-strings','mlir-generic-strings','mlir-assertion-boundaries','mlir-var-strings','mlir-function-strings','mlir-captured-strings','mlir-class-order','mlir-private','mlir-auto-accessors','mlir-exceptions','mlir-iteration','mlir-iterator-close','async-numeric-arguments','custom-async-iterables','mlir-async-generators','generators','generator-control-flow','async-context-reuse','csharp-backend-async','async-iterator-next','mlir-using','mlir-await-using','mlir-suspended-private','mlir-logical-assignment-strings','decorators','decorator-order','decorator-context','mlir-decorator-initializers','tagged-templates','mlir-tagged-async','mlir-call-arity','array-push-single-argument','array-copy-within','array-number-writes','mlir-regexp-match-views','mlir-number-argument-functions','using-declarations','using-for','using-for-of','await-using','using-namespaces','async-generator-control-flow'))){throw "Unexpected string storage mode: $fixture"}
        if($fixture -in @('mlir-string-adapter-proof','mlir-string-proof-fallback') -and [IO.File]::ReadAllText("$directory/input.mlir") -notmatch '(?m)^  func.func @kind_f\d+\([^\r\n]+: !tsnet.optional_string\) -> !tsnet.optional_string'){throw 'Expected a typed signature for the possibly undefined string'}
        if($fixture -eq 'mlir-scalar-spreads') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --optimize "$directory/input.mlir" "$directory/optimized.mlir"
            if($LASTEXITCODE){throw 'Failed to inspect scalar spread optimization'}
            $optimized=[IO.File]::ReadAllText("$directory/optimized.mlir")
            foreach($name in @('sumCopies','snapshotTwice','overwrittenWrite','conditionalWrite','escapingCopy','inheritedSetter')){
                $body=[regex]::Match($optimized,"(?ms)^  func.func (?:private )?@${name}_f\d+\(.*?^  \}").Value
                $expectSpread=$name -in @('conditionalWrite','escapingCopy','inheritedSetter')
                if(!$body -or $body.Contains('call @__tsnet_object_spread(') -ne $expectSpread){
                    throw "Unexpected spread lowering in $name"
                }
            }
        }
        if($fixture -eq 'mlir-keycount-loops') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --optimize "$directory/input.mlir" "$directory/optimized.mlir"
            if($LASTEXITCODE){throw 'Failed to inspect guarded key counting'}
            $optimized=[IO.File]::ReadAllText("$directory/optimized.mlir")
            $safe=[regex]::Match($optimized,'(?ms)^  func.func (?:private )?@countKeys_f\d+\(.*?^  \}').Value
            $changing=[regex]::Match($optimized,'(?ms)^  func.func (?:private )?@changingCount_f\d+\(.*?^  \}').Value
            if(!$safe.Contains('call @__tsnet_probe_object_keys_length(') -or !$safe.Contains('call @__tsnet_call_argument(') -or
                !$changing -or $changing.Contains('call @__tsnet_probe_object_keys_length(')){
                throw 'Expected an invariant key count with the original call on a guard miss'
            }
        }
        if($fixture -eq 'mlir-number-pair-callbacks') {
            $ir=[IO.File]::ReadAllText("$directory/input.mlir")
            foreach($name in @('add','subtract','nullable','observesArguments','observesReceiver','defaults')) {
                $creation=[regex]::Match($ir,"(?m)^.*tsnet.make_function.*callee = @${name}_f\d+_adapter,.*$").Value
                $expectedAdapter=$name -in @('add','subtract','nullable')
                if(!$creation -or $creation.Contains('number_pair_callee = ') -ne $expectedAdapter){
                    throw "Unexpected numeric pair adapter for $name"
                }
            }
        }
        if($fixture -eq 'mlir-constant-capture-arguments') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --optimize "$directory/input.mlir" "$directory/optimized.mlir"
            if($LASTEXITCODE){throw 'Failed to inspect captured integer arguments'}
            $ir=[IO.File]::ReadAllText("$directory/optimized.mlir")
            foreach($name in @('maskedSum','changingMask','beforeInitialization')) {
                $body=[regex]::Match($ir,"(?ms)^  func.func (?:private )?@${name}_f\d+\(.*?^  \}").Value
                if(!$body -or ($body -match 'call @\w+_const_args\(') -ne ($name -eq 'maskedSum')){
                    throw "Unexpected immutable capture forwarding in $name"
                }
            }
        }
        if($fixture -eq 'mlir-unary-array-callbacks') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-unary-array-callbacks "$directory/App.dll"
            if($LASTEXITCODE){throw 'Unary callback capability check failed'}
            $ir=[IO.File]::ReadAllText("$directory/input.mlir")
            foreach($name in @('twice','identity','mutate','missing','countArguments','multiplier','fallback')) {
                $creation=[regex]::Match($ir,"(?m)^.*tsnet.make_function.*callee = @${name}_f\d+_adapter,.*$").Value
                $arrayAdapter=$name -in @('twice','identity','mutate','missing')
                if(!$creation -or $creation.Contains('number1_array = true') -ne $arrayAdapter){
                    throw "Unexpected unary numeric callback adapter for $name"
                }
            }
        }
        if($fixture -eq 'mlir-unary-array-predicates') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-unary-array-predicates "$directory/App.dll"
            if($LASTEXITCODE){throw 'Unary predicate capability check failed'}
            $ir=[IO.File]::ReadAllText("$directory/input.mlir")
            foreach($name in @('positive','mutates','marker','maybe','withArguments','withReceiver','defaulted')) {
                $creation=[regex]::Match($ir,"(?m)^.*tsnet.make_function.*callee = @${name}_f\d+_adapter,.*$").Value
                $arrayAdapter=$name -in @('positive','mutates','marker','maybe')
                if(!$creation -or $creation.Contains('number1_array = true') -ne $arrayAdapter){
                    throw "Unexpected array predicate adapter for $name"
                }
            }
        }
        if($fixture -eq 'mlir-packed-numeric-pairs') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-packed-numeric-pairs "$directory/App.dll"
            if($LASTEXITCODE){throw 'Packed numeric pair check failed'}
        }
        if($fixture -eq 'mlir-string-record-reads') {
            $ir=[IO.File]::ReadAllText("$directory/input.mlir")
            $read=[regex]::Match($ir,'(?ms)^  func.func (?:private )?@read_f\d+\(.*?^  \}').Value
            $narrowed=[regex]::Match($ir,'(?ms)^  func.func (?:private )?@narrowed_f\d+\(.*?^  \}').Value
            $optional=[regex]::Match($ir,'(?ms)^  func.func (?:private )?@optional_f\d+\(.*?^  \}').Value
            if(!$read.Contains('call @__tsnet_record_field(') -or !$narrowed.Contains('call @__tsnet_record_field(') -or !$optional.Contains('call @__tsnet_index_get(')){
                throw 'Expected field hints for required and narrowed properties and ordinary lookup for the optional property'
            }
        }
        if($fixture -eq 'mlir-index-moves') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --optimize "$directory/input.mlir" "$directory/optimized.mlir"
            if($LASTEXITCODE){throw 'Failed to inspect typed array moves'}
            $ir=[IO.File]::ReadAllText("$directory/optimized.mlir")
            foreach($name in @('move','changedValue')) {
                $body=[regex]::Match($ir,"(?ms)^  func.func (?:private )?@${name}_f\d+\(.*?^  \}").Value
                if(!$body.Contains('call @__tsnet_index_get_number(') -or
                    $body.Contains('call @__tsnet_try_move_number_index(') -ne ($name -eq 'move')){
                    throw "Unexpected typed array move or fallback in $name"
                }
            }
        }
        if($fixture -eq 'mlir-binary-order') {
            $condition=[regex]::Match([IO.File]::ReadAllText("$directory/input.mlir"),
                '(?ms)^  func.func (?:private )?@countConditions_f\d+\(.*?^  \}').Value
            if(!$condition -or $condition.Contains('call @__tsnet_truthy(') -or $condition.Contains('call @__tsnet_box_number(')){
                throw 'Expected numeric and boolean conditions without boxing'
            }
        }
        if($fixture -eq 'mlir-builtins') {
            $inputMlir=[IO.File]::ReadAllText("$directory/input.mlir")
            $pair=[regex]::Match($inputMlir,'(?ms)^  func.func (?:private )?@minPair_f\d+\(.*?^  \}').Value
            $mixed=[regex]::Match($inputMlir,'(?ms)^  func.func (?:private )?@minMixed_f\d+\(.*?^  \}').Value
            if(!$pair.Contains('call @__tsnet_call_number_pair(') -or !$mixed.Contains('call @__tsnet_call_value_number(')){
                throw 'Expected numeric-pair and mixed-argument built-in calls'
            }
        }
        if($fixture -eq 'mlir-builtin-writes') {
            $inputMlir=[IO.File]::ReadAllText("$directory/input.mlir")
            if(!$inputMlir.Contains('call @__tsnet_builtin_by_id(') -or !$inputMlir.Contains('call @__tsnet_builtin(')){
                throw 'Expected built-in IDs and a name-based fallback'
            }
        }
        if($fixture -eq 'mlir-loop-record-reads') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --optimize "$directory/input.mlir" "$directory/optimized.mlir"
            if($LASTEXITCODE){throw 'Failed to inspect optimized record reads'}
            $optimized=[IO.File]::ReadAllText("$directory/optimized.mlir")
            $read=[regex]::Match($optimized,'(?ms)^  func.func @sumRead_f\d+\(.*?^  \}').Value
            $writes=[regex]::Match($optimized,'(?ms)^  func.func @sumWithWrites_f\d+\(.*?^  \}').Value
            if(!$read.Contains('"tsnet.record_number_probe"') -or !$read.Contains('"tsnet.record_number_read"') -or
                !$writes.Contains('"tsnet.record_number_read"') -or $writes.Contains('"tsnet.record_number_probe"')){
                throw 'Expected an own-field probe only in the read-only loop'
            }
        }
        if($fixture -eq 'typed-number-stores') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --optimize "$directory/input.mlir" "$directory/optimized.mlir"
            if($LASTEXITCODE){throw 'Failed to inspect optimized typed stores'}
            $optimized=[IO.File]::ReadAllText("$directory/optimized.mlir")
            $writes=[regex]::Match($optimized,'(?ms)^  func.func @writeThree_f\d+\(.*?^  \}').Value
            $detaches=[regex]::Match($optimized,'(?ms)^  func.func @writeUntilDetached_f\d+\(.*?^  \}').Value
            $copy=[regex]::Match($optimized,'(?ms)^  func.func @copyByteRange_f\d+\(.*?^  \}').Value
            $prefix=[regex]::Match($optimized,'(?ms)^  func.func @bytePrefixLength_f\d+\(.*?^  \}').Value
            if(!$writes.Contains('call @__tsnet_write_int32_buffer(') -or !$writes.Contains('call @__tsnet_index_set_number_key(') -or
                !$detaches.Contains('call @__tsnet_index_set_number_key(') -or $detaches.Contains('call @__tsnet_write_int32_buffer(')){
                throw 'Expected a guarded store loop and an ordinary loop around the detach callback'
            }
            if(!$copy.Contains('call @__tsnet_try_forward_byte_copy(') -or
                !$copy.Contains('call @__tsnet_index_get_number(') -or !$copy.Contains('call @__tsnet_index_set_number_key(') -or
                !$optimized.Contains('call @__tsnet_try_frame_forward_byte_copy(')){
                throw 'Expected a forward byte copy with an ordinary loop fallback'
            }
            if(!$prefix.Contains('call @__tsnet_byte_prefix(') -or
                ([regex]::Matches($prefix,'call @__tsnet_index_get_number\(')).Count -ne 2){
                throw 'Expected a guarded byte prefix and two numeric reads on the fallback path'
            }
            if(!$optimized.Contains('call @__tsnet_byte_window_position(') -or
                !$optimized.Contains('call @__tsnet_read_byte_at(')){
                throw 'Expected direct reads from a checked byte window'
            }
            $unusedIncrement=[regex]::Match($optimized,'(?ms)^  func.func @incrementWord_f\d+\(.*?^  \}').Value
            $usedIncrement=[regex]::Match($optimized,'(?ms)^  func.func @incrementWordAndRead_f\d+\(.*?^  \}').Value
            $effectfulIncrement=[regex]::Match($optimized,'(?ms)^  func.func @incrementWordAfterCall_f\d+\(.*?^  \}').Value
            $combined='call @__tsnet_increment_number_index('
            if(!$unusedIncrement.Contains($combined) -or !$usedIncrement -or $usedIncrement.Contains($combined) -or
                !$effectfulIncrement -or $effectfulIncrement.Contains($combined)){
                throw 'Expected to combine only the unused increment without an intervening call'
            }
        }
        if($fixture -eq 'array-number-writes') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --optimize "$directory/input.mlir" "$directory/optimized.mlir"
            if($LASTEXITCODE){throw 'Failed to inspect optimized ordinary array stores'}
            $optimized=[IO.File]::ReadAllText("$directory/optimized.mlir")
            $packed=[regex]::Match($optimized,'(?ms)^  func.func @fillExistingNumbers_f\d+\(.*?^  \}').Value
            if(!$packed.Contains('call @__tsnet_probe_packed_number_write(') -or
                !$packed.Contains('call @__tsnet_canonical_number(') -or !$packed.Contains('memref.store ') -or
                !$packed.Contains('call @__tsnet_index_set_number_key(')){
                throw 'Expected packed numeric array writes with an ordinary fallback'
            }
        }
        if($fixture -eq 'mlir-two-argument-functions') {
            $ir=[IO.File]::ReadAllText("$directory/input.mlir")
            if(-not $ir.Contains('value_number2_callee = ') -or -not $ir.Contains('func.call @__tsnet_call_value_number(')) {
                throw 'Expected typed two-argument functions and calls'
            }
        }
        if($fixture -eq 'mlir-value-argument-functions' -and -not ([IO.File]::ReadAllText("$directory/input.mlir")).Contains('value1_callee = ')) {
            throw 'Expected single-value function adapters'
        }
        if($fixture -eq 'mlir-class-fields') {
            $ir=[IO.File]::ReadAllText("$directory/input.mlir")
            if(-not $ir.Contains('func.call @__tsnet_create_class_fields(') -or -not $ir.Contains('func.call @__tsnet_create_class(')) {
                throw 'Expected both scalar class storage and ordinary class fallback'
            }
        }
        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}' | Set-Content "$directory/App.runtimeconfig.json"
        $actual=(& dotnet "$directory/App.dll") -join "`n"
        if($LASTEXITCODE -or $actual -cne $expected){throw "Output mismatch: $fixture`nActual:`n$actual`nNode:`n$expected"}
        $actual | Set-Content "$directory/output.txt" -Encoding UTF8
        if($fixture -eq 'mlir-optional-primitives') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-defined-loop "$directory/input.mlir" typedLoop
            if($LASTEXITCODE){throw 'Defined scalar loop retained optional wrappers'}
        }
        if($fixture -eq 'mlir-parameter-boundaries') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-parameters "$directory/App.dll"
            if($LASTEXITCODE){throw 'Parameter boundary checks failed'}
        }
        if($fixture -eq 'mlir-assertion-boundaries') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-assertions "$directory/App.dll"
            if($LASTEXITCODE){throw 'Assertion boundary checks failed'}
        }
        if($fixture -eq 'mlir-closure-boundaries') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-capture-boundaries "$directory/App.dll"
            if($LASTEXITCODE){throw 'Capture boundary checks failed'}
        }
        if($fixture -eq 'mlir-class-boundaries') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-classes "$directory/App.dll"
            if($LASTEXITCODE){throw 'Class boundary checks failed'}
        }
        if($fixture -eq 'mlir-any-boundaries') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-any "$directory/App.dll"
            if($LASTEXITCODE){throw 'Any boundary checks failed'}
        }
        if($fixture -eq 'mlir-numeric-properties' -and -not ([IO.File]::ReadAllText("$directory/input.mlir")).Contains('func.call @__tsnet_property_get_number(')) {
            throw 'Numeric property reads did not use the numeric ABI'
        }
        if($fixture -eq 'mlir-numeric-calls') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --optimize "$directory/input.mlir" "$directory/optimized.mlir"
            if($LASTEXITCODE){throw 'Failed to inspect captured number reads'}
            $optimized=[IO.File]::ReadAllText("$directory/optimized.mlir")
            $sum=[regex]::Match($optimized,'(?ms)^  func.func @sumFrame_f\d+\(.*?^  \}').Value
            $writes=[regex]::Match($optimized,'(?ms)^  func.func @sumChangingFrame_f\d+\(.*?^  \}').Value
            if([regex]::Matches($sum,'call @__tsnet_frame_probe_read_number\(').Count -ne 1 -or
                !$sum.Contains('call @__tsnet_frame_read_number_slot(') -or
                !$writes -or $writes.Contains('call @__tsnet_frame_probe_read_number(')){
                throw 'Expected one probe and a fallback only for the read-only captured number loop'
            }
        }
        if($fixture -eq 'mlir-byte-array-reads') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --optimize "$directory/input.mlir" "$directory/optimized.mlir"
            if($LASTEXITCODE){throw 'Failed to inspect optimized byte reads'}
            $optimized=[IO.File]::ReadAllText("$directory/optimized.mlir")
            $read=[regex]::Match($optimized,'(?ms)^  func.func @read_f\d+\(.*?^  \}').Value
            $effect=[regex]::Match($optimized,'(?ms)^  func.func @readWithEffect_f\d+\(.*?^  \}').Value
            if([regex]::Matches($read,'call @__tsnet_probe_byte_read_buffer').Count -ne 1 -or
                [regex]::Matches($read,'call @__tsnet_byte_window_position\(').Count -ne 1 -or
                [regex]::Matches($read,'call @__tsnet_read_byte_at\(').Count -ne 3 -or
                [regex]::Matches($read,'call @__tsnet_read_byte_number').Count -ne 3 -or
                [regex]::Matches($read,'call @__tsnet_index_get_number\(').Count -ne 3 -or
                !$effect -or $effect.Contains('call @__tsnet_probe_byte_read_buffer')) {
                throw 'Expected one buffer probe with direct byte reads and both fallback paths'
            }
        }
        if($fixture -eq 'mlir-regexp-match-views') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --optimize "$directory/input.mlir" "$directory/optimized.mlir"
            if($LASTEXITCODE){throw 'Failed to inspect optimized regex results'}
            $optimized=[IO.File]::ReadAllText("$directory/optimized.mlir")
            $score=[regex]::Match($optimized,'(?ms)^  func.func @score_f\d+\(.*?^  \}').Value
            $escape=[regex]::Match($optimized,'(?ms)^  func.func @escapeMatch_f\d+\(.*?^  \}').Value
            $delayed=[regex]::Match($optimized,'(?ms)^  func.func @delayed_f\d+\(.*?^  \}').Value
            if(!$score.Contains('call @__tsnet_regexp_match_view') -or
                !$score.Contains('call @__tsnet_regexp_capture_length') -or
                !$escape.Contains('call @__tsnet_call_argument') -or $escape.Contains('call @__tsnet_regexp_match_view') -or
                !$delayed.Contains('call @__tsnet_regexp_capture(') -or $delayed.Contains('call @__tsnet_regexp_capture_length')) {
                throw 'Expected match projections only for results that stay local'
            }
        }
        if($fixture -eq 'mlir-number-argument-functions') {
            $numericIr=[IO.File]::ReadAllText("$directory/input.mlir")
            if(-not $numericIr.Contains('number1_callee = @') -or -not $numericIr.Contains('func.call @__tsnet_construct_number1(')) {
                throw 'Expected numeric function and constructor entries'
            }
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --optimize "$directory/input.mlir" "$directory/optimized.mlir"
            if($LASTEXITCODE){throw 'Failed to inspect numeric calls'}
            $optimized=[IO.File]::ReadAllText("$directory/optimized.mlir")
            $local=[regex]::Match($optimized,'(?ms)^  func.func @callLocalNumeric_f\d+\(.*?^  \}').Value
            if($local -notmatch 'call @increment_f\d+_number1_adapter' -or $local -notmatch '"tsnet.invoke_number1"'){
                throw 'Expected direct calls only for receiver-independent numeric functions'
            }
        }
        if($fixture -eq 'mlir-number0-functions') {
            $numericIr=[IO.File]::ReadAllText("$directory/input.mlir")
            if(-not $numericIr.Contains('"tsnet.make_number0_function"(') -or
                -not $numericIr.Contains('func.call @__tsnet_method_number0(') -or
                -not $numericIr.Contains('func.call @__tsnet_function_number0(')) {
                throw 'Expected zero-parameter numeric functions and typed free/method calls'
            }
        }
        if($fixture -eq 'mlir-call-arguments') {
            $callIr=[IO.File]::ReadAllText("$directory/input.mlir")
            foreach($entry in @('__tsnet_function_packed_arguments','__tsnet_method_packed_arguments','__tsnet_construct_packed_arguments','__tsnet_log_packed_arguments','__tsnet_function_arguments')) {
                if(-not $callIr.Contains("func.call @$entry(")) { throw "Missing argument packing path: $entry" }
            }
        }
        if($fixture -eq 'mlir-numeric-keys' -and -not ([IO.File]::ReadAllText("$directory/input.mlir")).Contains('func.call @__tsnet_index_get_number_key(')) {
            throw 'Numeric index reads did not retain numeric keys'
        }
        if($fixture -eq 'mlir-numeric-property-boundaries') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-numeric-properties "$directory/App.dll"
            if($LASTEXITCODE){throw 'Numeric property boundary checks failed'}
        }
        if($fixture -eq 'mlir-numeric-stores') {
            $storeIr=[IO.File]::ReadAllText("$directory/input.mlir")
            if(-not $storeIr.Contains('func.call @__tsnet_index_set_number(') -or -not $storeIr.Contains('func.call @__tsnet_class_number_field(')) {
                throw 'Expected numeric assignment and field definition entries'
            }
        }
        if($fixture -eq 'mlir-numeric-store-boundaries') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-numeric-stores "$directory/App.dll"
            if($LASTEXITCODE){throw 'Numeric store boundary checks failed'}
        }
        if($fixture -eq 'mlir-private-boundaries') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-private "$directory/App.dll"
            if($LASTEXITCODE){throw 'Private boundary checks failed'}
        }
        if($fixture -eq 'mlir-async-boundaries') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-async "$directory/App.dll"
            if($LASTEXITCODE){throw 'Async boundary checks failed'}
        }
        Write-Host "PASS $fixture vs Node"
    }
    foreach($fixture in @('mlir-class-order','mlir-class-descriptors','mlir-private','mlir-auto-accessors','mlir-numeric-stores')) {
        $directory=Join-Path $destination "$fixture-assignment"
        [IO.Directory]::CreateDirectory($directory) | Out-Null
        $inputPath=Join-Path $root "tests/$fixture.ts"
        $project=Join-Path $directory 'tsconfig.json'
        $config=@{compilerOptions=@{strict=$true;target='ES2022';module='commonjs';useDefineForClassFields=$false;rootDir="$root/tests";outDir="$directory/node"};files=@($inputPath)} | ConvertTo-Json -Depth 4
        [IO.File]::WriteAllText($project,$config)
        tsc.cmd --project $project
        if($LASTEXITCODE){throw "Assignment-mode Node compilation failed: $fixture"}
        $expected=(& node "$directory/node/$fixture.js") -join "`n"
        if($LASTEXITCODE){throw "Assignment-mode Node failed: $fixture"}
        dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --project $project --emit-mlir "$directory/input.mlir" $inputPath "$directory/App.dll"
        if($LASTEXITCODE){throw "Assignment-mode MLIR compilation failed: $fixture"}
        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $directory -Force
        Copy-Item "$destination/mlir-classes/App.runtimeconfig.json" $directory -Force
        $actual=(& dotnet "$directory/App.dll") -join "`n"
        if($LASTEXITCODE -or $actual -cne $expected){throw "Assignment-mode output mismatch: $fixture`nActual:`n$actual`nNode:`n$expected"}
        $actual | Set-Content "$directory/output.txt" -Encoding UTF8
        Write-Host "PASS $fixture assignment-mode vs Node"
    }
    foreach($fixture in @('mlir-unary-coercions','ambient-globals','typed-number-stores','array-number-writes','mlir-scalar-spreads','mlir-keycount-loops','mlir-number-pair-callbacks','mlir-constant-capture-arguments','mlir-unary-array-callbacks','mlir-unary-array-predicates','mlir-packed-numeric-pairs','mlir-string-record-reads','mlir-index-moves','mlir-literal-records','mlir-class-reference-fields','mlir-class-string-writes','mlir-named-properties','mlir-two-argument-functions','mlir-value-argument-functions','mlir-exceptions','mlir-exception-scalars','mlir-iteration','mlir-iterator-close','mlir-iteration-numbers','mlir-destructuring','mlir-destructuring-parameters','mlir-destructuring-order','mlir-optional-chains','mlir-optional-scalars','mlir-delete','mlir-async','mlir-async-control','mlir-async-boundaries','async-functions','async-binding-initialization','async-numeric-arguments','custom-async-iterables','mlir-generators','mlir-async-generators','generators','async-generators','generator-control-flow','generator-continuation-scopes','generator-iteration-results','async-context-reuse','csharp-backend-async','async-iterator-next','mlir-using','mlir-await-using','mlir-suspended-private','mlir-logical-assignment-strings','mlir-logical-assignment','decorators','decorator-order','decorator-context','decorator-private','mlir-decorator-initializers','tagged-templates','mlir-tagged-async','mlir-call-arity','mlir-one-argument-calls','array-push-single-argument','array-copy-within','regexp-result-arrays','mlir-regexp-match-views','mlir-call-arguments','mlir-number0-functions','mlir-number-argument-functions','mlir-body-cache','mlir-numeric-properties','mlir-numeric-property-boundaries','mlir-numeric-stores','mlir-numeric-store-boundaries','stack-location-initializers','stack-locations','stack-function-names','stack-location-inlined','stack-location-native-errors','stack-location-classes','stack-location-unicode','mlir-loop-return-values','mlir-loop-record-reads','mlir-promise-append-loops','guarded-array-push-fallbacks','guarded-string-constructor-appends','mlir-null-string-assertions','direct-class-construction','class-field-state-isolation','supplied-constructor-defaults','mlir-string-length-values','date-json-null','mlir-string-null-results','mlir-string-null-adapters','mlir-string-null-inline','mlir-string-adapter-proof','mlir-numeric-keys','mlir-byte-array-reads','mlir-numeric-calls','await-expressions','mlir-await-spread','await-loops','mlir-await-loop-tdz','long-arithmetic-chains','mlir-binary-order','local-array-values','mlir-self-initializers','class-initializer-arguments','using-declarations','using-for','using-for-of','await-using','disposable-stacks','async-disposable-stacks','using-namespaces','async-generator-control-flow')) {
        $unoptimized=Join-Path $destination "$fixture-unoptimized"
        [IO.Directory]::CreateDirectory($unoptimized) | Out-Null
        dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --mlir-pipeline 'builtin.module()' --emit-mlir "$unoptimized/input.mlir" "tests/$fixture.ts" "$unoptimized/App.dll"
        if($LASTEXITCODE){throw "Unoptimized compilation failed: $fixture"}
        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll $unoptimized -Force
        Copy-Item "$destination/mlir-classes/App.runtimeconfig.json" $unoptimized -Force
        $actual=(& dotnet "$unoptimized/App.dll") -join "`n"
        $expected=([IO.File]::ReadAllText("$destination/$fixture/output.txt")).TrimEnd("`r","`n")
        if($LASTEXITCODE -or $actual -cne $expected){throw "Unoptimized output mismatch: $fixture"}
        $actual | Set-Content "$unoptimized/output.txt" -Encoding UTF8
        if($fixture -eq 'mlir-async-boundaries') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-async "$unoptimized/App.dll"
            if($LASTEXITCODE){throw 'Unoptimized async boundary checks failed'}
        }
        if($fixture -eq 'mlir-numeric-property-boundaries') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-numeric-properties "$unoptimized/App.dll"
            if($LASTEXITCODE){throw 'Unoptimized numeric property boundary checks failed'}
        }
        if($fixture -eq 'mlir-numeric-store-boundaries') {
            dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-numeric-stores "$unoptimized/App.dll"
            if($LASTEXITCODE){throw 'Unoptimized numeric store boundary checks failed'}
        }
        Write-Host "PASS $fixture under empty pass pipeline"
    }
    $roots=Join-Path $destination 'mlir-closure-roots'
    [IO.Directory]::CreateDirectory($roots) | Out-Null
    dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir --emit-mlir "$roots/input.mlir" tests/mlir-closure-roots.ts "$roots/App.dll"
    if($LASTEXITCODE){throw 'Capture root fixture compilation failed'}
    dotnet tests/mlir-bridge/bin/Release/net10.0/MlirBridge.Tests.dll --check-capture-roots "$roots/App.dll"
    if($LASTEXITCODE){throw 'Capture root checks failed'}
    $rejections=[ordered]@{
        function_write='function f(x:number):number{return x;} f=(x:number):number=>x+1; console.log(f(1));'
        captured_const="function make(){const value=1;return()=>{`n// @ts-expect-error Intentional constant assignment.`nvalue=2;};} make()();"
        function_redeclaration=([IO.File]::ReadAllText((Join-Path $root 'tests/mlir-function-redeclaration.ts')))
        ambient='declare function f(x:number):number; console.log(f(1));'
        ambient_value='declare function f():unknown; console.log(f());'
        self_default='function f(value:any=value):any{return value;} console.log(f());'
        later_default='function f(a=b,b=1):number{return a+b;} console.log(f());'
        observed_byte_length=([IO.File]::ReadAllText((Join-Path $root 'tests/mlir-typed-truthy-byte-lengths-observed.ts')))
    }
    foreach($case in $rejections.GetEnumerator()) {
        $source=Join-Path $destination "$($case.Key).ts"
        $output=Join-Path $destination "$($case.Key).dll"
        [IO.File]::WriteAllText($source,'export {};'+$case.Value)
        [byte[]]$sentinel=1,2,3,4
        [IO.File]::WriteAllBytes($output,$sentinel)
        $previous=$ErrorActionPreference
        try {
            $ErrorActionPreference='Continue'
            $diagnostic=(& dotnet compiler/bin/Release/net10.0/tsnetc.dll --backend mlir $source $output 2>&1) -join "`n"
            $code=$LASTEXITCODE
        } finally { $ErrorActionPreference=$previous }
        if($code -eq 0){throw "Unsupported program accepted: $($case.Key)"}
        if([Convert]::ToBase64String([IO.File]::ReadAllBytes($output)) -ne [Convert]::ToBase64String($sentinel)){throw 'Failed compilation replaced existing assembly'}
        $diagnostic | Set-Content (Join-Path $destination "$($case.Key)-diagnostic.txt")
        Write-Host "PASS rejected $($case.Key), preserved output"
    }
    foreach($fixture in @('mlir-typed-stop-flow','mlir-typed-stop-flow-intercept','mlir-typed-module-byte-records',
        'mlir-typed-guarded-function-variants','mlir-typed-guarded-function-variants-escape','mlir-typed-guarded-function-variants-union',
        'mlir-typed-record-list-factories','mlir-typed-record-list-factories-missing',
        'mlir-typed-record-list-byte-fields','mlir-typed-record-list-byte-fields-missing','mlir-typed-snapshot-record-list',
        'mlir-typed-record-list-optional-numbers','mlir-typed-record-list-offsets',
        'mlir-typed-record-list-comment-values','mlir-typed-record-list-comment-mutation',
        'mlir-typed-short-circuited-byte-lengths',
        'mlir-typed-comment-arguments','mlir-typed-comment-arguments-mixed',
        'mlir-typed-truthy-byte-lengths',
        'mlir-typed-guarded-byte-copy','mlir-typed-guarded-byte-copy-rebound','mlir-typed-byte-view-prefix',
        'mlir-typed-tuple-map-literals','mlir-typed-tuple-map-literals-prototype',
        'mlir-typed-tuple-map-reads','mlir-typed-tuple-map-reads-escape',
        'mlir-typed-mixed-tuple-map','mlir-typed-mixed-tuple-map-escape',
        'mlir-typed-tuple-map-unwrap','mlir-typed-tuple-map-unwrap-repeated',
        'mlir-typed-tuple-map-overlay','mlir-typed-tuple-map-overlay-missing',
        'mlir-typed-tuple-map-overlay-defaults','mlir-typed-tuple-map-overlay-defaults-present',
        'mlir-typed-record-reassignment-sequence',
        'mlir-typed-chained-record-copies','mlir-typed-chained-record-copies-missing',
        'mlir-typed-tuple-map-list-bytes',
        'mlir-typed-tuple-map-overlay-named-base',
        'mlir-typed-tuple-map-overlay-empty-rebind','mlir-typed-tuple-map-overlay-shared-base','mlir-typed-tuple-map-overlay-variable-keys','mlir-typed-tuple-map-overlay-mixed-values',
        'mlir-typed-tuple-map-flat-recursion','mlir-typed-tuple-map-nested-directories','mlir-typed-tuple-map-directory-options','mlir-typed-tuple-map-shared-directory','mlir-typed-tuple-map-nested-recursion','mlir-typed-tuple-map-directory-options-observe','mlir-typed-tuple-map-shared-directory-mutation','mlir-typed-tuple-map-view-override',
        'mlir-typed-mixed-primitive-flags','mlir-typed-mixed-primitive-flags-addition',
        'mlir-typed-local-byte-view-captures',
        'mlir-typed-numeric-short-circuits',
        'mlir-typed-number-predicates','mlir-typed-number-predicates-mutation',
        'mlir-typed-primitive-returns','mlir-typed-primitive-returns-assertion',
        'mlir-typed-guarded-null-records','mlir-typed-guarded-null-records-reassigned',
        'mlir-typed-options-with-default-callback','mlir-typed-options-with-inherited-callback',
        'mlir-typed-closed-array-guards','mlir-typed-closed-array-guards-mixed','mlir-typed-closed-array-guards-override',
        'mlir-typed-string-array-map','mlir-typed-string-array-map-holes','mlir-typed-string-array-map-override',
        'mlir-typed-string-array-map-captures','mlir-typed-string-array-map-capture-escape',
        'mlir-typed-string-spread','mlir-typed-string-spread-custom-iterator','mlir-typed-string-spread-custom-next',
        'mlir-typed-string-array-map-statements','mlir-typed-string-array-map-statements-undefined',
        'mlir-typed-record-string-map','mlir-typed-record-string-map-sparse',
        'mlir-typed-string-field-checked-append','mlir-typed-string-field-unchecked-append',
        'mlir-typed-record-copy-map','mlir-typed-record-copy-map-mutation',
        'mlir-typed-record-field-copy-map','mlir-typed-record-field-copy-map-escape',
        'mlir-typed-record-field-map-holder','mlir-typed-record-field-map-holder-keys',
        'mlir-typed-spread-record-list-result','mlir-typed-spread-missing-other-source',
        'mlir-typed-chained-record-list-maps','mlir-typed-returned-array-guards-mixed',
        'mlir-typed-conditional-record-maps','mlir-typed-array-guard-rebound-input',
        'mlir-typed-record-list-result-shape','mlir-typed-record-list-result-iterator','mlir-typed-record-list-assertion-write',
        'mlir-typed-record-list-assignments','mlir-typed-record-list-assignments-mixed','mlir-typed-record-list-assignments-missing',
        'mlir-typed-array-guards-local-record-list','mlir-typed-array-guards-local-unproven-list',
        'mlir-typed-array-guards-forwarded-options','mlir-typed-array-guards-effectful-default',
        'mlir-typed-record-list-predicates','mlir-typed-record-list-predicates-mutation',
        'mlir-typed-record-list-predicates-override','mlir-typed-record-list-predicates-missing',
        'mlir-typed-record-field-predicates','mlir-typed-record-field-predicates-sparse',
        'mlir-typed-nested-string-field-predicates','mlir-typed-nested-string-field-predicates-sparse',
        'mlir-typed-nested-predicates','mlir-typed-nested-predicates-capture',
        'mlir-typed-array-guards-negated','mlir-typed-array-guards-negated-mixed',
        'mlir-typed-nested-predicate-lookahead','mlir-typed-nested-predicate-other-field',
        'mlir-typed-singleton-list-parameter','mlir-typed-singleton-list-parameter-reassigned',
        'mlir-typed-regexp-match-truthiness','mlir-typed-regexp-match-result','mlir-typed-regexp-match-override',
        'mlir-typed-mapped-field-predicates','mlir-typed-mapped-field-predicates-sparse',
        'mlir-typed-string-field-readonly-argument','mlir-typed-string-field-mutating-argument',
        'mlir-typed-singleton-list-assignment','mlir-typed-singleton-list-assignment-uninitialized',
        'mlir-typed-nested-string-field-map','mlir-typed-nested-string-field-map-sparse','mlir-typed-nested-string-field-map-undefined',
        'mlir-typed-nested-string-map-lookahead','mlir-typed-nested-string-map-other-field','mlir-typed-nested-string-map-write',
        'mlir-typed-local-date-getters','mlir-typed-date-inputs',
        'mlir-typed-optional-array-lengths','mlir-typed-optional-array-lengths-null',
        'mlir-typed-optional-byte-records','mlir-typed-optional-byte-records-escape',
        'mlir-typed-optional-array-call-escape',
        'mlir-typed-byte-record-fields','mlir-typed-byte-record-fields-escape',
        'mlir-typed-byte-record-fields-list',
        'mlir-typed-record-list-destructuring',
        'mlir-typed-record-list-destructuring-iterator',
        'mlir-typed-closed-string-parameters','mlir-typed-closed-string-parameters-mixed',
        'mlir-typed-local-arrows-options-escape',
        'mlir-typed-local-receiver','mlir-typed-local-receiver-escape',
        'mlir-typed-empty-string-array','mlir-typed-empty-string-array-mixed',
        'mlir-typed-bounded-split','mlir-typed-bounded-split-optional-capture','mlir-typed-bounded-split-shrink',
        'mlir-typed-regexp-whole-split',
        'mlir-scheduled-loop-captures','mlir-scheduled-mixed-captures',
        'mlir-typed-recursive-timers','mlir-typed-recursive-timers-escape','mlir-recursive-timer-callback',
        'mlir-scheduled-local-helpers','mlir-scheduled-local-helper-tdz','mlir-scheduled-local-helper-escape',
        'mlir-scheduled-array-captures','mlir-scheduled-array-reassignment',
        'mlir-scheduled-array-parameters','mlir-scheduled-array-parameters-escape',
        'mlir-scheduled-receivers','mlir-scheduled-receiver-escape',
        'mlir-scheduled-empty-options','mlir-scheduled-empty-options-escape',
        'mlir-local-empty-options','mlir-local-empty-options-mutation',
        'mlir-scheduled-sparse-records','mlir-scheduled-sparse-records-escape','mlir-scheduled-sparse-records-tdz',
        'mlir-scheduled-record-results','mlir-scheduled-record-results-escape',
        'mlir-scheduled-record-parameters','mlir-scheduled-record-parameters-escape',
        'mlir-typed-callback-records','mlir-typed-callback-records-missing','mlir-shape-callback-signatures','mlir-nested-typed-callback-record-state','mlir-default-captured-visitor-list','mlir-captured-supplied-list-escape',
        'mlir-scheduled-list-callback','mlir-scheduled-list-callback-effect','mlir-scheduled-list-callback-multiple',
        'mlir-scheduled-named-callback','mlir-scheduled-named-callback-escape',
        'mlir-scheduled-object-parameters','mlir-scheduled-object-parameters-reassigned',
        'mlir-scheduled-callback-object-default','mlir-scheduled-callback-object-default-missing',
        'mlir-callback-options-routing','mlir-callback-options-routing-mixed',
        'mlir-callback-options-omitted','mlir-callback-options-omitted-prototype',
        'mlir-callback-object-options','mlir-callback-object-options-observed',
        'mlir-scheduled-list-callback-late-guard',
        'mlir-scheduled-optional-callback-list','mlir-scheduled-optional-callback-list-effect',
        'mlir-record-list-completion','mlir-record-list-completion-other-guard',
        'mlir-record-list-completion-parameter-guard','mlir-record-list-completion-recursive-guard',
        'mlir-forwarded-list-callback','mlir-forwarded-list-callback-multiple','mlir-forwarded-list-callback-alias-tdz','mlir-forwarded-list-callback-write-effect',
        'mlir-forwarded-list-callback-default-effect',
        'mlir-typed-string-array-predicates','mlir-typed-string-array-predicates-escape',
        'mlir-typed-record-copies','mlir-typed-record-copies-prototype',
        'mlir-typed-tuple-record-forwarding','mlir-typed-tuple-record-forwarding-missing','mlir-typed-tuple-record-arrays',
        'mlir-typed-optional-byte-record-for-in','mlir-typed-absent-byte-record-fields','mlir-typed-copied-byte-record-fields',
        'mlir-typed-empty-tuple-record-copies','mlir-typed-tuple-record-copies-options','mlir-typed-tuple-record-copies-own-keys','mlir-typed-record-copy-tdz',
        'mlir-typed-weak-maps','mlir-typed-weak-maps-prototype','mlir-typed-weak-map-key-layouts',
        'mlir-typed-record-list-pop','mlir-typed-record-list-pop-override',
        'mlir-typed-weak-map-record-lists','mlir-typed-weak-map-record-lists-escape',
        'mlir-typed-computed-record-writes','mlir-typed-computed-record-writes-escape',
        'mlir-typed-record-list-at','mlir-typed-record-list-at-override','mlir-typed-optional-list-record-fields',
        'mlir-typed-nested-record-producer','mlir-typed-nested-record-producer-escape',
        'mlir-typed-computed-record-reads','mlir-typed-computed-record-reads-escape',
        'mlir-typed-unused-weak-map','mlir-typed-unused-weak-map-effects',
        'mlir-typed-unused-object-spread','mlir-typed-unused-object-spread-effects',
        'mlir-typed-unused-object-field','mlir-typed-unused-object-field-mutation','mlir-typed-unused-closure-factory',
        'mlir-typed-string-match','mlir-typed-string-match-global','mlir-typed-string-match-hooks',
        'mlir-typed-string-fallback-receiver',
        'mlir-typed-regexp-capture-local',
        'mlir-typed-regexp-record-rule','mlir-typed-regexp-record-rule-missing-member','mlir-typed-imported-regexp-class-store','mlir-typed-regexp-record-predicate','mlir-static-regexp-getter-predicate','mlir-typed-class-parameter-link','mlir-typed-generic-class-parameter-link','mlir-typed-generic-class-parameter-link-structural','mlir-typed-generic-class-parameter-link-mismatched-class','mlir-typed-generic-class-parameter-link-widened-write','mlir-typed-class-parameter-link-subclass','mlir-typed-class-parameter-link-structural','mlir-typed-class-parameter-link-mutable','mlir-typed-class-parameter-link-constructor-alias','mlir-typed-class-constructor-reference','mlir-typed-class-constructor-reference-missing-branch','mlir-typed-class-constructor-reference-read-before-write','mlir-typed-class-constructor-reference-escape','mlir-typed-class-uninitialized-record-field','mlir-typed-regexp-callback-results',
        'mlir-typed-regexp-record-choice','mlir-typed-regexp-record-choice-incompatible',
        'mlir-typed-regexp-record-variant','mlir-typed-regexp-record-variant-incompatible',
        'mlir-typed-regexp-record-variant-exec',
        'mlir-typed-regexp-record-variant-test','mlir-typed-regexp-record-variant-custom-test',
        'mlir-typed-regexp-record-variant-inherited-test',
        'mlir-typed-guarded-regexp-alias','mlir-typed-guarded-regexp-alias-replaced','mlir-typed-guarded-regexp-alias-argument',
        'mlir-typed-regexp-destructuring','mlir-typed-regexp-destructuring-iterator',
        'mlir-typed-regexp-guard-assignment','mlir-typed-regexp-guard-assignment-early-read',
        'mlir-typed-regexp-match-reassignment','mlir-typed-regexp-match-reassignment-mixed',
        'mlir-typed-regexp-capture-write','mlir-typed-regexp-capture-write-alias',
        'mlir-typed-regexp-numbered-capture-write','mlir-typed-regexp-capture-write-from-alias',
        'mlir-typed-string-match-record-arguments','mlir-typed-string-match-record-global','mlir-typed-string-match-record-replaced',
        'mlir-typed-string-match-linked-rules','mlir-typed-string-match-linked-sticky',
        'mlir-typed-regexp-match-fallbacks','mlir-typed-regexp-match-fallbacks-mixed',
        'mlir-typed-regexp-match-arguments','mlir-typed-regexp-match-arguments-mutation',
        'mlir-typed-regexp-profile-helpers','mlir-typed-regexp-profile-helpers-incompatible',
        'mlir-typed-class-static-methods','mlir-typed-class-static-methods-mutation',
        'mlir-typed-class-unused-static-getter','mlir-typed-class-unused-static-getter-escape',
        'mlir-typed-regex-rules-unused-getter','mlir-typed-regex-rules-constructor-escape',
        'mlir-typed-class-static-getter-regexp',
        'mlir-typed-class-unused-instance-method','mlir-typed-class-unused-instance-method-observed',
        'mlir-typed-imported-class-methods','mlir-typed-imported-class-methods-observed',
        'mlir-typed-class-static-construction','mlir-typed-class-static-construction-alias',
        'mlir-typed-class-static-alias','mlir-typed-class-static-alias-mutation',
        'mlir-typed-tuple-map-bare-directories','mlir-typed-tuple-map-bare-directories-override',
        'mlir-typed-tuple-map-module-directory','mlir-typed-tuple-map-module-directory-mutation',
        'mlir-typed-byte-record-helper','mlir-typed-byte-record-helper-escape',
        'mlir-typed-regexp-replacement-missing-key',
        'mlir-typed-string-array-reassignment',
        'mlir-typed-numeric-local-skipped-assignment',
        'mlir-typed-class-helper-arguments','mlir-typed-class-helper-mixed-arguments',
        'mlir-typed-class-instance-fields','mlir-typed-class-instance-field-reassignment',
        'mlir-typed-class-reference-initializer','mlir-typed-class-reference-initializer-structural-write',
        'mlir-typed-class-constructor-reference','mlir-typed-class-constructor-reference-missing-branch',
        'mlir-typed-class-constructor-reference-read-before-write','mlir-typed-class-constructor-reference-escape','mlir-typed-class-uninitialized-record-field',
        'mlir-typed-class-regexp-initializer','mlir-typed-regexp-record-properties',
        'mlir-typed-linked-classes','mlir-typed-linked-class-reassignment',
        'mlir-typed-linked-record-fields','mlir-typed-linked-record-fields-escape','mlir-typed-linked-record-fields-incompatible',
        'mlir-typed-linked-record-forward','mlir-typed-linked-record-forward-incompatible',
        'mlir-typed-linked-rule-groups','mlir-typed-linked-rule-groups-incompatible',
        'mlir-typed-class-prototype-method-comparison','mlir-typed-class-prototype-method-mutation',
        'mlir-typed-class-prototype-method-receiver',
        'mlir-typed-linked-regex-records','mlir-typed-linked-regex-records-invalid',
        'mlir-typed-linked-regexp-profiles','mlir-typed-linked-regexp-profiles-extra-store','mlir-typed-linked-regexp-profiles-escape',
        'mlir-typed-linked-regexp-profile-helpers','mlir-typed-linked-regexp-profile-helpers-escape',
        'mlir-typed-shared-constructor-options','mlir-typed-shared-constructor-options-rebound',
        'mlir-typed-shared-constructor-options-rebound-unsafe',
        'mlir-typed-constructor-null-options','mlir-typed-constructor-null-options-object',
        'mlir-typed-constructor-null-options-presence',
        'mlir-typed-constructor-class-options','mlir-typed-constructor-class-options-observed',
        'mlir-typed-static-array-parameters','mlir-typed-static-array-parameters-replaced',
        'mlir-typed-static-scalar-results','mlir-typed-static-scalar-results-mixed','mlir-typed-static-scalar-results-missing',
        'mlir-typed-static-local-string-results','mlir-typed-static-local-string-results-mixed',
        'mlir-typed-class-scalar-record-results','mlir-typed-class-scalar-record-results-mixed',
        'mlir-typed-class-computed-string-results','mlir-typed-class-computed-string-results-missing',
        'mlir-typed-static-optional-record','mlir-typed-static-constructor-options','mlir-typed-static-constructor-options-mutation',
        'mlir-typed-static-constructor-options-live',
        'mlir-typed-static-linked-options','mlir-typed-static-linked-options-observed',
        'mlir-typed-constructor-option-backreference','mlir-typed-constructor-option-backreference-replaced',
        'mlir-typed-null-constructor-option-guard','mlir-typed-null-constructor-option-guard-replaced',
        'mlir-typed-copy-constructor-options','mlir-typed-copy-constructor-options-separate-defaults',
        'mlir-typed-nullable-class-method-argument','mlir-typed-nullable-class-method-argument-null',
        'mlir-typed-surplus-method-arguments','mlir-typed-surplus-method-arguments-observed',
        'mlir-typed-link-dictionaries','mlir-typed-link-dictionaries-escape',
        'mlir-typed-list-attached-dictionaries','mlir-typed-list-attached-dictionaries-escape',
        'mlir-typed-class-record-lists','mlir-typed-class-record-lists-early-read',
        'mlir-typed-class-list-field-initializers','mlir-typed-class-list-field-initializers-prototype',
        'mlir-typed-nested-list-stores','mlir-typed-nested-list-stores-optional',
        'mlir-typed-nested-list-stores-sparse',
        'mlir-typed-record-list-filter','mlir-typed-record-list-filter-prototype','mlir-typed-record-list-filter-sparse',
        'mlir-typed-record-regexp-predicates','mlir-typed-record-regexp-predicates-escape',
        'mlir-typed-record-regexp-predicates-getter',
        'mlir-typed-forwarded-regexp-fields','mlir-typed-forwarded-regexp-fields-reassigned',
        'mlir-typed-mixed-string-record-rows','mlir-typed-mixed-string-record-rows-other-type',
        'mlir-typed-returned-token-list','mlir-typed-returned-token-list-own-field',
        'mlir-typed-returned-token-list-conflicting-store',
        'mlir-typed-returned-list-initializers','mlir-typed-returned-list-initializers-missing',
        'mlir-typed-returned-list-aliases','mlir-typed-returned-list-alias-chain','mlir-typed-returned-list-reassigned',
        'mlir-typed-returned-list-incompatible-layouts',
        'mlir-typed-forwarded-list-helper-chain',
        'mlir-typed-regexp-string-field-replace','mlir-typed-regexp-string-field-replace-override',
        'mlir-typed-regexp-list-field-replace','mlir-typed-regexp-list-field-replace-nonstring',
        'mlir-typed-saved-list-record','mlir-typed-saved-list-record-prototype','mlir-typed-saved-list-record-reassigned',
        'mlir-typed-saved-list-record-local-override',
        'mlir-typed-save-row-from-list-parameter','mlir-typed-save-row-from-list-parameter-incompatible',
        'mlir-typed-class-list-forwarded-record-results','mlir-typed-class-list-forwarded-record-results-missing',
        'mlir-typed-class-list-child-initializers','mlir-typed-class-list-child-initializers-missing',
        'mlir-typed-class-list-optional-child-lists','mlir-typed-class-list-optional-child-lists-own-keys',
        'mlir-typed-queued-list-parameters','mlir-typed-queued-list-parameters-null',
        'mlir-typed-queued-empty-lists','mlir-typed-queued-empty-lists-unrelated',
        'mlir-typed-queued-list-fill','mlir-typed-queued-list-fill-missing',
        'mlir-typed-queued-list-null-extension',
        'mlir-typed-recursive-returned-lists','mlir-typed-recursive-returned-lists-different-rows',
        'mlir-typed-recursive-queue','mlir-typed-recursive-queue-wrong-result',
        'mlir-recursive-self-list-push','mlir-recursive-self-list-missing-comparison',
        'mlir-recursive-self-list-null-comparison',
        'mlir-recursive-compatible-shape-views','mlir-recursive-different-shape-views',
        'mlir-recursive-deleted-parent','mlir-recursive-deleted-parent-own-keys',
        'mlir-primitive-tree-object-producer',
        'mlir-typed-callback-optional-behavior',
        'mlir-typed-callback-missing-lazy',
        'mlir-typed-callback-mixed-omission',
        'mlir-typed-callback-explicit-undefined',
        'mlir-typed-callback-own-key',
        'mlir-typed-callback-mixed-origins',
        'mlir-typed-void-fallthrough',
        'mlir-typed-finally','mlir-typed-finally-replaces-return',
        'mlir-typed-class-list-arguments','mlir-typed-class-list-arguments-other-source',
        'mlir-typed-class-list-record-producers',
        'mlir-typed-guarded-mutable-records','mlir-typed-guarded-mutable-records-missing',
        'mlir-typed-guarded-mutable-records-live-extension',
        'mlir-typed-class-list-guarded-producers','mlir-typed-class-list-guarded-producers-unguarded',
        'mlir-typed-class-list-guarded-producers-destructuring',
        'mlir-typed-class-union-record-lists','mlir-typed-class-union-record-predicates','mlir-typed-record-predicate-scalar-captures','mlir-typed-class-union-record-lists-own-keys',
        'mlir-typed-class-record-list-missing-write',
        'mlir-typed-class-list-returns','mlir-typed-class-list-returns-sparse-write',
        'mlir-typed-class-list-attachments','mlir-typed-class-list-attachments-escape',
        'mlir-typed-class-union-list-attachments',
        'mlir-typed-forwarded-link-dictionaries','mlir-typed-forwarded-link-dictionaries-mixed',
        'mlir-typed-forwarded-link-entries-missing',
        'mlir-typed-nullable-string-records',
        'mlir-typed-record-parameters-destructuring','mlir-typed-record-parameters-destructuring-getter',
        'mlir-typed-list-parameter-destructuring',
        'mlir-typed-method-default-record-lists','mlir-typed-method-default-record-lists-null',
        'mlir-typed-method-default-scalars-null',
        'mlir-typed-union-record-lists','mlir-typed-union-record-lists-widened',
        'mlir-typed-union-record-lists-optional','mlir-typed-union-record-lists-optional-own-keys',
        'mlir-typed-union-record-lists-optional-prototype',
        'mlir-typed-optional-record-pattern-fields','mlir-typed-optional-record-pattern-fields-inherited',
        'mlir-typed-generic-class-construction','mlir-typed-generic-class-construction-mixed',
        'mlir-typed-class-method-arguments','mlir-typed-class-method-mixed-arguments',
        'mlir-typed-default-class-arguments','mlir-typed-default-class-argument-null',
        'mlir-typed-class-string-defaults','mlir-typed-class-string-defaults-null',
        'mlir-typed-regexp-search','mlir-typed-regexp-search-string-hook','mlir-typed-regexp-search-symbol-hook',
        'mlir-typed-regexp-search-exec-hook','mlir-typed-regexp-search-readonly',
        'mlir-typed-inferred-string-locals','mlir-typed-inferred-string-locals-mixed',
        'mlir-typed-regexp-null-choices','mlir-typed-regexp-null-choices-undefined',
        'mlir-typed-class-method-variants','mlir-typed-class-method-variants-replaced',
        'mlir-typed-recursive-renderer-methods',
        'mlir-typed-text-decoder','mlir-typed-text-decoder-override','mlir-strings','mlir-typed-module-constants','mlir-typed-module-arrows','mlir-typed-module-arrow-array-capture','mlir-typed-module-arrows-tdz','mlir-typed-local-arrows','mlir-typed-local-arrow-cells','mlir-typed-local-arrow-cells-escape','mlir-typed-local-arrows-reassigned','mlir-typed-local-arrows-tdz','mlir-typed-local-arrows-escape','mlir-typed-local-arrows-loop-snapshot','mlir-typed-module-arrows-escape','mlir-typed-module-writes','mlir-typed-console','mlir-typed-undefined','mlir-typed-switch-catch','csharp-backend-switch','mlir-typed-uint32-arrays','mlir-typed-uint32-missing-key','mlir-typed-owned-integer-arrays','mlir-typed-integer-array-iteration','mlir-typed-integer-array-iteration-custom','mlir-typed-owned-integer-arrays-view','mlir-typed-owned-integer-arrays-missing-key','mlir-typed-owned-integer-arrays-guard-write','mlir-typed-owned-array-destructuring','mlir-typed-owned-array-destructuring-default','mlir-typed-owned-array-destructuring-missing','mlir-typed-array-constructor-aliases','mlir-typed-byte-constructor-alias','mlir-typed-array-constructor-alias-escape','mlir-typed-computed-array-constructor','mlir-typed-mixed-byte-directories','mlir-typed-tuple-record-escape','mlir-typed-live-record-merge','mlir-typed-array-constructor-alias-shadow','mlir-typed-array-arrow-results','mlir-typed-record-initializer-static','mlir-typed-array-assignments','mlir-typed-array-assignments-missing','mlir-typed-array-assignments-mixed','mlir-typed-array-assignments-byte-write','mlir-typed-array-reused-counter','mlir-typed-array-counter-redeclaration','mlir-typed-sized-byte-arrays','mlir-typed-byte-array-missing-key','mlir-typed-byte-window-copies','mlir-typed-byte-window-order','mlir-typed-byte-window-view-escape','mlir-typed-byte-window-prototype','mlir-typed-byte-bitwise-reads','mlir-typed-byte-window-sets','mlir-typed-byte-window-set-order','mlir-typed-byte-window-set-escape','mlir-typed-byte-array-conversions','mlir-typed-array-buffer-views','mlir-typed-optional-array-views','mlir-typed-byte-records','mlir-typed-byte-records-missing-set','mlir-typed-tuple-keys-alias','mlir-typed-tuple-mutable-prototype-key','mlir-typed-byte-records-for-in-prototype','mlir-typed-byte-record-literal-prototype','mlir-typed-array-buffer-view-override','mlir-typed-optional-array-view-unchecked','mlir-typed-guarded-array-observable','mlir-typed-record-list-slices','mlir-typed-record-list-slice-escape','mlir-typed-record-list-slice-species','mlir-typed-byte-array-conversions-escape','mlir-typed-number-arrays','mlir-typed-classes','mlir-typed-class-factories','mlir-typed-class-factories-escape','mlir-typed-class-arrays','mlir-typed-class-escape','mlir-typed-closure-arrays','mlir-typed-closure-escape','mlir-typed-promise-chains','mlir-typed-promise-rejection','mlir-typed-promise-executors','mlir-typed-promise-all','mlir-typed-promise-all-rejection','mlir-typed-promise-resolver-escape','mlir-typed-returned-closures','mlir-typed-returned-closure-escape','mlir-typed-returned-closure-rows','mlir-typed-returned-closure-rows-mixed','mlir-typed-nested-row-factory','mlir-typed-nested-row-factory-early','mlir-typed-sibling-row-factory','mlir-typed-sibling-row-factory-early','mlir-typed-mutable-returned-closures','mlir-typed-mutable-returned-closures-escape','mlir-typed-literal-records','mlir-typed-literal-records-escape','mlir-typed-record-arguments','mlir-typed-record-arguments-escape','mlir-typed-callback-arguments','mlir-typed-callback-arguments-escape','mlir-typed-module-record-arrays','mlir-typed-module-record-arrays-escape','mlir-typed-record-results','mlir-typed-record-results-null','mlir-typed-error','mlir-typed-error-coercion','mlir-typed-fixed-record-arrays','mlir-typed-module-closure-arrays','mlir-typed-module-closure-arrays-escape','mlir-typed-module-closure-arrays-missing','mlir-typed-class-writes','mlir-typed-class-writes-escape','mlir-typed-class-writes-missing','mlir-typed-class-array-returns','mlir-typed-class-array-returns-escape','mlir-typed-class-array-import','mlir-typed-class-reference-fields','mlir-typed-class-reference-fields-escape','mlir-typed-numeric-maps','mlir-typed-numeric-maps-escape','mlir-typed-numeric-sets','mlir-typed-numeric-sets-escape','mlir-typed-byte-array-closures','mlir-typed-byte-array-closures-escape','mlir-typed-numeric-join','mlir-typed-numeric-join-escape','mlir-typed-mutable-class-lists','mlir-typed-mutable-class-lists-escape','mlir-typed-string-arrays','mlir-typed-string-arrays-escape','mlir-typed-string-rows','mlir-typed-string-iteration','mlir-typed-string-iteration-custom','mlir-typed-string-row-iteration','mlir-typed-string-row-iteration-custom','mlir-typed-string-rows-escape','mlir-typed-string-rows-conditional','mlir-typed-string-row-arguments','mlir-typed-string-row-arguments-mixed','mlir-typed-string-rows-missing','mlir-typed-string-concat-missing','mlir-imported-unused-functions','mlir-imported-function-namespace','mlir-typed-closure-objects','mlir-typed-closure-objects-escape','mlir-typed-string-defaults-escape','mlir-typed-regexp','mlir-typed-regexp-escape','mlir-typed-regexp-prototype','mlir-typed-regexp-matches','mlir-typed-regexp-match-escape','mlir-typed-regexp-records','mlir-typed-regexp-optional-concat','mlir-typed-regexp-records-mutation','mlir-typed-regexp-records-escape','mlir-typed-string-replace','mlir-typed-string-replace-prototype','mlir-typed-regexp-returns','mlir-typed-regexp-returns-escape','mlir-typed-string-regexp-union','mlir-typed-string-regexp-union-fake','mlir-typed-string-regexp-union-missing','mlir-typed-regexp-method-arguments','mlir-typed-regexp-method-arguments-fake','mlir-typed-regexp-replacement','mlir-typed-regexp-replacement-hook','mlir-typed-regexp-replacement-callback','mlir-typed-regexp-editor','mlir-typed-regexp-editor-hook','mlir-typed-regexp-rule-tables','mlir-typed-regexp-rule-tables-layout','mlir-typed-regexp-rule-tables-mutation','mlir-typed-regexp-null-read','mlir-typed-regexp-callbacks','mlir-typed-regexp-callbacks-fake','mlir-typed-math-extrema','mlir-typed-math-extrema-mutation','mlir-typed-regexp-arrays','mlir-typed-regexp-arrays-null','mlir-typed-regexp-array-undefined-search','mlir-typed-regexp-closures','mlir-typed-regexp-closures-mutable','mlir-typed-regexp-closures-escape','mlir-typed-regexp-closure-fields','mlir-typed-regexp-closure-fields-write','mlir-typed-regexp-closure-fields-targets','mlir-typed-regexp-shared-records','mlir-typed-regexp-shared-records-import','mlir-typed-regexp-shared-records-write','mlir-typed-regexp-shared-records-write-targets','mlir-typed-regexp-record-spread','mlir-typed-regexp-record-spread-layout','mlir-typed-regexp-record-spread-overwrite-effect','mlir-typed-regexp-record-spread-method','mlir-typed-regexp-record-results','mlir-typed-regexp-record-results-missing','mlir-typed-regexp-record-results-escape','mlir-typed-regexp-record-results-layout')){
        $directory=Join-Path $destination $fixture
        [IO.Directory]::CreateDirectory($directory) | Out-Null
        $source="tests/$fixture.ts"
        tsc.cmd $source --strict --target ES2022 --module commonjs --outDir $directory
        if($LASTEXITCODE){throw "Typed reference compilation failed: $fixture"}
        $expectedExit=if($fixture -in @('mlir-typed-record-copy-tdz','mlir-typed-byte-record-fields-list','mlir-typed-record-list-byte-fields','mlir-typed-promise-rejection','mlir-typed-promise-all-rejection','mlir-typed-error','mlir-typed-module-arrows-tdz','mlir-typed-module-closure-arrays-missing','mlir-typed-class-writes-missing','mlir-typed-regexp-null-read','mlir-typed-string-rows-missing','mlir-typed-class-record-lists-early-read','mlir-typed-forwarded-link-entries-missing','mlir-typed-class-record-list-missing-write')){1}else{0}
        $previous=$ErrorActionPreference
        try {
            $ErrorActionPreference='Continue'
            $expected=(& node "$directory/$fixture.js" 2> "$directory/node-stderr.txt") -join "`n"
            if($LASTEXITCODE -ne $expectedExit){throw "Unexpected Node exit status: $fixture"}
        } finally { $ErrorActionPreference=$previous }
        $options=@('--no-dynamic')
        if($fixture -in @('mlir-typed-callback-void-mixed-results','mlir-captured-supplied-list-escape',
                'mlir-typed-weak-maps-prototype','mlir-typed-weak-map-key-layouts',
                'mlir-typed-record-list-pop-override',
                'mlir-typed-weak-map-record-lists-escape',
                'mlir-typed-computed-record-writes-escape',
                'mlir-typed-record-list-at-override',
                'mlir-typed-nested-record-producer-escape',
                'mlir-typed-computed-record-reads-escape',
                'mlir-typed-unused-weak-map-effects',
                'mlir-typed-unused-object-spread-effects','mlir-typed-unused-object-field-mutation',
                'mlir-typed-string-match-global','mlir-typed-string-match-hooks',
                'mlir-typed-regexp-record-rule-missing-member',
                'mlir-typed-regexp-record-choice-incompatible',
                'mlir-typed-regexp-record-variant-incompatible',
                'mlir-typed-regexp-record-variant-custom-test','mlir-typed-regexp-record-variant-inherited-test',
                'mlir-typed-guarded-regexp-alias-replaced','mlir-typed-guarded-regexp-alias-argument',
                'mlir-typed-regexp-profile-helpers-incompatible',
                'mlir-typed-regexp-destructuring-iterator',
                'mlir-typed-regexp-guard-assignment-early-read',
                'mlir-typed-regexp-capture-write-alias',
                'mlir-typed-regexp-capture-write-from-alias',
                'mlir-typed-string-match-record-global','mlir-typed-string-match-record-replaced',
                'mlir-typed-string-match-linked-sticky',
                'mlir-typed-regexp-match-fallbacks-mixed',
                'mlir-typed-regexp-match-arguments-mutation',
                'mlir-typed-regexp-match-reassignment-mixed',
                'mlir-typed-class-static-methods-mutation',
                'mlir-typed-class-unused-static-getter-escape',
                'mlir-typed-regex-rules-constructor-escape',
                'mlir-typed-class-unused-instance-method-observed',
                'mlir-typed-imported-class-methods-observed',
                'mlir-typed-class-static-construction-alias',
                'mlir-typed-class-static-alias-mutation',
                'mlir-typed-tuple-map-bare-directories-override',
                'mlir-typed-tuple-map-module-directory-mutation',
                'mlir-typed-byte-record-helper-escape',
                'mlir-typed-regexp-replacement-missing-key',
                'mlir-typed-numeric-local-skipped-assignment',
                'mlir-typed-class-helper-mixed-arguments',
                'mlir-typed-class-instance-field-reassignment','mlir-typed-class-reference-initializer-structural-write',
                'mlir-typed-class-parameter-link-subclass',
                'mlir-typed-generic-class-parameter-link-structural',
                'mlir-typed-generic-class-parameter-link-mismatched-class',
                'mlir-typed-generic-class-parameter-link-widened-write',
                'mlir-typed-class-parameter-link-mutable','mlir-typed-class-parameter-link-constructor-alias',
                'mlir-typed-class-constructor-reference-read-before-write','mlir-typed-class-constructor-reference-escape',
                'mlir-typed-linked-class-reassignment',
                'mlir-typed-linked-record-fields-escape','mlir-typed-linked-record-fields-incompatible',
                'mlir-typed-linked-record-forward-incompatible',
                'mlir-typed-linked-rule-groups-incompatible',
                'mlir-typed-string-array-map-capture-escape',
                'mlir-typed-string-spread-custom-iterator','mlir-typed-string-spread-custom-next',
                'mlir-typed-string-array-map-statements-undefined',
                'mlir-typed-class-prototype-method-mutation',
                'mlir-typed-linked-regex-records-invalid',
                'mlir-typed-linked-regexp-profiles-extra-store','mlir-typed-linked-regexp-profiles-escape',
                'mlir-typed-linked-regexp-profile-helpers-escape',
                'mlir-typed-record-parameters-destructuring-getter',
                'mlir-typed-union-record-lists-widened',
                'mlir-typed-method-default-record-lists-null',
                'mlir-typed-method-default-scalars-null',
                'mlir-typed-union-record-lists-optional-own-keys','mlir-typed-union-record-lists-optional-prototype',
                'mlir-typed-optional-record-pattern-fields-inherited',
                'mlir-typed-generic-class-construction-mixed',
                'mlir-typed-class-method-mixed-arguments',
                'mlir-typed-default-class-argument-null',
                'mlir-typed-class-method-variants-replaced',
                'mlir-typed-shared-constructor-options-rebound-unsafe',
                'mlir-typed-constructor-null-options-object',
                'mlir-typed-constructor-null-options-presence',
                'mlir-typed-constructor-class-options-observed',
                'mlir-typed-static-array-parameters-replaced',
                'mlir-typed-static-scalar-results-mixed','mlir-typed-static-scalar-results-missing',
                'mlir-typed-static-local-string-results-mixed',
                'mlir-typed-class-scalar-record-results-mixed',
                'mlir-typed-class-computed-string-results-missing',
                'mlir-typed-static-constructor-options-mutation',
                'mlir-typed-static-constructor-options-live',
                'mlir-typed-static-linked-options-observed',
                'mlir-typed-constructor-option-backreference-replaced',
                'mlir-typed-null-constructor-option-guard-replaced',
                'mlir-typed-copy-constructor-options-separate-defaults',
                'mlir-typed-nullable-class-method-argument-null',
                'mlir-typed-surplus-method-arguments-observed',
                'mlir-typed-link-dictionaries-escape',
                'mlir-typed-list-attached-dictionaries-escape',
                'mlir-typed-class-record-lists-early-read',
                'mlir-typed-class-list-field-initializers-prototype',
                'mlir-typed-nested-list-stores-optional',
                'mlir-typed-nested-list-stores-sparse',
                'mlir-typed-record-list-filter-prototype','mlir-typed-record-list-filter-sparse',
                'mlir-typed-record-regexp-predicates-escape','mlir-typed-record-regexp-predicates-getter',
                'mlir-typed-mixed-string-record-rows-other-type',
                'mlir-typed-returned-token-list-own-field',
                'mlir-typed-returned-token-list-conflicting-store',
                'mlir-typed-returned-list-initializers-missing','mlir-typed-returned-list-reassigned',
                'mlir-typed-returned-list-incompatible-layouts',
                'mlir-typed-forwarded-list-helper-chain-reassigned','mlir-typed-forwarded-list-helper-chain-incompatible',
                'mlir-typed-regexp-string-field-replace-override',
                'mlir-typed-regexp-list-field-replace-nonstring',
                'mlir-typed-saved-list-record-prototype','mlir-typed-saved-list-record-reassigned',
                'mlir-typed-saved-list-record-local-override',
                'mlir-typed-save-row-from-list-parameter-incompatible',
                'mlir-typed-class-list-forwarded-record-results-missing',
                'mlir-typed-class-list-child-initializers-missing',
                'mlir-typed-class-list-optional-child-lists-own-keys',
                'mlir-typed-queued-list-parameters-null',
                'mlir-typed-queued-empty-lists-unrelated',
                'mlir-typed-queued-list-fill-missing',
                'mlir-typed-recursive-returned-lists-different-rows','mlir-recursive-self-list-null-comparison',
                'mlir-recursive-different-shape-views',
                'mlir-recursive-deleted-parent-own-keys',
                'mlir-primitive-tree-object-producer',
                'mlir-typed-callback-optional-behavior',
                'mlir-typed-callback-mixed-origins',
                'mlir-typed-callback-own-key',
                'mlir-typed-recursive-queue-wrong-result',
                'mlir-typed-finally-replaces-return',
                'mlir-typed-guarded-mutable-records-missing',
                'mlir-typed-guarded-mutable-records-live-extension',
                'mlir-typed-class-list-arguments-other-source',
                'mlir-typed-class-list-guarded-producers-unguarded',
                'mlir-typed-class-union-record-lists-own-keys',
                'mlir-typed-class-list-returns-sparse-write',
                'mlir-typed-class-list-attachments-escape',
                'mlir-typed-forwarded-link-dictionaries-mixed',
                'mlir-typed-guarded-function-variants-escape','mlir-typed-guarded-function-variants-union',
                'mlir-typed-nested-string-field-map-sparse','mlir-typed-nested-string-field-map-undefined',
                'mlir-typed-nested-string-map-other-field','mlir-typed-nested-string-map-write',
                'mlir-typed-returned-array-guards-mixed','mlir-typed-array-guard-rebound-input',
                'mlir-typed-record-list-result-iterator','mlir-typed-record-list-assertion-write',
                'mlir-typed-record-list-assignments-mixed','mlir-typed-record-list-assignments-missing',
                'mlir-typed-array-guards-local-unproven-list',
                'mlir-typed-array-guards-effectful-default',
                'mlir-typed-record-list-predicates-mutation','mlir-typed-record-list-predicates-override',
                'mlir-typed-record-list-predicates-missing',
                'mlir-typed-record-field-predicates-sparse',
                'mlir-typed-nested-string-field-predicates-sparse',
                'mlir-typed-nested-predicates-capture',
                'mlir-typed-array-guards-negated-mixed',
                'mlir-typed-nested-predicate-other-field',
                'mlir-typed-local-receiver-escape',
                'mlir-scheduled-loop-captures','mlir-scheduled-mixed-captures',
                'mlir-typed-recursive-timers-escape',
                'mlir-scheduled-local-helper-tdz','mlir-scheduled-local-helper-escape',
                'mlir-scheduled-array-reassignment','mlir-scheduled-array-parameters-escape',
                'mlir-scheduled-receiver-escape',
                'mlir-scheduled-empty-options-escape',
                'mlir-scheduled-sparse-records-escape','mlir-scheduled-sparse-records-tdz',
                'mlir-scheduled-record-results-escape',
                'mlir-scheduled-record-parameters-escape',
                'mlir-scheduled-list-callback-effect','mlir-scheduled-list-callback-multiple',
                'mlir-scheduled-named-callback-escape',
                'mlir-scheduled-object-parameters-reassigned',
                'mlir-scheduled-callback-object-default-missing',
                'mlir-callback-options-routing-mixed',
                'mlir-callback-options-omitted-prototype',
                'mlir-callback-object-options-observed',
                'mlir-scheduled-list-callback-late-guard',
                'mlir-scheduled-optional-callback-list-effect',
                'mlir-record-list-completion-other-guard',
                'mlir-record-list-completion-recursive-guard',
                'mlir-forwarded-list-callback-multiple','mlir-forwarded-list-callback-alias-tdz','mlir-forwarded-list-callback-write-effect',
                'mlir-forwarded-list-callback-default-effect',
                'mlir-typed-empty-string-array-mixed',
                'mlir-typed-bounded-split-optional-capture','mlir-typed-bounded-split-shrink',
                'mlir-typed-singleton-list-parameter-reassigned',
                'mlir-typed-regexp-match-result','mlir-typed-regexp-match-override',
                'mlir-typed-mapped-field-predicates-sparse',
                'mlir-typed-string-field-mutating-argument',
                'mlir-typed-singleton-list-assignment-uninitialized',
                'mlir-typed-spread-missing-other-source','mlir-typed-string-field-unchecked-append',
                'mlir-typed-class-string-defaults-null',
                'mlir-typed-regexp-search-string-hook','mlir-typed-regexp-search-symbol-hook',
                'mlir-typed-regexp-search-exec-hook','mlir-typed-regexp-search-readonly',
                'mlir-typed-inferred-string-locals-mixed','mlir-typed-regexp-null-choices-undefined') -or
            $fixture -in @('mlir-typed-record-list-destructuring-iterator','mlir-typed-closed-string-parameters-mixed','mlir-typed-local-arrows-options-escape','mlir-typed-string-array-predicates-escape','mlir-typed-number-predicates-mutation','mlir-typed-primitive-returns-assertion','mlir-typed-guarded-null-records-reassigned','mlir-typed-options-with-inherited-callback','mlir-typed-closed-array-guards-mixed','mlir-typed-closed-array-guards-override','mlir-typed-string-array-map-holes','mlir-typed-string-array-map-override','mlir-typed-record-string-map-sparse','mlir-typed-record-copy-map-mutation','mlir-typed-record-field-copy-map-escape','mlir-typed-record-field-map-holder-keys') -or
            $fixture -in @('mlir-typed-optional-array-call-escape','mlir-typed-tuple-map-reads-escape','mlir-typed-mixed-tuple-map-escape','mlir-typed-tuple-map-unwrap-repeated','mlir-typed-tuple-map-overlay-missing','mlir-typed-tuple-map-overlay-defaults-present','mlir-typed-chained-record-copies-missing','mlir-typed-tuple-map-nested-recursion','mlir-typed-tuple-map-directory-options-observe','mlir-typed-tuple-map-shared-directory-mutation','mlir-typed-tuple-map-view-override') -or $fixture -in @('mlir-typed-tuple-map-literals-prototype','mlir-typed-mixed-primitive-flags-addition','mlir-typed-guarded-byte-copy-rebound','mlir-typed-comment-arguments-mixed','mlir-typed-record-list-comment-mutation','mlir-typed-text-decoder-override','mlir-typed-integer-array-iteration-custom','mlir-typed-string-iteration-custom','mlir-typed-string-row-iteration-custom','mlir-typed-sibling-row-factory-early','mlir-typed-nested-row-factory-early','mlir-typed-returned-closure-rows-mixed','mlir-typed-mutable-returned-closures-escape','mlir-typed-local-arrow-cells-escape','mlir-typed-module-arrows-escape','mlir-typed-local-arrows-tdz','mlir-typed-local-arrows-escape','mlir-typed-local-arrows-loop-snapshot','mlir-typed-class-escape', 'mlir-typed-uint32-missing-key', 'mlir-typed-owned-integer-arrays-view','mlir-typed-owned-integer-arrays-missing-key','mlir-typed-owned-integer-arrays-guard-write', 'mlir-typed-owned-array-destructuring-default','mlir-typed-owned-array-destructuring-missing', 'mlir-typed-array-constructor-alias-escape','mlir-typed-computed-array-constructor','mlir-typed-mixed-byte-directories','mlir-typed-tuple-record-escape','mlir-typed-live-record-merge','mlir-typed-array-constructor-alias-shadow', 'mlir-typed-array-assignments-missing','mlir-typed-array-assignments-mixed','mlir-typed-byte-array-missing-key', 'mlir-typed-byte-window-view-escape','mlir-typed-byte-window-prototype','mlir-typed-byte-window-set-escape','mlir-typed-byte-array-conversions-escape','mlir-typed-byte-records-missing-set','mlir-typed-tuple-keys-alias','mlir-typed-tuple-mutable-prototype-key','mlir-typed-byte-records-for-in-prototype','mlir-typed-byte-record-literal-prototype','mlir-typed-array-buffer-view-override','mlir-typed-optional-array-view-unchecked','mlir-typed-guarded-array-observable','mlir-typed-record-list-slice-escape','mlir-typed-record-list-slice-species', 'mlir-typed-array-counter-redeclaration', 'mlir-typed-closure-escape', 'mlir-typed-promise-resolver-escape', 'mlir-typed-returned-closure-escape', 'mlir-typed-literal-records-escape', 'mlir-typed-record-arguments-escape', 'mlir-typed-callback-arguments-escape', 'mlir-typed-module-record-arrays-escape', 'mlir-typed-record-results-null','mlir-typed-record-list-factories-missing','mlir-typed-record-list-byte-fields-missing','mlir-typed-optional-array-lengths-null','mlir-typed-optional-byte-records-escape','mlir-typed-byte-record-fields-escape','mlir-typed-record-copies-prototype','mlir-typed-tuple-record-forwarding-missing','mlir-typed-tuple-record-copies-own-keys', 'mlir-typed-error-coercion', 'mlir-typed-module-closure-arrays-escape', 'mlir-typed-class-writes-escape', 'mlir-typed-class-array-returns-escape', 'mlir-typed-class-reference-fields-escape','mlir-typed-numeric-maps-escape','mlir-typed-numeric-sets-escape','mlir-typed-class-factories-escape','mlir-typed-byte-array-closures-escape','mlir-typed-numeric-join-escape','mlir-typed-mutable-class-lists-escape','mlir-typed-string-arrays-escape','mlir-typed-string-rows-escape','mlir-typed-string-rows-conditional','mlir-typed-string-row-arguments-mixed','mlir-typed-string-concat-missing','mlir-imported-function-namespace','mlir-typed-closure-objects-escape','mlir-typed-string-defaults-escape','mlir-typed-regexp-escape','mlir-typed-regexp-prototype','mlir-typed-regexp-match-escape','mlir-typed-regexp-records-mutation','mlir-typed-regexp-records-escape','mlir-typed-string-replace-prototype','mlir-typed-regexp-returns-escape','mlir-typed-string-regexp-union-fake','mlir-typed-string-regexp-union-missing','mlir-typed-regexp-method-arguments-fake','mlir-typed-regexp-replacement-hook','mlir-typed-regexp-replacement-callback','mlir-typed-regexp-editor-hook','mlir-typed-regexp-rule-tables-layout','mlir-typed-regexp-rule-tables-mutation','mlir-typed-regexp-callbacks-fake','mlir-typed-math-extrema-mutation','mlir-typed-regexp-arrays-null','mlir-typed-regexp-array-undefined-search','mlir-typed-regexp-closures-mutable','mlir-typed-regexp-closures-escape','mlir-typed-regexp-closure-fields-write','mlir-typed-regexp-closure-fields-targets','mlir-typed-regexp-shared-records-write-targets','mlir-typed-regexp-record-spread-overwrite-effect','mlir-typed-regexp-record-spread-method','mlir-typed-regexp-record-results-missing','mlir-typed-regexp-record-results-escape','mlir-typed-regexp-record-results-layout')){
            $previous=$ErrorActionPreference
            $rejectedAssembly="$directory/Rejected.dll"
            $rejectedDump="$directory/Rejected.mlir"
            $sentinel="preserve existing outputs"
            [IO.File]::WriteAllText($rejectedAssembly, $sentinel)
            [IO.File]::WriteAllText($rejectedDump, $sentinel)
            try {
                $ErrorActionPreference='Continue'
                $diagnostic=(& dotnet compiler/bin/Release/net10.0/tsnetc.dll --no-dynamic --emit-mlir $rejectedDump $source $rejectedAssembly 2>&1) -join "`n"
                if($LASTEXITCODE -eq 0 -or $diagnostic -notmatch 'Dynamic code is disabled'){throw "Typed compiler should reject $fixture"}
                if($fixture -eq 'mlir-typed-string-array-map-statements-undefined' -and
                    $diagnostic -notmatch 'The mapped string may be undefined'){
                    throw "Expected the typed string map to reject an undefined result"
                }
            } finally { $ErrorActionPreference=$previous }
            if([IO.File]::ReadAllText($rejectedAssembly) -cne $sentinel -or [IO.File]::ReadAllText($rejectedDump) -cne $sentinel){
                throw "Typed rejection overwrote an output: $fixture"
            }
            $options=@()
        }
        dotnet compiler/bin/Release/net10.0/tsnetc.dll @options --emit-mlir "$directory/selected.mlir" $source "$directory/App.dll"
        if($LASTEXITCODE){throw "Typed or compatibility compilation failed: $fixture"}
        if($fixture -eq 'mlir-typed-callback-missing-lazy'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $method=[regex]::Match($typedOutput,'(?ms)^  func.func (?:private )?@invoke_f\d+\(.*?^  \}').Value
            if(!$method.Contains('!tsnet.clr_record<') -or
                !$method.Contains('"tsnet.clr_record_read"(') -or
                $method -match 'call @argument_f\d+|call @__tsnet_call|call @__tsnet_index_get'){
                throw 'Expected the closed missing callback to skip its argument in typed code'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and no-dynamic compilation emitted different missing-callback code'
            }
        }
        if($fixture -eq 'mlir-typed-callback-mixed-omission'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $method=[regex]::Match($typedOutput,'(?ms)^  func.func (?:private )?@invoke_f\d+\(.*?^  \}').Value
            if(!$method.Contains('"tsnet.clr_record_read"(') -or
                !$method.Contains('"tsnet.clr_delegate_present"(') -or
                !$method.Contains('"tsnet.clr_delegate_call"(') -or
                $method -notmatch '(?s)cf\.cond_br.*call @argument_f\d+'){
                throw 'Expected a typed conditional callback with lazy arguments'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and no-dynamic compilation emitted different optional-callback code'
            }
        }
        if($fixture -in @('mlir-typed-callback-records','mlir-shape-callback-signatures','mlir-typed-callback-void-return-compat')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $entryNames=if($fixture -eq 'mlir-shape-callback-signatures'){@('invokeFirst','invokeSecond','readNumber','readString','readBoolean','writeAny','writeOptionalAny')}elseif($fixture -eq 'mlir-typed-callback-void-return-compat'){@('invoke')}else{@('visit')}
            foreach($entryName in $entryNames){
                $entry=[regex]::Match($typedOutput,"(?ms)^  func.func (?:private )?@$entryName`_f\d+\(.*?^  \}").Value
                if(!$entry.Contains('!tsnet.clr_record<') -or
                    !$entry.Contains('"tsnet.clr_record_read"(') -or
                    !$entry.Contains('"tsnet.clr_delegate_call"(') -or
                    $entry.Contains('call @__tsnet_index_get(') -or $entry.Contains('tsnet.make_function')){
                    throw 'Expected structural callback fields to use a typed record and delegates'
                }
            }
            if($fixture -eq 'mlir-typed-callback-void-return-compat' -and
                !$typedOutput.Contains('!tsnet.clr_delegate<(!tsnet.number) -> !tsnet.number>')){
                throw 'Expected a value-returning function to keep its delegate return type in a void callback slot'
            }
            if($fixture -eq 'mlir-shape-callback-signatures' -and
                (!$typedOutput.Contains('!tsnet.clr_delegate<(!tsnet.value) -> !tsnet.number>') -or
                 !$typedOutput.Contains('!tsnet.clr_delegate<(!tsnet.value) -> ()>'))){
                throw 'Expected any callbacks to use the CLR value ABI'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and no-dynamic compilation emitted different callback-record code'
            }
        }
        if($fixture -eq 'mlir-nested-typed-callback-record-state'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            foreach($name in @('parse','start','report','add','update')){
                if($typedOutput -notmatch "(?m)^  func.func (?:private )?@$name`_f\d+\("){
                    throw "Expected typed local method $name"
                }
            }
            if($typedOutput -notmatch '!tsnet.clr_record_list<' -or
                $typedOutput -notmatch '"tsnet.clr_delegate_call"\(' -or
                $typedOutput -match 'tsnet.make_function|call @__tsnet_index_get\('){
                throw 'Expected typed record, list, and callback operations'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and no-dynamic compilation emitted different visitor code'
            }
        }
        if($fixture -eq 'mlir-default-captured-visitor-list'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $method=[regex]::Match($typedOutput,'(?ms)^  func.func @collect_f\d+\(.*?^  \}').Value
            if(!$method -or $method -notmatch '"tsnet.clr_record_new"\(' -or
                $method -notmatch '"tsnet.clr_record_write"\(' -or
                $method -notmatch '"tsnet.clr_record_equal"\(' -or
                $method -match 'call @__tsnet_frame_'){
                throw 'Expected a typed visitor state initialized after the array default'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and no-dynamic compilation emitted different defaulted visitor code'
            }
        }
        if($fixture -eq 'mlir-typed-record-predicate-scalar-captures'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different captured-predicate code'
            }
            $method=[regex]::Match($typedOutput,'(?ms)^  func.func (?:private )?@TokenListChecker_changedBetweenPredicates_f\d+\(.*?^  \}').Value
            if(!$method -or $method.Contains('!tsnet.value') -or $method.Contains('parent_environment') -or
                $method.Contains('tsnet.make_function')){
                throw 'Expected captured scalar predicates to use the typed caller frame'
            }
        }
        if($fixture -eq 'mlir-typed-string-array-reassignment'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_slice_string_array\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_read_string_index\('){
                throw 'Expected typed slices and string reads with inferred numeric indices'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different array and index code'
            }
        }
        if($fixture -eq 'mlir-typed-class-helper-arguments'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '(?m)^  func.func @forward_f\d+\([^\r\n]+!tsnet.clr_record<' -or
                $typedOutput -notmatch 'func.call @Counter_add_f\d+\('){
                throw 'Expected a typed class argument and a direct method call'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different class arguments'
            }
        }
        if($fixture -eq 'mlir-typed-class-instance-fields'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '"tsnet\.clr_record_read"\([^\r\n]+ -> !tsnet\.clr_record<' -or
                $typedOutput -notmatch 'func\.call @Tokenizer_scan_f\d+\(' -or
                $typedOutput -notmatch 'func\.call @ReverseTokenizer_scan_f\d+\('){
                throw 'Expected CLR field reads and direct calls on both field types'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different class field code'
            }
        }
        if($fixture -eq 'mlir-typed-class-reference-initializer'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '= !tsnet\.clr_record<\{"[^"\r\n]+" = !tsnet\.clr_class<' -or
                $typedOutput -notmatch 'func\.call @Child_add_f\d+\(' -or
                $typedOutput -notmatch '"tsnet\.clr_record_read"\(' -or
                $typedOutput -match 'call @__tsnet_property_get'){
                throw 'Expected a typed child reference with direct reads and method calls'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different child reference code'
            }
        }
        if($fixture -eq 'mlir-typed-class-constructor-reference'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $method=[regex]::Match($typedOutput,'(?ms)^  func.func private @Parent_add_f\d+\(.*?^  \}').Value
            if($typedOutput -notmatch '= !tsnet\.clr_record<\{"[^"\r\n]+" = !tsnet\.clr_class<' -or
                !$method.Contains('func.call @Child_add_') -or $method.Contains('clr_record_missing') -or
                $method.Contains('__tsnet_require_property_receiver') -or $method.Contains('__tsnet_property_get')){
                throw 'Expected constructor-assigned class fields to use direct reads and calls without missing-value checks'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different constructor-assigned class fields'
            }
        }
        if($fixture -eq 'mlir-typed-class-parameter-link'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $method=[regex]::Match($typedOutput,'(?ms)^  func.func (?:private )?@Parent_run_f\d+\(.*?^  \}').Value
            if($typedOutput -notmatch '= !tsnet\.clr_record<\{"[^"\r\n]+" = !tsnet\.clr_class<' -or
                !$method.Contains('func.call @Child_add_') -or !$method.Contains('"tsnet.clr_record_read"') -or
                $method.Contains('__tsnet_property_get')){
                throw 'Expected a constructor parameter to become a typed class field with direct reads and calls'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different constructor parameter code'
            }
        }
        if($fixture -eq 'mlir-typed-generic-class-parameter-link'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '= !tsnet\.clr_record<\{"[^"\r\n]+" = !tsnet\.clr_class<' -or
                $typedOutput -match 'call @__tsnet_property_get|call @__tsnet_call'){
                throw 'Expected a generic class field to use the proven typed class reference'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different generic class field code'
            }
        }
        if($fixture -eq 'mlir-typed-class-constructor-reference-missing-branch'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $method=[regex]::Match($typedOutput,'(?ms)^  func.func private @Parent_read_f\d+\(.*?^  \}').Value
            if(!$method.Contains('clr_record_missing') -or !$method.Contains('__tsnet_require_property_receiver') -or
                $method.Contains('__tsnet_property_get')){
                throw 'Expected a direct class field read with a missing-value check when the constructor may leave it unset'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different possibly-missing class fields'
            }
        }
        if($fixture -eq 'mlir-typed-class-uninitialized-record-field'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $method=[regex]::Match($typedOutput,'(?ms)^  func.func private @Holder_matches_f\d+\(.*?^  \}').Value
            if($method -notmatch '!tsnet\.clr_record<' -or
                !$method.Contains('func.call @__tsnet_require_property_receiver(') -or
                $method.Contains('__tsnet_property_get')){
                throw 'Expected an uninitialized record field to use direct reads with a missing-value check'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different uninitialized record fields'
            }
        }
        if($fixture -eq 'mlir-typed-linked-record-fields'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '"tsnet\.clr_record_write"[^\r\n]+\(!tsnet\.clr_class<[^\r\n]+!tsnet\.clr_record<' -or
                $typedOutput -notmatch 'func.call @__tsnet_require_property_receiver\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_require_field_receiver\(' -or
                $typedOutput -notmatch 'func.call @Tokenizer_total_f\d+\('){
                throw 'Expected a linked CLR record store, direct method calls and missing receiver checks'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different linked record code'
            }
        }
        if($fixture -eq 'mlir-typed-linked-record-forward'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '"tsnet\.clr_record_write"[^\r\n]+\(!tsnet\.clr_class<[^\r\n]+!tsnet\.clr_record<' -or
                $typedOutput.Contains('call @__tsnet_class_field(') -or
                $typedOutput.Contains('call @__tsnet_index_get(')){
                throw 'Expected the forwarded Rules record to use a direct CLR class field'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different forwarded record code'
            }
        }
        if($fixture -eq 'mlir-typed-linked-rule-groups'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '"tsnet\.static_read"[^\r\n]+ -> !tsnet\.clr_record<' -or
                $typedOutput -notmatch '"tsnet\.clr_record_write"[^\r\n]+!tsnet\.clr_record<[^\r\n]+>, !tsnet\.clr_record<' -or
                $typedOutput -notmatch 'func.call @Tokenizer_scan_f\d+\('){
                throw 'Expected typed loads and stores of shared rule groups'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different rule group code'
            }
        }
        if($fixture -in 'mlir-typed-class-prototype-method-comparison','mlir-typed-class-prototype-method-receiver'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -match 'func\.call @__tsnet_(property_get|method_|frame_)' -or
                $typedOutput -notmatch '"tsnet\.static_check"'){
                throw 'Expected checked prototype comparisons without dynamic lookups'
            }
            if($fixture -eq 'mlir-typed-class-prototype-method-comparison' -and
                $typedOutput -notmatch 'func\.call @__tsnet_match_require_numbered_capture_write\('){
                throw 'Expected a typed regex capture write alongside the closed prototype comparisons'
            }
            if($fixture -eq 'mlir-typed-class-prototype-method-receiver'){
                $prototypeFirst=[regex]::Match($typedOutput,'(?sm)func\.func private @Tokenizer_prototypeFirst_f\d+\(.*?^(?:  })').Value
                $instanceFirst=[regex]::Match($typedOutput,'(?sm)func\.func private @Tokenizer_instanceFirst_f\d+\(.*?^(?:  })').Value
                if($prototypeFirst -notmatch '(?s)"tsnet\.static_check".*func\.call @__tsnet_require_property_receiver\(' -or
                    $instanceFirst -notmatch '(?s)func\.call @__tsnet_require_property_receiver\(.*"tsnet\.static_check"'){
                    throw 'Expected class initialization and receiver checks in operand order'
                }
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different prototype comparisons'
            }
        }
        if($fixture -eq 'mlir-typed-linked-regex-records'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '"tsnet\.clr_record_read"[^\r\n]+ -> !tsnet\.regexp ' -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_test\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_set_last_index\('){
                throw 'Expected typed regex fields and direct regex operations'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different regex record code'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-record-predicate'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '!tsnet\.clr_record<' -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_test\('){
                throw 'Expected typed record fields and a direct regex predicate'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different regex predicate code'
            }
        }
        if($fixture -eq 'mlir-static-regexp-getter-predicate'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.call @RuleProvider_get_rules_f\d+\(' -or
                $typedOutput -notmatch 'func\.call @__tsnet_regexp_test\('){
                throw 'Expected a typed static getter result feeding the direct regex test'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different static getter regex code'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-callback-results'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '!tsnet\.clr_delegate<\(!tsnet\.number\) -> !tsnet\.regexp>' -or
                $typedOutput -notmatch 'func\.call @__tsnet_regexp_array_(read|write)\(' -or
                $typedOutput -notmatch 'tsnet\.clr_delegate_call'){
                throw 'Expected a typed regex callback and cache array in the returned closure'
            }
        }
        if($fixture -eq 'mlir-typed-imported-regexp-class-store'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '!tsnet\.clr_record<' -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_test\('){
                throw 'Expected a typed imported regex record and direct regex test'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different imported regex record code'
            }
        }
        if($fixture -eq 'mlir-typed-linked-regexp-profiles'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '"tsnet\.clr_record_read"[^\r\n]+\(!tsnet\.clr_class<[^\r\n]+ -> !tsnet\.clr_record<' -or
                $typedOutput -notmatch 'func.call @__tsnet_require_property_receiver\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_test\('){
                throw 'Expected a guarded typed rules field feeding the direct regex call'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different linked profile code'
            }
        }
        if($fixture -eq 'mlir-typed-linked-regexp-profile-helpers'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.call @forward_f\d+\([^\r\n]+: \(!tsnet\.clr_record<' -or
                $typedOutput -notmatch 'func\.call @inspect_f\d+\([^\r\n]+: \(!tsnet\.clr_record<' -or
                $typedOutput -notmatch 'func\.call @__tsnet_require_property_receiver\(' -or
                $typedOutput -notmatch 'func\.call @__tsnet_require_field_receiver\('){
                throw 'Expected direct helper calls with typed records and guards at field accesses'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different profile helper code'
            }
        }
        if($fixture -in @('mlir-typed-static-optional-record','mlir-typed-static-constructor-options','mlir-typed-static-linked-options')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func private @(?:Formatter_format|Parser_parse)_f\d+\([^\r\n]+: !tsnet\.clr_record<' -or
                ($fixture -ne 'mlir-typed-static-optional-record' -and
                 $typedOutput -notmatch 'func\.call @Parser_constructor_f\d+\(')){
                throw 'Expected typed options on a static method and a direct constructor call when forwarding'
            }
            if($fixture -eq 'mlir-typed-static-constructor-options' -and $typedOutput -match '@Parser_parseInline_f\d+\('){
                throw 'Expected the unused static method to be omitted'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different static options'
            }
        }
        if($fixture -eq 'mlir-typed-regex-rules-unused-getter'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $scan=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Tokenizer_loose_f\d+\(.*?^  \}').Value
            if($scan -notmatch 'func\.call @__tsnet_regexp_test\(' -or
                $typedOutput -match 'func\.func [^\r\n]*@Lexer_rules_f\d+|func.call @__tsnet_(method_|frame_)'){
                throw 'Expected direct regex tests and no unused getter in typed code'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different rules'
            }
        }
        if($fixture -eq 'mlir-typed-class-unused-static-getter'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @Reader_read_f\d+\(' -or
                $typedOutput -notmatch 'func\.call @__tsnet_regexp_test\(' -or
                $typedOutput -notmatch 'func.call @Reader_get_count_f\d+\(' -or $typedOutput -match '@Reader_get_rules_f\d+\('){
                throw 'Expected only the reachable static members'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different static members'
            }
        }
        if($fixture -eq 'mlir-typed-class-static-getter-regexp'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.call @Reader_get_rules_f\d+\(' -or
                $typedOutput -notmatch 'func\.call @__tsnet_regexp_test\('){
                throw 'Expected the live getter and regex test to have direct calls'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different regex getters'
            }
        }
        if($fixture -eq 'mlir-typed-class-unused-instance-method'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.call @Renderer_lineBreak_f\d+\(' -or
                $typedOutput -match '@Renderer_decorate_f\d+\('){
                throw 'Expected a direct call to the reachable instance method and no unused method'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different instance methods'
            }
        }
        if($fixture -eq 'mlir-typed-imported-class-methods'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.call @Renderer_render_f\d+\(' -or
                $typedOutput -notmatch 'func\.call @Renderer_addOffset_f\d+\(' -or
                $typedOutput -match '@(?:Renderer_hidden|unusedDependency)_f\d+\('){
                throw 'Expected direct calls to both reachable methods and no unused dependency'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different imported methods'
            }
        }
        if($fixture -in @('mlir-typed-class-scalar-record-results','mlir-typed-class-computed-string-results')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $methods=if($fixture -eq 'mlir-typed-class-computed-string-results'){@('render', 'missing')}else{@('destructure', 'field', 'maybe')}
            foreach($method in $methods){
                if($typedOutput -notmatch "func\.func private @Renderer_${method}_f\d+\([^\r\n]+ -> !tsnet\.optional_string"){
                    throw "Expected a typed string return from $method"
                }
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different class method results'
            }
        }
        if($fixture -eq 'mlir-typed-static-local-string-results'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            foreach($method in @('parse', 'render', 'first')){
                if($typedOutput -notmatch "func\.func private @Parser_${method}_f\d+\([^\r\n]+ -> !tsnet\.optional_string"){
                    throw "Expected a typed string local returned by $method"
                }
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different local string results'
            }
        }
        if($fixture -eq 'mlir-typed-static-scalar-results'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func private @Joiner_join_f\d+\([^\r\n]+\) -> !tsnet\.optional_string' -or
                $typedOutput -notmatch 'func\.func private @Formatter_format_f\d+\([^\r\n]+\) -> !tsnet\.optional_string' -or
                $typedOutput -notmatch 'func\.func private @Formatter_flag_f\d+\([^\r\n]+\) -> !tsnet\.optional_boolean'){
                throw 'Expected typed return values from joins, forwarded calls, and boolean branches'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different static return values'
            }
        }
        if($fixture -eq 'mlir-typed-static-array-parameters'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func private @Counter_count_f\d+\([^\r\n]+: !tsnet\.string_array' -or
                $typedOutput -notmatch 'func\.func private @Counter_sum_f\d+\([^\r\n]+: !tsnet\.numeric_array' -or
                $typedOutput -notmatch 'func\.func private @Counter_read_f\d+\([^\r\n]+: !tsnet\.uint8_array'){
                throw 'Expected typed static array parameters'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different static array calls'
            }
        }
        if($fixture -eq 'mlir-typed-nullable-string-records'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func @token_f\d+\([^\r\n]+\) -> !tsnet\.clr_record<\{[^\r\n]+!tsnet\.primitive_value' -or
                $typedOutput -notmatch 'func\.call @__tsnet_primitive_null\(' -or
                $typedOutput -notmatch 'func\.call @__tsnet_primitive_is_null\(' -or
                $typedOutput -notmatch 'func\.call @__tsnet_primitive_is_undefined\('){
                throw 'Expected distinct tagged null and undefined checks on the typed result'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different nullable string records'
            }
        }
        if($fixture -eq 'mlir-typed-forwarded-link-dictionaries'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.call @store_f\d+\([^)]*\) : \(!tsnet\.clr_record_map' -or
                $typedOutput -notmatch 'func\.call @Tokenizer_reflink_f\d+\([^)]*\) : \([^\r\n]*!tsnet\.clr_record_map' -or
                $typedOutput -notmatch 'func\.call @outputLink_f\d+\([^)]*\) : \(!tsnet\.clr_record<' -or
                $typedOutput -notmatch '"tsnet\.clr_record_map_write"' -or
                $typedOutput -notmatch '"tsnet\.clr_record_map_read"'){
                throw 'Expected the typed link dictionary to pass through ordinary and class method calls'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different forwarded dictionary calls'
            }
        }
        if($fixture -eq 'mlir-typed-forwarded-link-entries-missing'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.call @href_f\d+\([^)]*\) : \(!tsnet\.clr_record<' -or
                $typedOutput -notmatch 'func\.call @__tsnet_require_property_receiver'){
                throw 'A direct record call must retain the missing receiver check'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different missing receiver checks'
            }
        }
        if($fixture -eq 'mlir-typed-class-union-list-attachments'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '(?m)(%v\d+) = "tsnet\.clr_list_upcast"[^\r\n]+!tsnet\.optional_string[^\r\n]+\r?\n\s+%v\d+ = func\.call @Lexer_render_f\d+\(\1\)' -or
                $typedOutput -notmatch '!tsnet\.clr_record_map'){
                throw 'Expected the attached list to pass its typed optional rows directly to the renderer'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different attached union lists'
            }
        }
        if($fixture -eq 'mlir-typed-class-list-attachments'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet\.class_list_bases' -or
                $typedOutput -notmatch '"tsnet\.clr_list_upcast"' -or
                $typedOutput -notmatch '"tsnet\.clr_record_map_read"' -or
                $typedOutput -notmatch '"tsnet\.clr_record_map_write"' -or
                $typedOutput -notmatch 'func\.call @Parser_parse_f\d+\([^)]*\) : \(!tsnet\.clr_record_list' -or
                $typedOutput -match '"tsnet\.clr_list_copy"'){
                throw 'Expected the original class-owned list and a typed attached dictionary'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different class list attachments'
            }
        }
        if($fixture -eq 'mlir-typed-class-list-returns'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func private @Lexer_result_f\d+\([^\r\n]+\) -> !tsnet\.clr_record_list' -or
                $typedOutput -notmatch 'func\.func private @Lexer_lex_f\d+\([^\r\n]+\) -> !tsnet\.clr_record_list' -or
                $typedOutput -notmatch 'func\.call @Parser_parse_f\d+\([^)]*\) : \(!tsnet\.clr_record_list' -or
                $typedOutput -match '"tsnet\.clr_list_copy"'){
                throw 'Expected the original record list to pass from Lexer to Parser'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different class list returns'
            }
        }
        if($fixture -eq 'mlir-typed-class-union-record-lists'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.call @Renderer_join_f\d+\([^\r\n]+!tsnet\.clr_record_list<' -or
                $typedOutput -notmatch '"tsnet\.clr_record_read"[^\r\n]+ -> !tsnet\.optional_string ' -or
                $typedOutput -notmatch '"tsnet\.clr_record_read"[^\r\n]+ -> !tsnet\.optional_boolean '){
                throw 'Expected direct calls and optional fields on class-owned list records'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different class-owned union lists'
            }
        }
        if($fixture -eq 'mlir-typed-class-list-guarded-producers-destructuring'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $body=[regex]::Match($typedOutput,'(?ms)^  func\.func private @TextRenderer_text_f\d+\([^\r\n]+!tsnet\.clr_record<.*?^  \}').Value
            if(!$body.Contains('"tsnet.clr_record_read"') -or $typedOutput -notmatch 'func\.call @TextRenderer_text_f\d+\('){
                throw 'Expected a direct call and field read when destructuring a guarded producer row'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different guarded record destructuring'
            }
        }
        if($fixture -eq 'mlir-typed-class-list-guarded-producers'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $body=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Queue_add_f\d+\(.*?^  \}').Value
            if($body -notmatch '(?s)func\.call @textToken_f\d+\([^\r\n]+ -> !tsnet\.clr_record<.*?"tsnet\.clr_record_equal".*?cf\.cond_br.*?"tsnet\.clr_list_append"'){
                throw 'Expected a typed producer result guarded before the append'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different guarded record pushes'
            }
        }
        if($fixture -eq 'mlir-typed-guarded-mutable-records'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $body=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Lexer_append_f\d+\(.*?^  \}').Value
            if([regex]::Matches($body,'func\.call @readToken_f\d+\([^\r\n]+ -> !tsnet\.clr_record<').Count -ne 2 -or
                [regex]::Matches($body,'"tsnet\.clr_list_append"').Count -ne 2 -or
                $body -match 'func\.call @__tsnet_(?:call|invoke|truthy)\('){
                throw 'Expected two typed producer calls with guarded record appends'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different mutable record guards'
            }
        }
        if($fixture -eq 'mlir-typed-class-list-record-producers'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if([regex]::Matches($typedOutput,'func\.call @text_f\d+\([^\r\n]+ -> !tsnet\.clr_record<').Count -ne 2 -or
                $typedOutput -notmatch 'func\.call @lineBreak_f\d+\([^\r\n]+ -> !tsnet\.clr_record<' -or
                $typedOutput -notmatch '"tsnet\.clr_list_append"[^\r\n]+!tsnet\.optional_string'){
                throw 'Expected typed producer calls and append operations on the class list'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different class list producers'
            }
        }
        if($fixture -eq 'mlir-typed-class-list-arguments'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $body=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Builder_addThenReset_f\d+\(.*?^  \}').Value
            if($body -notmatch '(?s)(%v\d+) = "tsnet\.clr_record_read".*?func\.call @Builder_reset_f\d+\(.*?func\.call @Builder_add_f\d+\(\1,' -or
                $typedOutput -notmatch 'func\.func private @Builder_add_f\d+\([^\r\n]+!tsnet\.clr_record_list<'){
                throw 'Expected the original field list to be loaded before reset and passed directly'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different field list arguments'
            }
        }
        if($fixture -eq 'mlir-typed-optional-list-record-fields'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $projection=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Tokens_lastType_f\d+\(.*?^  \}').Value
            if($projection -notmatch '"tsnet\.clr_list_read"[^\r\n]+null_on_missing = true' -or
                $projection -notmatch '"tsnet\.clr_record_read"[^\r\n]+ -> !tsnet\.optional_string' -or
                $projection -match 'func\.call @__tsnet_(?:get|call|invoke|nullish)\('){
                throw 'Expected an optional typed field read from the list'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different optional list fields'
            }
        }
        if($fixture -eq 'mlir-typed-save-row-from-list-parameter'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $sample=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Lexer_sample_f\d+\([^\r\n]+!tsnet\.clr_record_list<.*?^  \}').Value
            if($sample -notmatch '"tsnet\.clr_list_read"[^\r\n]+null_on_missing = true' -or
                $sample -notmatch '"tsnet\.clr_record_write"[^\r\n]+field = "\\6C\\61\\73\\74\\54\\6F\\6B\\65\\6E"[^\r\n]+!tsnet\.clr_record<' -or
                $sample -match 'func\.call @__tsnet_(property_get|method_|frame_)'){
                throw 'Expected the list parameter to supply the saved row directly'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different saved list rows'
            }
        }
        if($fixture -eq 'mlir-typed-saved-list-record'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            foreach($method in 'append','relay'){
                $save=[regex]::Match($typedOutput,"(?ms)^  func\.func private @Lexer_${method}_f\d+\(.*?^  \}").Value
                if($save -notmatch '"tsnet\.clr_list_read"[^\r\n]+null_on_missing = true' -or
                    $save -notmatch '"tsnet\.clr_record_write"[^\r\n]+field = "\\6C\\61\\73\\74\\54\\6F\\6B\\65\\6E"[^\r\n]+!tsnet\.clr_record<' -or
                    $save -match 'func\.call @__tsnet_(?:get|set|call|invoke)\('){
                    throw "Expected $method to store the typed list row directly in the state field"
                }
            }
            $fresh=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Lexer_useFresh_f\d+\(.*?^  \}').Value
            if($fresh -notmatch '"tsnet\.clr_list_new"[^\r\n]+ -> !tsnet\.clr_record_list<' -or
                $fresh -notmatch 'func\.call @Lexer_save_f\d+\('){
                throw 'Expected each explicit empty list to be created at its call site'
            }
            foreach($method in 'Lexer_useLocal','Tokenizer_collect'){
                $local=[regex]::Match($typedOutput,"(?ms)^  func\.func private @${method}_f\d+\(.*?^  \}").Value
                if([regex]::Matches($local,'"tsnet\.clr_list_new"[^\r\n]+ -> !tsnet\.clr_record_list<').Count -ne 1 -or
                    [regex]::Matches($local,'func\.call @Lexer_save_f\d+\(').Count -ne 2){
                    throw "Expected $method to create a typed list once and reuse it across calls"
                }
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different saved list fields'
            }
        }
        if($fixture -eq 'mlir-typed-class-list-forwarded-record-results'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $push=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Lexer_push_f\d+\(.*?^  \}').Value
            if($push -notmatch 'func\.call @createToken_f\d+[^\r\n]+ -> !tsnet\.clr_record<' -or
                $push -notmatch 'func\.call @forwardToken_f\d+[^\r\n]+ -> !tsnet\.clr_record<' -or
                $push -notmatch '"tsnet\.clr_list_read"[^\r\n]+null_on_missing = true' -or
                $push -match 'func\.call @__tsnet_(method_|frame_)'){
                throw 'Expected both factories and saved list items to use typed records'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different factory results'
            }
        }
        if($fixture -eq 'mlir-typed-class-list-child-initializers'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $heading=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Lexer_heading_f\d+\(.*?^  \}').Value
            $returnedList='(?m)^\s+(?<list>%\w+) = func\.call @Lexer_inline_f\d+[^\r\n]+ -> !tsnet\.clr_record_list[^\r\n]*\r?\n'
            $storeList='\s+"tsnet\.clr_record_write"\(%\w+, \k<list>\) \{field = "\\74\\6F\\6B\\65\\6E\\73"'
            if($heading -notmatch ($returnedList + $storeList) -or
                $typedOutput -match 'func.call @__tsnet_(method_|frame_)'){
                throw 'Expected a direct call returning the list stored in the heading'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different child lists'
            }
        }
        if($fixture -eq 'mlir-typed-class-list-optional-child-lists'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $length=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Lexer_readChildLength_f\d+\(.*?^  \}').Value
            $childRead='"tsnet\.clr_record_read"[^\r\n]+field = "\\74\\6F\\6B\\65\\6E\\73"[^\r\n]+ -> !tsnet\.clr_record_list<'
            if($length -notmatch $childRead -or $length -notmatch 'func\.call @__tsnet_require_property_receiver\(' -or
                $length -notmatch '"tsnet\.clr_list_count"\(' -or $typedOutput -match 'func.call @__tsnet_(method_|frame_)'){
                throw 'Expected a typed child list read with a receiver check for an omitted field'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different optional child lists'
            }
        }
        if($fixture -eq 'mlir-typed-queued-list-parameters'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $enqueue=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Parser_enqueue_f\d+\(.*?^  \}').Value
            if($enqueue -notmatch '@Parser_enqueue_f\d+\([^\r\n]+: !tsnet\.clr_record_list<[^\r\n]+\) -> !tsnet\.clr_record_list<' -or
                $enqueue -notmatch '"tsnet\.clr_record_write"[^\r\n]+field = "\\74\\6F\\6B\\65\\6E\\73"[^\r\n]+!tsnet\.clr_record_list<' -or
                $enqueue -notmatch '"tsnet\.clr_list_new"\(' -or $typedOutput -match 'func.call @__tsnet_(method_|frame_)'){
                throw 'Expected enqueue to accept, store and return the typed list with a fresh default'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different queued lists'
            }
        }
        if($fixture -eq 'mlir-typed-queued-empty-lists'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $enqueue=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Lexer_inline_f\d+\(.*?^  \}').Value
            $drain=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Lexer_drain_f\d+\(.*?^  \}').Value
            if($enqueue -notmatch '"tsnet\.clr_list_new"\(' -or $enqueue -notmatch '"tsnet\.clr_record_write"[^\r\n]+field = "\\74\\6F\\6B\\65\\6E\\73"' -or
                $drain -notmatch '"tsnet\.clr_list_append"\(' -or $typedOutput -match 'func.call @__tsnet_(method_|frame_)'){
                throw 'Expected independently allocated typed lists shared by their queue entries and headings'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different initially empty queued lists'
            }
        }
        if($fixture -eq 'mlir-typed-finally'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if([regex]::Matches($typedOutput,'"tsnet\.try_finally"\(').Count -lt 6 -or
                $typedOutput -notmatch '"tsnet\.end_finally"\(' -or
                $typedOutput -match '"tsnet\.try"\(|func\.call @__tsnet_rethrow\('){
                throw 'Expected typed finalizers without boxed exception completions'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different finalizers'
            }
        }
        if($fixture -eq 'mlir-typed-recursive-queue'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $link=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Lexer_link_f\d+\(.*?^  \}').Value
            if([regex]::Matches($link,'func\.call @Lexer_scan_f\d+\([^\r\n]+ -> !tsnet\.clr_record_list<[^\r\n]+"self_list"').Count -ne 2 -or
                $link -notmatch '"tsnet\.clr_record_write"[^\r\n]+field = "\\74\\6F\\6B\\65\\6E\\73"[^\r\n]+"self_list"' -or
                $link -notmatch 'func\.call @__tsnet_primitive_null\(\)' -or
                $typedOutput -match 'func\.call @__tsnet_(property_get|method_|frame_)'){
                throw 'Expected the queued row to contain the typed scanner result and nullable title'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different recursive queue code'
            }
        }
        if($fixture -eq 'mlir-recursive-self-list-push'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $method=[regex]::Match($typedOutput,'(?ms)^  func.func @makeNode_f\d+\(.*?^  \}').Value
            if(!$method -or $method -notmatch '"tsnet.clr_record_new"\(' -or
                $method -notmatch '"tsnet.clr_list_append"\(' -or
                $method -match 'call @__tsnet_object_fields\('){
                throw 'Expected a typed recursive record and a direct list append'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and no-dynamic compilation emitted different recursive list code'
            }
        }
        if($fixture -eq 'mlir-recursive-self-list-missing-comparison'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $method=[regex]::Match($typedOutput,'(?ms)^  func.func @makeNode_f\d+\(.*?^  \}').Value
            if(!$method -or $method -notmatch '"tsnet.clr_record_new"\(' -or
                $method -notmatch '"tsnet.clr_list_append"\(' -or
                $typedOutput -notmatch '"tsnet.clr_record_missing"\(' -or
                $typedOutput -match 'call @__tsnet_object_fields\('){
                throw 'Expected a typed recursive record and missing-parent comparison'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and no-dynamic compilation emitted different recursive comparison code'
            }
        }
        if($fixture -eq 'mlir-recursive-compatible-shape-views'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $method=[regex]::Match($typedOutput,'(?ms)^  func.func @makeTree_f\d+\(.*?^  \}').Value
            if(!$method -or $method -notmatch '"tsnet.clr_record_new"\(' -or
                $method -notmatch '"tsnet.clr_list_append"\(' -or
                $typedOutput -match 'call @__tsnet_object_fields\('){
                throw 'Expected both recursive TypeScript views to use one CLR record layout'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and no-dynamic compilation emitted different recursive view code'
            }
        }
        if($fixture -eq 'mlir-recursive-deleted-parent'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $method=[regex]::Match($typedOutput,'(?ms)^  func.func @makeTree_f\d+\(.*?^  \}').Value
            if(!$method -or $method -notmatch '"tsnet.clr_record_new"\(' -or
                $method -notmatch '"tsnet.clr_record_write"\(' -or
                $method -notmatch '"tsnet.clr_record_missing"\(' -or
                $typedOutput -match 'call @__tsnet_object\('){
                throw 'Expected deletion to clear the typed recursive parent field'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and no-dynamic compilation emitted different recursive deletion code'
            }
        }
        if($fixture -eq 'mlir-typed-recursive-returned-lists'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $parse=[regex]::Match($typedOutput,'(?ms)^  func\.func @parse_f\d+\(.*?^  \}').Value
            if($parse -notmatch '@parse_f\d+\([^\r\n]+: !tsnet\.clr_record_list<[^\r\n]+ -> !tsnet\.clr_record_list<' -or
                $parse -notmatch '"tsnet\.clr_list_new"\(\)' -or
                $parse -notmatch '"tsnet\.try_finally"\(' -or
                $parse -notmatch '"tsnet\.leave_protected"[^\r\n]+!tsnet\.clr_record_list<' -or
                [regex]::Matches($parse,'func\.call @parse_f\d+\([^\r\n]+ -> !tsnet\.clr_record_list<').Count -ne 1 -or
                $parse -notmatch '"tsnet\.clr_record_write"[^\r\n]+field = "\\63\\68\\69\\6C\\64\\72\\65\\6E"[^\r\n]+"self_list"' -or
                $parse -match 'func\.call @__tsnet_(method_|frame_|property_get)'){
                throw 'Expected the recursive call result to be stored in the typed child-list field'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different recursive list code'
            }
        }
        if($fixture -eq 'mlir-typed-queued-list-null-extension'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $worker=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Lexer__f\d+\([^\r\n]+: !tsnet\.clr_record_list<.*?^  \}').Value
            if([regex]::Matches($worker,'"tsnet\.clr_list_append"\(').Count -ne 1 -or
                $typedOutput -match 'func\.call @__tsnet_(method_|frame_|property_get)'){
                throw 'Expected the private method to append directly to the queued list after skipping the null extension'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different code for the null queue extension'
            }
        }
        if($fixture -eq 'mlir-typed-queued-list-fill'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $fill=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Lexer_fill_f\d+\(.*?^  \}').Value
            $makeText=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Lexer_makeText_f\d+\(.*?^  \}').Value
            $calls=[regex]::Matches($typedOutput,'func\.call @Lexer_fill_f\d+\([^\r\n]+!tsnet\.clr_record_list<')
            if($fill -notmatch '@Lexer_fill_f\d+\([^\r\n]+: !tsnet\.clr_record_list<' -or
                $fill -notmatch 'func\.call @Lexer_makeText_f\d+\([^\r\n]+ -> !tsnet\.clr_record<' -or
                $fill -notmatch 'func\.call @Lexer_tryMakeText_f\d+\([^\r\n]+ -> !tsnet\.clr_record<' -or
                $makeText -notmatch 'func\.call @Lexer_scan_f\d+\([^\r\n]+ -> !tsnet\.clr_record_list<' -or
                [regex]::Matches($fill,'"tsnet\.clr_list_append"\(').Count -ne 2 -or $calls.Count -ne 2 -or
                $typedOutput -match 'func.call @__tsnet_(method_|frame_)'){
                throw 'Expected typed producers to build child lists and append to the original queue lists'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different queued list calls'
            }
        }
        if($fixture -in @('mlir-typed-mixed-string-record-rows','mlir-typed-returned-token-list')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @tokenize_f\d+\([^\r\n]*\) -> !tsnet\.clr_record_list[^\r\n]*!tsnet\.optional_string' -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_test\(' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_|frame_)'){
                throw 'Expected one typed list layout for string fields and a direct regex test'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different string row layouts'
            }
        }
        if($fixture -eq 'mlir-typed-returned-list-initializers'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $returnedList='(?m)^\s+(?<list>%\w+) = func\.call @tokenize_f\d+[^\r\n]+ -> !tsnet\.clr_record_list[^\r\n]*\r?\n'
            $storeList='\s+"tsnet\.clr_record_write"\(%\w+, \k<list>\) \{field = "\\74\\6F\\6B\\65\\6E\\73"'
            if($typedOutput -notmatch ($returnedList + $storeList) -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_test\(' -or
                $typedOutput -match 'func.call @__tsnet_(method_|frame_)'){
                throw 'Expected the returned list itself in the typed tokens field'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different list initializers'
            }
        }
        if($fixture -in @('mlir-typed-returned-list-aliases','mlir-typed-returned-list-alias-chain')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $method=[regex]::Match($typedOutput,'(?ms)^  func.func @preserve_f\d+\(.*?^  \}').Value
            if(!$method -or $method -match '!tsnet\.value|func\.call @__tsnet_(record_field|method_|call_)' -or
                $typedOutput -match 'func.call @__tsnet_record_field' -or
                $typedOutput -notmatch 'func.call @preserve_f\d+\([^\r\n]*!tsnet\.clr_record_list'){
                throw 'Expected a typed identity-list function with direct calls'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different returned-list code'
            }
        }
        if($fixture -eq 'mlir-typed-forwarded-list-helper-chain'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            foreach($name in @('identity','forward')){
                $method=[regex]::Match($typedOutput,"(?ms)^  func.func @${name}_f\d+\(.*?^  \}").Value
                if(!$method -or $method -match '!tsnet\.value|func\.call @__tsnet_(record_field|method_|call_|index_get)' -or
                    $method -notmatch '!tsnet\.clr_record_list'){
                    throw "Expected $name to use the typed record-list ABI"
                }
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different forwarded-list code'
            }
        }
        if($fixture -eq 'mlir-typed-forwarded-regexp-fields'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if([regex]::Matches($typedOutput, 'func.call @__tsnet_regexp_create\(').Count -ne 1 -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_test\(' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_|frame_)'){
                throw 'Expected one regex shared between the module and the typed class field'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different forwarded regex fields'
            }
        }
        if($fixture -eq 'mlir-typed-record-regexp-predicates'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_regexp_test\(' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_|frame_)'){
                throw 'Expected typed regex tests inside record predicates'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different regex predicates'
            }
        }
        if($fixture -eq 'mlir-typed-record-list-filter'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '"tsnet\.clr_list_append"\([^\r\n]*!tsnet\.clr_record_list' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_)'){
                throw 'Expected filter to append directly to a typed record list'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different record filters'
            }
        }
        if($fixture -eq 'mlir-typed-nested-list-stores'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @tokenize_f\d+\([^\r\n]*\) -> !tsnet\.clr_record_list' -or
                $typedOutput -notmatch '"tsnet\.clr_record_write"\([^\r\n]*!tsnet\.clr_record_list' -or
                $typedOutput -notmatch '"tsnet\.clr_list_read"\([^\r\n]*\) : \(!tsnet\.clr_record_list' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_)'){
                throw 'Expected typed list stores and dense predicate reads'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different list stores'
            }
        }
        if($fixture -eq 'mlir-typed-class-list-field-initializers'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '"tsnet\.clr_list_new"\(\) : \(\) -> !tsnet\.clr_record_list' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_)'){
                throw 'Expected list fields and reset assignments to allocate typed record lists'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different list field initializers'
            }
        }
        if($fixture -eq 'mlir-typed-class-record-lists'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if(([regex]::Matches($typedOutput,'"tsnet\.clr_list_new"')).Count -ne 2 -or
                $typedOutput -notmatch '"tsnet\.clr_list_append"' -or
                $typedOutput -notmatch '"tsnet\.clr_list_remove_last"' -or
                $typedOutput -notmatch '"tsnet\.clr_list_read"[^\r\n]+null_on_missing'){
                throw 'Expected a typed list created in the constructor and replaced by a fresh list on reset'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different class list operations'
            }
        }
        if($fixture -eq 'mlir-typed-class-record-list-missing-write'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @replacement_fd+(' -or
                $typedOutput -notmatch 'func.call @__tsnet_require_field_receiver' -or
                $typedOutput -notmatch '"tsnet.clr_record_write"'){
                throw 'Expected a typed record write with the missing receiver check'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different class list writes'
            }
        }
        if($fixture -eq 'mlir-typed-list-attached-dictionaries'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet\.class_list_bases' -or
                $typedOutput -notmatch '"tsnet\.clr_list_upcast"' -or
                $typedOutput -notmatch '"tsnet\.clr_list_copy"' -or
                $typedOutput -notmatch 'func\.call @appendPlain_f\d+\([^)]*\) : \(!tsnet\.clr_record_list' -or
                $typedOutput -notmatch '"tsnet\.clr_record_map_read"' -or
                $typedOutput -match 'func\.call @__tsnet_index_(get|set)'){
                throw 'Expected an attached dictionary on the same list passed to appendPlain'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different attached list operations'
            }
        }
        if($fixture -eq 'mlir-typed-link-dictionaries'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '"tsnet\.clr_record_map_new"' -or
                $typedOutput -notmatch '"tsnet\.clr_record_map_read"' -or
                $typedOutput -notmatch '"tsnet\.clr_record_map_write"' -or
                $typedOutput -match 'func\.call @__tsnet_index_(get|set)'){
                throw 'Expected direct dictionary operations for links'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different dictionary operations'
            }
        }
        if($fixture -eq 'mlir-typed-surplus-method-arguments'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.call @Renderer_br_f\d+\(\)' -or
                $typedOutput -notmatch 'func\.call @Renderer_run_f\d+\(%v\d+\)'){
                throw 'Expected direct method calls with only their declared arguments'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different surplus argument calls'
            }
        }
        if($fixture -eq 'mlir-typed-nullable-class-method-argument'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $methods=[regex]::Matches($typedOutput,'(?ms)^  func\.func private @Parser_parseInline_f\d+\(.*?^  \}')
            $guarded=@($methods | Where-Object {$_.Value -match '"tsnet\.clr_record_equal"' -and
                $_.Value -match 'func\.call @Parser_parseInline_f\d+\('})
            if($methods.Count -ne 2 -or $guarded.Count -ne 1){
                throw 'Expected a missing renderer check and a direct call to the original method'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different renderer defaults'
            }
        }
        if($fixture -eq 'mlir-typed-copy-constructor-options'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $constructor=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Parser_constructor_f\d+\(.*?^  \}').Value
            if($constructor -notmatch '(?ms)^\s*(%v\d+) = "tsnet\.clr_record_read"[^\r\n]+ -> !tsnet\.clr_record<[^\r\n]+\r?\n.*?^\s*"tsnet\.clr_record_write"\(%v\d+, \1\)'){
                throw 'Expected the parser to store its existing options reference in the renderer'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different options assignments'
            }
        }
        if($fixture -eq 'mlir-typed-null-constructor-option-guard'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $render=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Parser_render_f\d+\(.*?^  \}').Value
            if($render -notmatch '"tsnet\.clr_record_read"\([^\r\n]+ -> !tsnet\.primitive_value' -or
                $render -match 'func\.call @__tsnet_(?:call|invoke|has_own|index_get)'){
                throw 'Expected the base field read without the disabled extension call'
            }
            $coalesced=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Parser_renderCoalesced_f\d+\(.*?^  \}').Value
            if($coalesced -notmatch '"tsnet\.clr_record_read"\([^\r\n]+ -> !tsnet\.primitive_value' -or
                $coalesced -notmatch 'func\.call @fallback_f\d+\(' -or
                $coalesced -match 'func\.call @(?:observe_f\d+|__tsnet_(?:call|invoke))'){
                throw 'Expected only the fallback call after reading the null extension field'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different extension guards'
            }
        }
        if($fixture -eq 'mlir-typed-constructor-option-backreference'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $render=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Renderer_render_f\d+\(.*?^  \}').Value
            if($render -notmatch '"tsnet\.clr_record_read"\([^\r\n]+ -> !tsnet\.clr_class<' -or
                $render -notmatch 'func\.call @Parser_decorate_f\d+\('){
                throw 'Expected the renderer to call its current parser through a CLR field'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different parser backreferences'
            }
        }
        if($fixture -eq 'mlir-typed-constructor-class-options'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $constructor=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Parser_constructor_f\d+\(.*?^  \}').Value
            if($constructor -notmatch '"tsnet\.clr_record_read"\([^\r\n]+ -> !tsnet\.clr_class<' -or
                $constructor -notmatch '"tsnet\.clr_record_equal"' -or
                $constructor -notmatch 'func\.call @Renderer_constructor_f\d+\(' -or
                $typedOutput -notmatch 'func\.call @Renderer_render_f\d+\('){
                throw 'Expected a nullable CLR renderer field and direct constructor and method calls'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different renderer options'
            }
        }
        if($fixture -eq 'mlir-typed-constructor-null-options'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '"tsnet\.clr_record_read"\([^\r\n]+ -> !tsnet\.primitive_value' -or
                $typedOutput -notmatch 'func\.call @__tsnet_primitive_null\('){
                throw 'Expected typed null storage in constructor options'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different null options'
            }
        }
        if($fixture -eq 'mlir-typed-shared-constructor-options'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $slot=[regex]::Match($typedOutput,'func\.call @makeDefaults_f\d+\([^\r\n]*\r?\n\s*"tsnet\.static_initialize"\([^\r\n]+\{slot = "(\d+)"\}').Groups[1].Value
            if(!$slot -or [regex]::Matches($typedOutput,'func\.call @makeDefaults_f\d+\(').Count -ne 2 -or
                [regex]::Matches($typedOutput,('"tsnet\.static_read"\(\) \{slot = "' + $slot + '"\}')).Count -ne 3){
                throw 'Expected one shared typed defaults slot and a separate factory call for explicit options'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different constructor defaults'
            }
        }
        if($fixture -eq 'mlir-typed-linked-classes'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '^module attributes \{tsnet\.class_layouts' -or
                $typedOutput -notmatch 'func\.func @forward_f\d+\([^\r\n]*!tsnet\.clr_class<' -or
                $typedOutput -notmatch 'func\.call @Lexer_bump_f\d+\(' -or
                $typedOutput -notmatch 'func\.call @__tsnet_require_property_receiver\('){
                throw 'Expected linked CLR classes, typed helper calls, and an unset-reference check'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different linked class code'
            }
        }
        if($fixture -in @('mlir-typed-union-record-lists','mlir-typed-union-record-lists-optional')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            foreach($operation in @('list_append','list_read','record_read','record_write')){
                if(!$typedOutput.Contains("`"tsnet.clr_$operation`"")){
                    throw "Expected a typed $operation operation"
                }
            }
            if($fixture.EndsWith('-optional')){
                foreach($storage in @('optional_string','optional_boolean','number')){
                    if($typedOutput -notmatch "`"tsnet\.clr_record_read`"[^\r\n]+ -> !tsnet\.$storage "){
                        throw "Expected a typed record field read yielding $storage"
                    }
                }
                if($typedOutput -notmatch 'func\.call @readText_f\d+\([^\r\n]+!tsnet\.clr_record<'){
                    throw 'Expected a direct call with the mixed row layout'
                }
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different union record list code'
            }
        }
        if($fixture -eq 'mlir-typed-method-default-record-lists'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $methods=[regex]::Matches($typedOutput,'func\.func private @Builder_add_f\d+\([^\r\n]+!tsnet\.clr_record_list<[^\r\n]+!tsnet\.number, [^\r\n]+!tsnet\.optional_boolean\)')
            if($methods.Count -ne 2 -or $typedOutput -match 'func\.call @__tsnet_is_undefined\('){
                throw 'Expected typed list, number, and boolean parameters in both methods'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different method array defaults'
            }
        }
        if($fixture -eq 'mlir-typed-list-parameter-destructuring'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func private @Renderer_render_f\d+\([^\r\n]+!tsnet\.clr_record<' -or
                $typedOutput -notmatch 'func\.call @__tsnet_require_property_receiver\(' -or
                $typedOutput -notmatch '"tsnet\.clr_record_read"' -or
                $typedOutput -match 'func\.call @__tsnet_destructure_'){
                throw 'Expected a guarded typed record parameter from a list'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different list parameter patterns'
            }
        }
        if($fixture -eq 'mlir-typed-record-parameters-destructuring'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func @describe_f\d+\([^\r\n]+!tsnet\.clr_record<' -or
                $typedOutput -notmatch 'func\.func private @TextRenderer_render_f\d+\([^\r\n]+!tsnet\.clr_record<' -or
                $typedOutput -notmatch '"tsnet\.clr_record_read"' -or
                $typedOutput -match 'func\.call @__tsnet_destructure_'){
                throw 'Expected direct field reads from typed record parameters'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different parameter binding code'
            }
        }
        if($fixture -eq 'mlir-typed-optional-record-pattern-fields'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            foreach($storage in @('optional_string', 'optional_boolean', 'number')){
                if($typedOutput -notmatch "`"tsnet\.clr_record_read`"[^\r\n]+ -> !tsnet\.$storage "){
                    throw "Expected a typed pattern field read yielding $storage"
                }
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different optional pattern fields'
            }
        }
        if($fixture -eq 'mlir-typed-generic-class-construction'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '"tsnet\.clr_record_new"' -or
                $typedOutput -notmatch 'func\.call @TextRenderer_render_f\d+\(' -or
                $typedOutput -notmatch 'func\.call @TextRenderer_count_f\d+\('){
                throw 'Expected CLR class construction and direct calls at both generic instantiations'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different generic class code'
            }
        }
        if($fixture -eq 'mlir-typed-class-method-arguments'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func private @Lexer_accept_f\d+\([^\r\n]*!tsnet\.clr_class<[^\r\n]*!tsnet\.clr_class<' -or
                $typedOutput -notmatch 'func\.func private @Tokenizer_useOwner_f\d+\([^\r\n]*!tsnet\.clr_class<' -or
                $typedOutput -notmatch 'func\.call @Lexer_accept_f\d+\(' -or
                $typedOutput -notmatch 'func\.call @Tokenizer_useOwner_f\d+\('){
                throw 'Expected direct method calls with typed class arguments'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different method arguments'
            }
        }
        if($fixture -eq 'mlir-typed-default-class-arguments'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $method=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Tokenizer_scan_f\d+\(.*?^  \}').Value
            if($typedOutput -notmatch 'func\.call @Parser_parse_f\d+\(' -or
                $typedOutput -notmatch 'func\.call @Tokenizer_scan_f\d+\(' -or
                $method -notmatch '"tsnet\.clr_record_missing"' -or
                [regex]::Matches($method,'"tsnet\.clr_record_read"').Count -ne 1){
                throw 'Expected direct class methods and one default field read in the callee'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different class default code'
            }
        }
        if($fixture -eq 'mlir-typed-recursive-renderer-methods'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.call @TextRenderer_render_f\d+\(' -or
                $typedOutput -notmatch 'func\.call @Parser_inline_f\d+\('){
                throw 'Expected direct calls between the parser and text renderer'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different recursive renderer code'
            }
        }
        if($fixture -eq 'mlir-typed-class-method-variants'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if([regex]::Matches($typedOutput,'func\.func private @Parser_inline_f\d+\(').Count -ne 3 -or
                $typedOutput -notmatch 'func\.call @HtmlRenderer_render_f\d+\(' -or
                $typedOutput -notmatch 'func\.call @TextRenderer_render_f\d+\(' -or
                $typedOutput -notmatch 'func\.call @QuotedRenderer_render_f\d+\('){
                throw 'Expected separate typed methods and direct calls for each renderer'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different method variants'
            }
        }
        if($fixture -eq 'mlir-forwarded-list-callback'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func @forward_f\d+\([^\r\n]*: i1, [^\r\n]*: i1\)' -or
                $typedOutput -notmatch 'func\.func @run_f\d+\([^\r\n]*: i1\)' -or
                $typedOutput -notmatch 'func\.func private @Relay_go_f\d+\([^\r\n]*: i1\)' -or
                $typedOutput -notmatch 'func\.call @Relay_send_f\d+\([^\r\n]*\) : \(!tsnet\.number, i1\)' -or
                $typedOutput -match 'tsnet\.string_equal|tsnet\.clr_delegate_call|func\.call @__tsnet_(frame_|call_|typeof|is_undefined)'){
                throw 'Expected Boolean callback arguments through direct functions and class methods'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same forwarded callback calls'
            }
        }
        if($fixture -in @('mlir-record-list-completion','mlir-record-list-completion-parameter-guard')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func @step_f\d+\([^\r\n]*\) -> !tsnet\.record_list_result' -or
                $typedOutput -notmatch '"tsnet\.record_list_result_pack"' -or
                $typedOutput -notmatch '"tsnet\.record_list_result_list"' -or
                $typedOutput -notmatch '"tsnet\.record_list_result_flag"' -or
                $typedOutput -notmatch 'func\.call @__tsnet_require_property_receiver' -or
                $typedOutput -match 'func\.call @__tsnet_(frame_|call_|array\()'){
                throw 'Expected a typed list completion result and a missing receiver check'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Both modes must emit the same typed list completion result'
            }
        }
        if($fixture -in @('mlir-scheduled-list-callback','mlir-recursive-timer-callback','mlir-scheduled-optional-callback-list')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func @run_f\d+\([^\r\n]*: i1\) -> !tsnet\.clr_record_list' -or
                $typedOutput -notmatch 'func\.call @function__f\d+\([^\r\n]*\) : \(!tsnet\.clr_record_list[^\r\n]*-> \(\)' -or
                $typedOutput -match 'tsnet\.clr_delegate_call|func\.call @__tsnet_(frame_|call_)'){
                throw 'Expected an optional callback presence test and direct typed record-list call'
            }
            if($fixture -eq 'mlir-recursive-timer-callback' -and
                [regex]::Matches($typedOutput,'func\.call @next_f\d+\(').Count -ne 2){
                throw 'Expected direct timer entry and re-entry calls'
            }
            if($fixture -eq 'mlir-scheduled-optional-callback-list' -and
                $typedOutput -notmatch '(%v\d+) = "tsnet\.clr_record_missing"\(\) : \(\) -> !tsnet\.clr_record_list[^\r\n]*\r?\n\s*func\.call @function__f\d+\(\1\)'){
                throw 'Expected a direct callback with a missing CLR list argument'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same scheduled list callback'
            }
        }
        if($fixture -eq 'mlir-callback-object-options'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func private @Router_start_f\d+\([^\r\n]*!tsnet\.clr_record<[^\r\n]+>, %a\d+: i1\)' -or
                $typedOutput -notmatch 'func\.call @report_f\d+\([^\r\n]*\) : \(!tsnet\.clr_record_list' -or
                $typedOutput -match 'func\.call @__tsnet_(frame_|call_)|"tsnet\.clr_delegate"[^\r\n]*callee = @report_f'){
                throw 'Expected typed options and a direct scheduled callback'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same callback options'
            }
        }
        if($fixture -eq 'mlir-callback-options-omitted'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func private @CallbackRouter_start_f\d+\([^\r\n]*: i1\)' -or
                $typedOutput -notmatch 'func\.call @run_f\d+\([^\r\n]*\) : \(!tsnet\.number, i1\)' -or
                $typedOutput -match 'func\.call @__tsnet_(frame_|object\(|call_)'){
                throw 'Expected one typed callback path for supplied and omitted callbacks'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same callback for omitted options'
            }
        }
        if($fixture -eq 'mlir-callback-options-routing'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func private @CallbackRouter_start_f\d+\([^\r\n]*: i1\)' -or
                $typedOutput -notmatch 'func\.call @run_f\d+\([^\r\n]*\) : \(!tsnet\.number, i1\)' -or
                $typedOutput -match 'func\.call @__tsnet_(frame_|object\(|call_)'){
                throw 'Expected separate typed callback and empty options in the router'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same router'
            }
        }
        if($fixture -eq 'mlir-scheduled-callback-object-default'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func @route_f\d+\([^\r\n]*: i1\)' -or
                $typedOutput -notmatch 'func\.call @report_f\d+\([^\r\n]*\) : \(!tsnet\.clr_record_list' -or
                $typedOutput -match 'func\.call @__tsnet_(frame_|object\(|call_)'){
                throw 'Expected present callbacks to bypass the unused object default'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same callback routing'
            }
        }
        if($fixture -eq 'mlir-scheduled-object-parameters'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if([regex]::Matches($typedOutput,'"tsnet\.clr_record_write"\(%visitor_state, %a\d+\)').Count -ne 2 -or
                $typedOutput -notmatch '"tsnet\.clr_record_read"\(%closure\)[^\r\n]+ -> !tsnet\.clr_record' -or
                $typedOutput -match 'func\.call @__tsnet_(frame_|call_)'){
                throw 'Expected timers to share typed record references with their caller'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same scheduled record captures'
            }
        }
        if($fixture -eq 'mlir-scheduled-named-callback'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if([regex]::Matches($typedOutput,'func\.call @report_f\d+\([^\r\n]*\) : \(!tsnet\.clr_record_list').Count -ne 2 -or
                $typedOutput -match 'func\.call @__tsnet_(frame_|call_)|"tsnet\.clr_delegate"[^\r\n]*callee = @report_f'){
                throw 'Expected both calls to use the same typed list parameter'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same named callback'
            }
        }
        if($fixture -eq 'mlir-local-empty-options'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $runBody=[regex]::Match($typedOutput,'(?ms)^  func.func private @LocalOptionsPrinter_run_f\d+\(.*?^  \}').Value
            if(!$runBody -or $runBody -match '"tsnet\.clr_record_new"' -or
                $typedOutput -notmatch 'func\.func private @LocalOptionsPrinter_later_f\d+\([^\r\n]*!tsnet\.optional_boolean' -or
                $typedOutput -notmatch 'func\.call @printNow_f\d+\([^\r\n]*\) : \(!tsnet\.optional_boolean\)' -or
                $typedOutput -match 'func\.call @__tsnet_(frame_|object\(|call_)'){
                throw 'Expected the shared empty options local to require no object'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same local options calls'
            }
        }
        if($fixture -eq 'mlir-scheduled-empty-options'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func private @DeferredPrinter_schedule_f\d+\([^\r\n]*!tsnet\.optional_boolean' -or
                $typedOutput -notmatch 'func\.call @printDeferredOptions_f\d+\([^\r\n]*\) : \(!tsnet\.optional_boolean\)' -or
                $typedOutput -match 'func\.call @__tsnet_(frame_|object\(|call_)'){
                throw 'Expected scheduled calls to forward empty options without creating an object'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same scheduled options calls'
            }
        }
        if($fixture -eq 'mlir-scheduled-receivers'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet\.clr_record_write"\(%visitor_state, %a\d+\)[^\r\n]*field = "\\74\\68\\69\\73"' -or
                $typedOutput -notmatch 'tsnet\.clr_record_read"\(%closure\)[^\r\n]*field = "\\74\\68\\69\\73"' -or
                $typedOutput -match 'func\.call @__tsnet_(frame_|call_)'){
                throw 'Expected callbacks to use the typed receiver stored by the method'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same receiver captures'
            }
        }
        if($fixture -eq 'mlir-scheduled-array-parameters'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func private @ArrayScheduler_schedule_f\d+\([^\r\n]*!tsnet\.string_array[^\r\n]*!tsnet\.numeric_array' -or
                $typedOutput -notmatch 'tsnet\.clr_record_read"\(%closure\)[^\r\n]*-> !tsnet\.string_array' -or
                $typedOutput -notmatch 'tsnet\.clr_record_read"\(%closure\)[^\r\n]*-> !tsnet\.numeric_array' -or
                $typedOutput -match 'func\.call @__tsnet_(frame_|call_)'){
                throw 'Expected string and number arrays shared with their callbacks'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same array parameter captures'
            }
        }
        if($fixture -eq 'mlir-scheduled-record-parameters'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func (private )?@done_f\d+\([^\r\n]*: !tsnet\.clr_record_list' -or
                $typedOutput -notmatch 'tsnet\.clr_record_read"\(%closure\)[^\r\n]*-> !tsnet\.clr_record_list' -or
                $typedOutput -notmatch 'tsnet\.clr_record_write"\(%closure, [^\r\n]*!tsnet\.clr_record_list' -or
                $typedOutput -match 'func\.call @__tsnet_(frame_|call_)'){
                throw 'Expected a typed list parameter shared with its callbacks'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same list parameter captures'
            }
        }
        if($fixture -eq 'mlir-scheduled-record-results'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func (private )?@make_f\d+\([^\r\n]*\) -> !tsnet\.clr_record_list' -or
                $typedOutput -notmatch 'func\.func (private )?@reverse_f\d+\([^\r\n]*: !tsnet\.clr_record_list' -or
                $typedOutput -notmatch 'func\.call @read_f\d+\([^\r\n]*\) : \(!tsnet\.clr_record_list' -or
                $typedOutput -match 'func\.call @__tsnet_(frame_|call_)'){
                throw 'Expected a typed record list result through the scheduled helpers'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same scheduled record-list calls'
            }
        }
        if($fixture -eq 'mlir-scheduled-sparse-records'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet\.clr_record_read"\(%closure\)[^\r\n]*-> !tsnet\.clr_numeric_record_map' -or
                $typedOutput -notmatch 'func\.call @read_f\d+\(%closure,' -or
                $typedOutput -match 'func\.call @__tsnet_(frame_|call_)'){
                throw 'Expected a shared sparse record map in the scheduled callback state'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same sparse record captures'
            }
        }
        if($fixture -eq 'mlir-scheduled-array-captures'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet\.clr_record_read"\(%closure\)[^\r\n]*-> !tsnet\.string_array' -or
                $typedOutput -notmatch 'tsnet\.clr_record_read"\(%closure\)[^\r\n]*-> !tsnet\.numeric_array' -or
                $typedOutput -notmatch 'func\.func (private )?@tokenAt_f\d+\([^\r\n]*: !tsnet\.string_array' -or
                $typedOutput -notmatch 'func\.func (private )?@numberAt_f\d+\([^\r\n]*: !tsnet\.numeric_array' -or
                $typedOutput -match 'func\.call @__tsnet_(frame_|call_)'){
                throw 'Expected typed arrays in scheduled state and helper parameters'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same captured arrays'
            }
        }
        if($fixture -eq 'mlir-scheduled-local-helpers'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.call @advance_f\d+\(%closure,' -or
                $typedOutput -notmatch 'func\.call @change_f\d+\(%closure,' -or
                $typedOutput -match 'func\.call @__tsnet_(frame_|call_)'){
                throw 'Expected direct typed helper calls through the timer and its caller'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same scheduled helper calls'
            }
        }
        if($fixture -eq 'mlir-typed-recursive-timers'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.call @tick_f\d+\(%closure\)' -or
                $typedOutput -notmatch 'func\.call @bounce_f\d+\(%closure\)' -or
                $typedOutput -notmatch 'func\.call @fresh_f\d+\(\)' -or
                $typedOutput -match 'func\.call @__tsnet_(frame_|call_)'){
                throw 'Expected direct recursive timer calls with correctly scoped state'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same recursive timers'
            }
        }
        if($fixture -eq 'mlir-typed-promise-chains'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if([regex]::Matches($typedOutput,'tsnet\.clr_delegate"\(%visitor_state\)').Count -ne 3 -or
                [regex]::Matches($typedOutput,'tsnet\.clr_delegate"\(%closure\)').Count -ne 2){
                throw 'Expected scheduled callbacks to share and forward their typed state'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same scheduled callbacks'
            }
        }
        if($fixture -eq 'mlir-typed-record-field-copy-map'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func @copyRows_f\d+\([^\r\n]*\) -> !tsnet\.clr_record_list' -or
                $typedOutput -notmatch 'tsnet\.clr_list_read' -or
                $typedOutput -notmatch 'tsnet\.clr_record_new' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_)|func\.func @function__f\d+'){
                throw 'Expected a typed list map from a record field'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same record field maps'
            }
        }
        if($fixture -eq 'mlir-typed-record-field-map-holder'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func @offset_f\d+\([^\r\n]*\) -> !tsnet\.clr_record<' -or
                $typedOutput -notmatch 'tsnet\.clr_record_write[^\r\n]*!tsnet\.clr_record_list' -or
                $typedOutput -notmatch 'tsnet\.clr_list_read' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_)|func\.func @function__f\d+'){
                throw 'Expected a typed mapped list stored in a fresh record'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same mapped list holder'
            }
        }
        if($fixture -eq 'mlir-typed-spread-record-list-result'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $copy=[regex]::Match($typedOutput,'(?ms)^  func.func @copy_f\d+\(.*?^  \}').Value
            if($copy -notmatch 'tsnet\.clr_record_missing' -or
                $copy -notmatch 'func.call @__tsnet_require_property_receiver\(' -or
                $copy -notmatch 'tsnet\.clr_record_read[^\r\n]*!tsnet\.optional_string' -or
                $copy -notmatch 'tsnet\.clr_list_read' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_)|func\.func @function__f\d+'){
                throw 'Expected a typed spread with a separate missing receiver check'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same record-list spread'
            }
        }
        if($fixture -eq 'mlir-typed-chained-record-list-maps'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func @add_f\d+\([^\r\n]*\) -> !tsnet\.clr_record<' -or
                $typedOutput -notmatch 'func\.func @multiply_f\d+\([^\r\n]*\) -> !tsnet\.clr_record<' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_)|func\.func @function__f\d+'){
                throw 'Expected typed records through both maps'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same chained maps'
            }
        }
        if($fixture -eq 'mlir-typed-conditional-record-maps'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func @adapt_f\d+\([^\r\n]*\) -> !tsnet\.clr_record<' -or
                $typedOutput -notmatch 'func\.func @adaptLocal_f\d+\([^\r\n]*\) -> !tsnet\.clr_record<' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_)|func\.func @function__f\d+'){
                throw 'Expected conditional record replacements through typed maps'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same conditional record maps'
            }
        }
        if($fixture -in @('mlir-typed-record-list-result-shape','mlir-typed-array-guards-local-record-list')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func @makeRows_f\d+\([^\r\n]*\) -> !tsnet\.clr_record_list' -or
                $typedOutput -notmatch 'func\.func @read_f\d+\([^\r\n]*!tsnet\.clr_record<' -or
                $typedOutput -notmatch 'tsnet\.clr_list_read[^\r\n]*null_on_missing = true' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_|array_is_array)'){
                throw 'Expected a typed record-list result and a folded array guard'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same returned record-list guard'
            }
        }
        if($fixture -eq 'mlir-typed-singleton-list-assignment'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $select=[regex]::Match($typedOutput,'(?ms)^  func.func (?:private )?@select_f\d+\(.*?^  \}').Value
            if($select -notmatch '!tsnet\.clr_record<' -or
                $select -notmatch 'tsnet\.local[^\r\n]*!tsnet\.clr_record_list' -or
                $select -notmatch 'tsnet\.clr_list_new' -or
                $select -notmatch 'tsnet\.clr_list_read[^\r\n]*null_on_missing = true' -or
                $select -match 'func.call @__tsnet_(array_is_array|typeof|method_|call_)'){
                throw 'Expected a typed singleton assigned to a local list'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same singleton assignment'
            }
        }
        if($fixture -eq 'mlir-typed-string-field-readonly-argument'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func (?:private )?@inspect_f\d+\([^\r\n]*!tsnet\.string_array' -or
                $typedOutput -notmatch 'func\.func (?:private )?@last_f\d+\([^\r\n]*!tsnet\.string_array' -or
                $typedOutput -notmatch 'func.call @__tsnet_read_string_array_iteration' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_)'){
                throw 'Expected typed array forwarding that preserves dense string iteration'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same read-only forwarding'
            }
        }
        if($fixture -eq 'mlir-typed-mapped-field-predicates'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $predicate=[regex]::Match($typedOutput,'(?ms)^  func.func (?:private )?@hasStop_f\d+\(.*?^  \}').Value
            if($predicate -notmatch 'tsnet\.clr_list_read' -or
                $predicate -notmatch 'func.call @__tsnet_read_string_array_iteration' -or
                $predicate -match 'func.call @__tsnet_(method_|call_)' -or
                $typedOutput -notmatch 'func.call @__tsnet_write_string_array_iteration'){
                throw 'Expected typed record and string predicates on a dense mapped list'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same mapped list predicates'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-match-truthiness'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $endings=[regex]::Match($typedOutput,'(?ms)^  func.func (?:private )?@hasOnlyWindowsEndings_f\d+\(.*?^  \}').Value
            if($endings -notmatch 'func.call @__tsnet_regexp_test' -or
                $endings -match 'func.call @__tsnet_(regexp_exec|method_|call_)' -or
                $typedOutput -notmatch 'func.call @__tsnet_match_capture'){
                throw 'Expected a typed regex test for match truthiness and a typed capture for exec'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same regex truthiness test'
            }
        }
        if($fixture -eq 'mlir-typed-singleton-list-parameter'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $contains=[regex]::Match($typedOutput,'(?ms)^  func.func (?:private )?@containsOne_f\d+\(.*?^  \}').Value
            if($contains -notmatch 'func.func (?:private )?@containsOne_f\d+\([^\r\n]*!tsnet\.clr_record<' -or
                $contains -notmatch 'tsnet\.clr_list_new' -or $contains -notmatch 'tsnet\.clr_list_read' -or
                $contains -notmatch 'func.call @__tsnet_require_property_receiver' -or
                $contains -match 'func.call @__tsnet_(array_is_array|method_|call_)'){
                throw 'Expected a record argument wrapped in a typed singleton with a missing-row check'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same singleton list'
            }
        }
        if($fixture -eq 'mlir-typed-nested-predicate-lookahead'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $scan=[regex]::Match($typedOutput,'(?ms)^  func.func (?:private )?@scan_f\d+\(.*?^  \}').Value
            $receiver=[regex]::Match($scan,'func.call @__tsnet_read_string_array_iteration\((%\w+),').Groups[1].Value
            if(!$receiver -or $scan -notmatch ('func.call @__tsnet_read_string_array\(' + [regex]::Escape($receiver) + ',') -or
                $scan -match 'func.call @__tsnet_(frame_|method_|call_)'){
                throw 'Expected the predicate and its lookahead to read the same typed string array'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same nested lookahead'
            }
        }
        if($fixture -eq 'mlir-typed-array-guards-negated'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $contains=[regex]::Match($typedOutput,'(?ms)^  func.func (?:private )?@containsOne_f\d+\(.*?^  \}').Value
            if($contains -notmatch '!tsnet\.clr_record_list' -or $contains -notmatch 'tsnet\.clr_list_read' -or
                $contains -match '__tsnet_(array_is_array|console_log|method_|call_)'){
                throw 'Expected the typed list predicate with the singleton branch erased'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same folded negated array guard'
            }
        }
        if($fixture -eq 'mlir-typed-nested-predicates'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $scan=[regex]::Match($typedOutput,'(?ms)^  func.func (?:private )?@scan_f\d+\(.*?^  \}').Value
            if(([regex]::Matches($scan,'tsnet\.clr_list_read')).Count -ne 4 -or
                ([regex]::Matches($scan,'func.call @__tsnet_read_string_array_iteration\(')).Count -ne 2 -or
                $scan -match 'func.call @__tsnet_(method_|call_)' -or
                $typedOutput -match 'func\.func (?:private )?@function__f\d+'){
                throw 'Expected nested typed record and string predicates without callback wrappers'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same nested predicates'
            }
        }
        if($fixture -eq 'mlir-typed-nested-string-field-predicates'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $scan=[regex]::Match($typedOutput,'(?ms)^  func.func (?:private )?@scan_f\d+\(.*?^  \}').Value
            if(([regex]::Matches($scan,'func.call @__tsnet_read_string_array_iteration\(')).Count -ne 2 -or
                $scan -match 'func.call @__tsnet_(method_|call_)'){
                throw 'Expected typed string predicates over a dense field of a record read from a list'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same string field predicates'
            }
        }
        if($fixture -in @('mlir-typed-record-list-predicates','mlir-typed-record-field-predicates')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $scan=[regex]::Match($typedOutput,'(?ms)^  func.func (?:private )?@scan_f\d+\(.*?^  \}').Value
            if(([regex]::Matches($scan,'tsnet\.clr_list_read')).Count -ne 2 -or
                $scan -match 'func.call @__tsnet_(method_|call_)' -or
                $typedOutput -match 'func\.func (?:private )?@function__f\d+'){
                throw 'Expected typed short-circuiting record predicates with no callback wrapper'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same record predicates'
            }
        }
        if($fixture -eq 'mlir-typed-array-guards-forwarded-options'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func @forward_f\d+\([^\r\n]*!tsnet\.clr_record<' -or
                $typedOutput -notmatch 'func\.func @read_f\d+\([^\r\n]*!tsnet\.clr_record<' -or
                $typedOutput -match 'func.call @__tsnet_(array_is_array|method_|call_)'){
                throw 'Expected a record to stay typed when forwarded with default options'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same forwarded record guard'
            }
        }
        if($fixture -eq 'mlir-typed-record-list-assignments'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $select=[regex]::Match($typedOutput,'(?ms)^  func.func @select_f\d+\(.*?^  \}').Value
            if($select -notmatch 'func.call @makeRows_f\d+.*!tsnet\.clr_record_list' -or
                $select -notmatch 'tsnet\.clr_list_read' -or
                $select -match 'func.call @__tsnet_(typeof|array_is_array|array\(|method_|call_)'){
                throw 'Expected assignment and reads of a typed record list after resolving the input guard'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same record-list assignment'
            }
        }
        if($fixture -eq 'mlir-typed-nested-string-field-map'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $normalize=[regex]::Match($typedOutput,'(?ms)^  func.func @normalize_f\d+\(.*?^  \}').Value
            if($typedOutput -notmatch 'tsnet\.clr_list_read' -or
                $normalize -notmatch 'func.call @__tsnet_read_string_array_iteration\(' -or
                $normalize -notmatch 'func.call @__tsnet_write_string_array_iteration\(' -or
                $normalize -match 'func.call @__tsnet_(read|write)_string_array\(' -or
                $typedOutput -notmatch 'tsnet\.clr_record_write[^\r\n]*!tsnet\.string_array' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_)|func\.func @function__f\d+'){
                throw 'Expected nested string maps to use integer array indices'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same nested maps'
            }
        }
        if($fixture -eq 'mlir-typed-nested-string-map-lookahead'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $normalize=[regex]::Match($typedOutput,'(?ms)^  func.func @normalize_f\d+\(.*?^  \}').Value
            if($normalize -notmatch 'func.call @__tsnet_read_string_array_iteration\(' -or
                $normalize -notmatch 'func.call @__tsnet_read_string_array\(' -or
                $normalize -notmatch 'func.call @__tsnet_write_string_array_iteration\(' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_)|func\.func @function__f\d+'){
                throw 'Expected the nested map to use a typed lookahead without a closure'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same nested lookahead'
            }
        }
        if($fixture -eq 'mlir-typed-record-copy-map'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet\.clr_list_read' -or
                $typedOutput -notmatch 'tsnet\.clr_record_new' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_)|func\.func @function__f\d+'){
                throw 'Expected record maps to copy rows in a typed list loop'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same record copy maps'
            }
        }
        if($fixture -eq 'mlir-typed-record-string-map'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func @normalize_f\d+\([^\r\n]*!tsnet\.clr_record[^\r\n]*\) -> !tsnet\.string_array' -or
                $typedOutput -notmatch 'tsnet\.clr_record_read' -or
                $typedOutput -notmatch 'func.call @__tsnet_write_string_array_iteration\(' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_)|func\.func @function__f\d+'){
                throw 'Expected to map a typed string array read from a record field'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same record field map'
            }
        }
        if($fixture -eq 'mlir-typed-string-field-checked-append'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_push_string_array\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_read_string_array_iteration\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_write_string_array_iteration\(' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_)|func\.func @function__f\d+'){
                throw 'Expected checked appends followed by a typed string map'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same checked appends'
            }
        }
        if($fixture -eq 'mlir-typed-string-array-map'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func @normalize_f\d+\([^\r\n]*\) -> !tsnet\.string_array' -or
                $typedOutput -notmatch 'func.call @__tsnet_write_string_array_iteration\(' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_)|func\.func @function__f\d+'){
                throw 'Expected string maps to emit typed array loops'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same string maps'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-null-choices'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_match_missing\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_exec\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_replace_regexp_callback\(' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_|null\()'){
                throw 'Expected regex results and the null arm to use the same typed match'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different nullable regex matches'
            }
        }
        if($fixture -eq 'mlir-typed-inferred-string-locals'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '"tsnet\.local"\(\) : \(\) -> memref<1x!tsnet\.string>' -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_search\(' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_)'){
                throw 'Expected inferred string slots and a direct regex search'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation inferred different string slots'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-search'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_regexp_search\(' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_)'){
                throw 'Expected regex search to return a number through a direct call'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different regex search code'
            }
        }
        if($fixture -eq 'mlir-typed-class-string-defaults'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @Punctuation_test_f\d+\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_test\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_exec\(' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_|is_undefined)'){
                throw 'Expected a direct method call with a typed string default and regex test'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different string defaults'
            }
        }
        if($fixture -eq 'mlir-typed-string-spread'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_spread_string_array\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_at_string_array\(' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_|array_spread)'){
                throw 'Expected string spread and at to use a typed array'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different string spreads'
            }
        }
        if($fixture -eq 'mlir-typed-string-array-map-captures'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func @rewrite_f\d+\([^\r\n]*!tsnet\.clr_record' -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_test\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_write_string_array_iteration\(' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_)|func\.func @function__f\d+'){
                throw 'Expected the string map to read its typed captures in the enclosing function'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different captured string maps'
            }
        }
        if($fixture -eq 'mlir-typed-string-array-map-statements'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func private @function__f\d+\([^\r\n]*!tsnet\.clr_record' -or
                $typedOutput -notmatch 'func.call @function__f\d+\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_write_string_array_iteration\(' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_)|tsnet\.make_function'){
                throw 'Expected a direct call to the typed string map callback'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different statement-bodied string maps'
            }
        }
        if($fixture -eq 'mlir-typed-closed-array-guards'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func @read_f\d+\([^\r\n]*!tsnet\.clr_record' -or
                $typedOutput -notmatch 'tsnet\.clr_record_read' -or
                $typedOutput -match 'func\.func @function__f\d+|func.call @__tsnet_(property_get|method_)'){
                throw 'Expected a typed record argument without the dead array callback'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same shape guards'
            }
        }
        if($fixture -eq 'mlir-typed-options-with-default-callback'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func @count_f\d+\([^\r\n]*!tsnet\.clr_record' -or
                $typedOutput -notmatch 'func.call @function__f\d+\(' -or
                $typedOutput -match 'func.call @__tsnet_(property_get|method_|call_)|tsnet\.clr_delegate'){
                throw 'Expected typed options and a direct default callback'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same options layout'
            }
        }
        if($fixture -eq 'mlir-typed-guarded-null-records'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func @find_f\d+\([^\r\n]*\) -> !tsnet\.clr_record' -or
                $typedOutput -notmatch 'tsnet\.clr_record_missing' -or
                $typedOutput -match 'func.call @__tsnet_(null|object_fields)\('){
                throw 'Expected nullable record results to use typed references'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same nullable record layout'
            }
        }
        if($fixture -eq 'mlir-typed-guarded-null-records-reassigned'){
            $fallbackOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($fallbackOutput -notmatch 'func.call @__tsnet_null\(' -or
                $fallbackOutput -match 'tsnet\.clr_record_missing'){
                throw 'A reassignment must invalidate the nullable record guard'
            }
        }
        if($fixture -eq 'mlir-typed-primitive-returns'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func @readLine_f\d+\([^\r\n]*\) -> !tsnet\.primitive_value' -or
                $typedOutput -notmatch 'func.call @__tsnet_primitive_as_string\(' -or
                $typedOutput -match 'func.call @__tsnet_box_'){
                throw 'Expected primitive unions to cross direct calls without boxing'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same primitive result layout'
            }
        }
        if($fixture -eq 'mlir-typed-number-predicates'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            foreach($name in @('nan','finite','integer')){
                if(!$typedOutput.Contains("func.call @__tsnet_double_is_$name(")){
                    throw "Expected a direct Number predicate call: $name"
                }
            }
            if($typedOutput -match 'func.call @__tsnet_(builtin_by_id|method_)'){
                throw 'Expected Number predicates to avoid runtime dispatch'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same Number predicate calls'
            }
        }
        if($fixture -eq 'mlir-typed-string-array-predicates'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_read_string_array_iteration' -or
                $typedOutput -match 'tsnet.make_function|tsnet.clr_delegate'){
                throw 'Expected direct string array predicate loops'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same predicate loops'
            }
        }
        if($fixture -eq 'mlir-typed-closed-string-parameters'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func @inspect_f\d+\(%a\d+: !tsnet.optional_string' -or
                $typedOutput -match 'func.call @__tsnet_typeof'){
                throw 'Expected a typed string parameter and no general typeof call'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same string parameter ABI'
            }
        }
        if($fixture -eq 'mlir-typed-record-list-destructuring'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet.clr_list_read.*null_on_missing = true' -or
                $typedOutput -match 'func.call @__tsnet_destructure_start'){
                throw 'Expected destructuring to read the typed list directly and return undefined for an exhausted list'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only array destructuring must emit identical MLIR'
            }
        }
        if($fixture -eq 'mlir-typed-closure-objects'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet.clr_record_read' -or $typedOutput -notmatch 'tsnet.clr_record_write' -or
                $typedOutput -match 'func.call @__tsnet_frame_|tsnet.make_function'){
                throw 'Expected closure state to use CLR fields without runtime frames or function objects'
            }
        }
        if($fixture -eq 'mlir-typed-owned-integer-arrays'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_write_uint16_array\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_write_int32_array\(' -or
                $typedOutput -notmatch 'tsnet.clr_record_read[^\r\n]+ -> !tsnet.uint16_array' -or
                $typedOutput -notmatch 'tsnet.clr_record_read[^\r\n]+ -> !tsnet.int32_array' -or
                $typedOutput -notmatch 'memref<2x!tsnet.uint16_view>' -or
                $typedOutput -notmatch 'memref<2x!tsnet.byte_view>' -or
                $typedOutput -match 'tsnet.proven_number|func.call @__tsnet_(builtin|index_set|index_get|construct)\('){
                throw 'Expected typed integer arrays, view arrays, and record returns'
            }
            foreach ($family in 'uint16', 'int32') {
                if($typedOutput -notmatch "func.call @__tsnet_read_${family}_bits\(" -or
                    $typedOutput -notmatch "func.call @__tsnet_read_${family}_bits_at\("){
                    throw "Expected integer reads for bitwise operands on $family arrays"
                }
            }
            $fixedLoop=[regex]::Match($typedOutput,'(?ms)^  func.func @fixedLengthLoop_f\d+\(.*?^  \}').Value
            $changingLoop=[regex]::Match($typedOutput,'(?ms)^  func.func @changingLengthLoop_f\d+\(.*?^  \}').Value
            $parameterLoop=[regex]::Match($typedOutput,'(?ms)^  func.func @checksumBytes_f\d+\(.*?^  \}').Value
            $reassignedLoop=[regex]::Match($typedOutput,'(?ms)^  func.func @reassignedArrayLoop_f\d+\(.*?^  \}').Value
            if($fixedLoop -notmatch 'arith.cmpi slt' -or $changingLoop -notmatch 'arith.cmpf olt' -or
               $parameterLoop -notmatch 'arith.cmpi slt' -or $reassignedLoop -notmatch 'arith.cmpf olt'){
                throw 'Expected an integer counter only for the fixed array length'
            }
        }
        if($fixture -eq 'mlir-typed-owned-array-destructuring'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet.clr_record_read[^\r\n]+ -> !tsnet.uint16_array' -or
                $typedOutput -notmatch 'tsnet.static_initialize[^\r\n]+\(!tsnet.uint16_array\)' -or
                $typedOutput -match 'func.call @__tsnet_destructure_'){
                throw 'Expected destructuring to read typed CLR fields directly'
            }
        }
        if($fixture -in @('mlir-typed-array-constructor-aliases','mlir-typed-byte-constructor-alias')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $allocation=if($fixture -eq 'mlir-typed-byte-constructor-alias'){'uint8_literal'}else{'new_uint16_array'}
            if($typedOutput -notmatch 'tsnet.static_check' -or
                $typedOutput -notmatch "func.call @__tsnet_${allocation}\(" -or
                $typedOutput -match 'func.call @__tsnet_(builtin|construct)\('){
                throw 'Expected the alias initialization check and direct typed allocation'
            }
        }
        if($fixture -eq 'mlir-typed-array-arrow-results'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @[^\r\n]+ -> !tsnet.clr_record<' -or
                $typedOutput -notmatch 'tsnet.clr_record_read[^\r\n]+ -> !tsnet.uint16_array' -or
                $typedOutput -match 'tsnet.make_function|func.call @__tsnet_destructure_'){
                throw 'Expected the arrow to return an ordinary typed record'
            }
        }
        if($fixture -eq 'mlir-typed-array-assignments'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @select_f\d+[^\r\n]+ -> !tsnet.uint16_array' -or
                $typedOutput -notmatch 'func.call @create_f\d+[^\r\n]+ -> !tsnet.int32_array' -or
                $typedOutput -notmatch 'memref.store [^\r\n]+ : memref<1x!tsnet.uint16_array>' -or
                $typedOutput -match 'func.call @__tsnet_(builtin|frame_[^\s(]+|index_get|index_set|construct)\('){
                throw 'Expected typed array locals, assignments and returns'
            }
        }
        if($fixture -eq 'mlir-typed-sized-byte-arrays'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_new_uint8_array\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_write_uint8_array\(' -or
                $typedOutput -match 'func.call @__tsnet_(builtin|index_set|index_get|construct)\('){
                throw 'Expected direct byte-array allocation and writes'
            }
        }
        if($fixture -in @('mlir-typed-byte-window-copies','mlir-typed-byte-window-order')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_copy_byte_window\(' -or
                $typedOutput -match 'func.call @__tsnet_(builtin|construct|null|undefined)\('){
                throw 'Expected typed byte copies and numeric range arguments'
            }
        }
        if($fixture -in @('mlir-typed-byte-window-sets','mlir-typed-byte-window-set-order')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_set_byte_window\(' -or
                $typedOutput -match 'func.call @__tsnet_(copy_byte_window|method_call|construct)\('){
                throw 'Expected a direct byte transfer without constructing a view or copy'
            }
        }
        if($fixture -eq 'mlir-typed-byte-array-conversions'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            foreach($helper in 'clone_byte_array','uint16_array_to_bytes','int32_array_to_bytes','byte_code_units','byte_view_code_units','code_unit','code_unit_pair'){
                if($typedOutput -notmatch "func.call @__tsnet_$helper\("){
                    throw "Expected direct typed-array conversion through $helper"
                }
            }
            if($typedOutput -match 'func.call @__tsnet_(builtin|construct|index_get)\('){
                throw 'Expected typed byte-array construction and reads'
            }
        }
        if($fixture -eq 'mlir-typed-record-list-slices'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet.clr_list_copy' -or $typedOutput -notmatch 'tsnet.clr_record_equal' -or
                $typedOutput -notmatch 'tsnet.clr_list_write' -or
                $typedOutput -match 'func.call @__tsnet_(array|method_[^\s(]+|index_get|index_set)\('){
                throw 'Expected typed shallow list copies and direct record list writes'
            }
        }
        if($fixture -eq 'mlir-typed-byte-bitwise-reads'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_uint8_read_int\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_uint8_read\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_read_byte_view_bits\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_read_byte_view_bits_at\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_read_byte_view\('){
                throw 'Expected integer byte reads for bitwise operands and nullable reads elsewhere'
            }
        }
        if($fixture -eq 'mlir-typed-regexp'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_regexp_test\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_set_last_index\(' -or
                $typedOutput -match 'func.call @__tsnet_(property_get|index_get|method_|construct\()'){
                throw 'Expected direct typed RegExp calls and lastIndex access'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-matches'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_regexp_exec\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_match_capture\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_match_capture_length\(' -or
                $typedOutput -match 'func.call @__tsnet_(property_get|index_get|method_)'){
                throw 'Expected typed regex matches and direct capture reads'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-records'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet.clr_record_read[^\r\n]+ -> !tsnet.regexp' -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_exec\(' -or
                $typedOutput -match 'func.call @__tsnet_(property_get|index_get|method_)'){
                throw 'Expected CLR field reads and typed calls for nested regexes'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-record-rule'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @exec_f\d+[^\r\n]+ -> !tsnet\.primitive_value' -or
                $typedOutput -notmatch 'func.call @__tsnet_primitive_is_null\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_test\('){
                throw 'Expected separate direct calls to the record method and the regex'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different rule record code'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-record-choice'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'cf\.br[^\r\n]+ : !tsnet\.clr_record<[^\r\n]+>, !tsnet\.clr_record<' -or
                ([regex]::Matches($typedOutput,'func.call @choose_f\d+\(')).Count -ne 1 -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_test\('){
                throw 'Expected both typed record references and a single condition evaluation'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different record choice code'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-record-variant'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet\.clr_record_write[^\r\n]+field = "\\5F\\5F\\74\\73\\6E\\65\\74\\5F\\76\\61\\72' -or
                $typedOutput -notmatch 'tsnet\.clr_record_missing' -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_source\('){
                throw 'Expected typed profile stores and projected regex reads'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different profile storage'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-record-variant-exec'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_regexp_exec\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_match_missing\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_match_capture\('){
                throw 'Expected direct regex matching and a typed no-match value'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different profile exec code'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-record-variant-test'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_regexp_test\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_test_unavailable\(' -or
                $typedOutput -match 'func.call @__tsnet_(property_get|method_)'){
                throw 'Expected typed regex tests and a throw for the missing method'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different profile tests'
            }
        }
        if($fixture -eq 'mlir-typed-guarded-regexp-alias'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_regexp_set_last_index\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_exec\(' -or
                $typedOutput -match 'func.call @__tsnet_(property_get|method_)'){
                throw 'Expected to write lastIndex through a checked typed regex alias'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different guarded regex aliases'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-destructuring'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_match_require_iterable\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_match_capture\(' -or
                $typedOutput -match 'func.call @__tsnet_destructure_'){
                throw 'Expected typed capture reads for regex destructuring'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different match destructuring'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-match-reassignment'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $choice=[regex]::Match($typedOutput,'(?ms)^  func\.func (?:private )?@choice_f\d+\(.*?^  \}').Value
            $strip=[regex]::Match($typedOutput,'(?ms)^  func\.func (?:private )?@strip_f\d+\(.*?^  \}').Value
            if([regex]::Matches($choice,'func\.call @__tsnet_regexp_exec\(').Count -ne 2 -or
                $strip -notmatch 'func\.call @__tsnet_regexp_exec\(' -or
                $strip -notmatch 'memref\.store [^\r\n]*memref<1x!tsnet\.regexp_match>' -or
                $typedOutput -match 'func.call @__tsnet_(method_|frame_|box_)'){
                throw 'Expected typed match assignments in both the fallback and loop condition'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different match assignments'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-guard-assignment'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_match_missing\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_exec\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_match_capture\(' -or
                $typedOutput -match 'func.call @__tsnet_(property_get|method_)'){
                throw 'Expected an assigned match in typed local storage'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different guarded match assignments'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-numbered-capture-write'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_match_require_numbered_capture_write\(' -or
                $typedOutput -notmatch 'memref.store [^\r\n]*%capture_override_\d+_4294967294\[' -or
                $typedOutput -match 'func.call @__tsnet_(property_get|property_set|method_)'){
                throw 'Expected numbered capture writes to use typed local storage'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different numbered capture writes'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-capture-write'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_match_require_capture_write\(' -or
                $typedOutput -notmatch 'memref.store [^\r\n]*%capture_override_' -or
                $typedOutput -match 'func.call @__tsnet_(property_get|property_set|method_)'){
                throw 'Expected capture writes to use typed local storage'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different capture writes'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-match-arguments'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $forward=[regex]::Match($typedOutput,'(?ms)^  func\.func (?:private )?@forward_f\d+\(.*?^  \}').Value
            if($forward -notmatch '@forward_f\d+\([^\r\n]*!tsnet\.regexp_match[^\r\n]*%arg_capture_written_\d+_4: i1' -or
                $forward -notmatch 'func\.call @render_f\d+\([^\r\n]*%arg_capture_text_\d+_0' -or
                $typedOutput -match 'func.call @__tsnet_(method_|frame_|box_)'){
                throw 'Expected a typed match and scalar capture overrides forwarded to the helper'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different match arguments'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-match-fallbacks'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            foreach($method in @('scan','scanNullish')){
                $body=[regex]::Match($typedOutput,"(?ms)^  func\.func (?:private )?@${method}_f\d+\(.*?^  \}").Value
                if([regex]::Matches($body,'func\.call @__tsnet_regexp_exec\(').Count -ne 2 -or
                    $body -notmatch 'func\.call @__tsnet_match_present\(' -or
                    $body -notmatch 'cf\.br [^\r\n]*!tsnet\.regexp_match' -or
                    $body -match 'func\.call @__tsnet_(nullish|box_|method_|frame_)'){
                    throw 'Expected a short-circuit branch that joins two typed match results'
                }
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different match fallbacks'
            }
        }
        if($fixture -eq 'mlir-typed-string-match-linked-rules'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $capture=[regex]::Match($typedOutput,'(?ms)^  func\.func private @Tokenizer_capture_f\d+\(.*?^  \}').Value
            if($capture -notmatch 'func\.call @__tsnet_regexp_exec\(' -or
                $capture -notmatch 'func\.call @__tsnet_match_capture\(' -or
                $typedOutput -match 'func.call @__tsnet_(method_|frame_)'){
                throw 'Expected a typed match and capture read through the linked rules field'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different linked matches'
            }
        }
        if($fixture -eq 'mlir-typed-string-match-record-arguments'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_regexp_exec\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_match_capture\(' -or
                $typedOutput -match 'func.call @__tsnet_(method_|call_|destructure_)'){
                throw 'Expected direct matching through a typed rules record'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different rules record matches'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-profile-helpers'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            foreach($method in 'forward','replace','read'){
                if($typedOutput -notmatch "func.call @${method}_f\d+\([^\r\n]+ : \(!tsnet\.clr_record<"){
                    throw "Expected a typed record passed to $method"
                }
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different profile helper code'
            }
        }
        if($fixture -eq 'mlir-typed-string-replace'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_replace_text\(' -or
                $typedOutput -match 'func.call @__tsnet_(property_get|index_get|method_)'){
                throw 'Expected string replacement to call the typed helper directly'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-returns'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @make_f\d+[^\r\n]+ -> !tsnet.regexp' -or
                $typedOutput -notmatch 'func.call @getRegex_f\d+[^\r\n]+ -> !tsnet.regexp' -or
                $typedOutput -match 'func.call @__tsnet_(construct\(|method_)'){
                throw 'Expected ordinary and closure methods to return typed regexes'
            }
            if($typedOutput -notmatch 'func.call @__tsnet_number_text\(' -or
                $typedOutput -match 'func.call @__tsnet_box_nullable\('){
                throw 'Expected number interpolation to format without boxing'
            }
        }
        if($fixture -eq 'mlir-typed-string-regexp-union'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_union_string\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_union_regexp\(' -or
                $typedOutput -match 'memref<[^>]+!tsnet.string_or_regexp|func.call @__tsnet_(construct\(|method_|typeof\()'){
                throw 'Expected a string or regex passed as a typed value without local storage'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-method-arguments'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if([regex]::Matches($typedOutput,'func.func (?:private )?@replace_f\d+[^\r\n]+!tsnet.string_or_regexp').Count -ne 2 -or
                $typedOutput -match 'func.call @__tsnet_(method_|typeof\()'){
                throw 'Expected both closure methods to take a typed union argument'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-replacement'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_replace_regexp\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_read_string_index\(' -or
                $typedOutput -match 'func.call @__tsnet_(construct\(|method_)'){
                throw 'Expected typed regex replacement and numeric string reads'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-list-field-replace'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $replace=[regex]::Match($typedOutput,'(?ms)^  func\.func (?:private )?@hasBlankLine_f\d+\(.*?^  \}').Value
            $calls=[regex]::Matches($replace,'func\.call @__tsnet_replace_regexp\(')
            if($calls.Count -ne 2 -or $replace -notmatch '"tsnet\.clr_record_write"[^\r\n]+field = "\\74\\65\\78\\74"' -or
                $typedOutput -match 'func.call @__tsnet_(method_|frame_)'){
                throw 'Expected direct regex replacements on typed list fields'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different field replacements'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-string-field-replace'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if([regex]::Matches($typedOutput,'func.call @__tsnet_replace_regexp\(').Count -ne 1 -or
                $typedOutput -notmatch 'func.call @replace_f\d+\(' -or
                $typedOutput -match 'func.call @__tsnet_(property_get|method_|frame_)'){
                throw 'Expected direct calls to the string replacement and the custom method'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different replacement calls'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-editor'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_replace_union\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_replace_regexp\(' -or
                $typedOutput -match 'func.call @__tsnet_(property_get|construct\(|method_)'){
                throw 'Expected both mixed and known regex replacement calls from the typed editor'
            }
        }
        if($fixture -eq 'mlir-typed-math-extrema'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_math_min\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_math_max\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_math_ceil\(' -or
                $typedOutput -match 'func.call @__tsnet_(builtin|property_get|method_)'){
                throw 'Expected Math methods to use direct numeric calls'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-arrays'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_regexp_array_read\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_array_write\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_regexp_present\(' -or
                $typedOutput -match 'func.call @__tsnet_(builtin|property_get|method_)'){
                throw 'Expected regex arrays to retain typed storage and presence checks'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-closures'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @function__f\d+[^\r\n]+!tsnet.clr_record<[^\r\n]+ -> !tsnet.regexp' -or
                $typedOutput -notmatch 'tsnet.clr_record_read[^\r\n]+ -> !tsnet.regexp_array' -or
                $typedOutput -notmatch 'tsnet.clr_delegate_call[^\r\n]+ -> !tsnet.regexp' -or
                $typedOutput -match 'tsnet.make_function|func.call @__tsnet_(frame_|function_|method_)'){
                throw 'Expected direct returned-closure calls with typed cache and callback fields'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-closure-fields'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet.clr_record_read[^\r\n]+ -> !tsnet.clr_record<[^\r\n]+!tsnet.regexp_array' -or
                $typedOutput -notmatch 'func.call @function__f\d+[^\r\n]+!tsnet.clr_record<[^\r\n]+ -> !tsnet.regexp' -or
                $typedOutput -match 'tsnet.make_function|func.call @__tsnet_(frame_|function_|method_|property_get)'){
                throw 'Expected record fields holding typed closure state and direct calls'
            }
        }
        if($fixture -in @('mlir-typed-regexp-shared-records','mlir-typed-regexp-shared-records-import','mlir-typed-regexp-shared-records-write')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet.clr_record_write[^\r\n]+ : \(!tsnet.clr_record<[^\r\n]+, !tsnet.clr_record<' -or
                $typedOutput -notmatch 'tsnet.clr_record_read[^\r\n]+ -> !tsnet.clr_record<' -or
                $typedOutput -match 'tsnet.make_function|func.call @__tsnet_(frame_|function_|method_|property_get)'){
                throw 'Expected a typed record reference stored and loaded through a field'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-record-spread'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet.clr_record_read[^\r\n]+ -> !tsnet.regexp' -or
                $typedOutput -notmatch 'tsnet.clr_record_write[^\r\n]+, !tsnet.regexp' -or
                $typedOutput -match 'tsnet.make_function|func.call @__tsnet_(frame_|function_|method_|property_get|object_fields|spread_)'){
                throw 'Expected typed shallow record copies through CLR field reads and writes'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-record-spread-layout'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '"tsnet\.static_read"[^\r\n]+ -> !tsnet\.clr_record<' -or
                $typedOutput -notmatch '"tsnet\.clr_record_write"[^\r\n]+, !tsnet\.regexp' -or
                $typedOutput -match 'func.call @__tsnet_(object_fields|spread_)'){
                throw 'Expected an initialized spread source and typed destination stores'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different record spread code'
            }
        }
        if($fixture -eq 'mlir-typed-integer-array-iteration'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            foreach($length in 'uint8_array_length','uint16_array_length','int32_array_length','uint32_array_length'){
                if($typedOutput -notmatch "func.call @__tsnet_${length}\("){
                    throw "Expected a typed length in the loop for $length"
                }
            }
            if($typedOutput -match 'func.call @__tsnet_(frame_|iteration_)'){
                throw 'Expected direct iteration over owned integer arrays'
            }
        }
        if($fixture -eq 'mlir-typed-string-iteration'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_try_append_string_range\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_push_string_array\('){
                throw 'Expected a guarded string range append with the original loop as fallback'
            }
            if($typedOutput -notmatch 'func.call @__tsnet_require_string_array_iterable\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_string_array_iteration_length\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_read_string_array_iteration\(' -or
                $typedOutput -notmatch 'arith.cmpi ult' -or
                $typedOutput -match 'func.call @__tsnet_(frame_|iteration_|undefined\()'){
                throw 'Expected typed string iteration with a nullable element and no runtime iterator'
            }
        }
        if($fixture -eq 'mlir-typed-string-row-iteration'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet.clr_list_count[^\r\n]+!tsnet.clr_string_array_list' -or
                $typedOutput -notmatch 'tsnet.clr_list_read[^\r\n]+i32\) -> !tsnet.string_array' -or
                $typedOutput -match 'func.call @__tsnet_(frame_|iteration_)'){
                throw 'Expected typed row iteration to use the live list count and an integer index'
            }
        }
        if($fixture -eq 'mlir-typed-sibling-row-factory'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @parse_f\d+[^\r\n]+!tsnet.clr_string_array_list' -or
                $typedOutput -notmatch 'func.call @makeProcessor_f\d+[^\r\n]+\(!tsnet.number\) -> !tsnet.clr_record' -or
                $typedOutput -match 'tsnet.make_function|tsnet.clr_delegate|func.call @__tsnet_(frame_|function_)'){
                throw 'Expected direct calls between siblings with typed fields and rows'
            }
        }
        if($fixture -eq 'mlir-typed-nested-row-factory'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @makeProcessor_f\d+[^\r\n]+!tsnet.optional_boolean\) -> !tsnet.clr_record' -or
                $typedOutput -notmatch 'func.call @makeCounter_f\d+[^\r\n]+!tsnet.number\) -> !tsnet.clr_record' -or
                $typedOutput -match 'tsnet.make_function|tsnet.clr_delegate|func.call @__tsnet_(frame_|function_)'){
                throw 'Expected nested factories to receive typed captures in direct calls'
            }
        }
        if($fixture -eq 'mlir-typed-returned-closure-rows'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @[^\s]+\([^\r\n]+: \(!tsnet.clr_record[^\r\n]+!tsnet.string_array[^\r\n]+ -> !tsnet.number' -or
                $typedOutput -notmatch 'func.call @__tsnet_require_string_array\(' -or
                $typedOutput -match 'tsnet.make_function|tsnet.clr_delegate|func.call @__tsnet_(frame_|function_)'){
                throw 'Expected a direct closure call with a typed string row'
            }
        }
        if($fixture -eq 'mlir-typed-mutable-returned-closures'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @makeCounter_f\d+[^\r\n]+ -> !tsnet.clr_record' -or
                $typedOutput -notmatch 'func.call @[^\s]+\([^\r\n]+: \(!tsnet.clr_record[^\r\n]+ -> !tsnet.number' -or
                $typedOutput -notmatch 'tsnet.clr_record_write' -or
                $typedOutput -match 'tsnet.make_function|tsnet.clr_delegate|func.call @__tsnet_(frame_|function_)'){
                throw 'Expected direct calls to a returned arrow with typed fields'
            }
        }
        if($fixture -eq 'mlir-typed-local-arrow-cells'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @consume_f\d+[^\r\n]+!tsnet.clr_record' -or
                $typedOutput -notmatch 'func.call @fail_f\d+[^\r\n]+!tsnet.clr_record' -or
                $typedOutput -notmatch 'tsnet.clr_record_write' -or
                $typedOutput -match 'tsnet.make_function|tsnet.clr_delegate|func.call @__tsnet_(frame_|function_)'){
                throw 'Expected local arrows to share typed fields through direct calls'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-whole-split'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            foreach($name in 'lineSplit','emptyCapture','otherCaptures'){
                $body=[regex]::Match($typedOutput,"(?ms)^  func.func (?:private )?@${name}_f\d+\(.*?^  \}").Value
                $helper=if($name -eq 'otherCaptures'){'__tsnet_split_regexp'}else{'__tsnet_split_regexp_whole_capture'}
                if($body -notmatch "func.call @$helper\(" -or
                    ($name -eq 'otherCaptures' -and $body.Contains('func.call @__tsnet_split_regexp_whole_capture'))){
                    throw "Expected $name to use $helper"
                }
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same regex splits'
            }
        }
        if($fixture -eq 'mlir-typed-bounded-split'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $tokenizer=[regex]::Match($typedOutput,'(?ms)^  func.func (?:private )?@tokenize_f\d+\(.*?^  \}').Value
            if($tokenizer -notmatch 'func.call @__tsnet_split_regexp_whole_capture\(' -or
                $tokenizer -notmatch 'func.call @__tsnet_concat\(' -or
                $tokenizer -notmatch 'func.call @__tsnet_write_string_array\(' -or
                $tokenizer -match 'tsnet.proven_string|func.call @__tsnet_(array|index_get|index_set|add)\('){
                throw 'Expected typed concatenation for the bounded split read'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same bounded split reads'
            }
        }
        if($fixture -eq 'mlir-typed-empty-string-array'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.func @collect_f\d+\([^\r\n]+ -> !tsnet.string_array' -or
                $typedOutput -notmatch 'func.call @__tsnet_push_string_array\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_write_string_array\(' -or
                $typedOutput -match 'func.call @__tsnet_(array|index_get|index_set|add)\('){
                throw 'Expected typed storage for the inferred string array'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same inferred string array'
            }
        }
        if($fixture -eq 'mlir-typed-local-receiver'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $step=[regex]::Match($typedOutput,'(?ms)^  func.func (?:private )?@step_f\d+\(.*?^  \}').Value
            if($step -notmatch '@step_f\d+\(%capture\d+: !tsnet\.clr_record<' -or
                $step -notmatch '"tsnet\.clr_record_write"\(%capture\d+,' -or
                $step -notmatch 'func.call @Counter_read_f\d+\(%capture\d+\)' -or
                $typedOutput -notmatch 'func.call @step_f\d+\(%capture\d+,' -or
                $typedOutput -match 'tsnet.make_function|tsnet.clr_delegate|func.call @__tsnet_(frame_|function_|resolve_this)'){
                throw 'Expected direct local calls that pass the typed receiver'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same receiver captures'
            }
        }
        if($fixture -eq 'mlir-typed-local-arrows'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @hash_f\d+[^\r\n]+!tsnet.uint8_array' -or
                $typedOutput -notmatch 'func.call @offset_f\d+' -or
                $typedOutput -notmatch 'func.call @__tsnet_uint8_read_int\(' -or
                $typedOutput -match 'tsnet.make_function|tsnet.clr_delegate|func.call @__tsnet_(frame_|function_)'){
                throw 'Expected direct calls with typed local arrow captures'
            }
        }
        if($fixture -eq 'mlir-typed-string-row-arguments'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            foreach($name in 'append','argument','report'){
                if($typedOutput -notmatch "func.call @${name}_f\d+[^\r\n]+!tsnet.clr_string_array_list"){
                    throw "Expected typed list argument to $name"
                }
            }
        }
        if($fixture -eq 'mlir-typed-string-rows'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet.clr_list_append[^\r\n]+!tsnet.clr_string_array_list' -or
                $typedOutput -notmatch 'tsnet.clr_list_read[^\r\n]+ -> !tsnet.string_array' -or
                $typedOutput -notmatch 'func.call @__tsnet_require_string_array\(' -or
                $typedOutput -match 'func.call @__tsnet_(array|method_[^\s(]+|index_get)\('){
                throw 'Expected typed string rows shared through ordinary CLR lists'
            }
        }
        if($fixture -eq 'mlir-typed-module-arrows'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet.static_mark' -or $typedOutput -notmatch 'tsnet.static_check' -or
                $typedOutput -notmatch 'func.call @matches_f\d+' -or $typedOutput -notmatch 'func.call @sum_f\d+' -or
                $typedOutput -notmatch 'func.func private @matches_f\d+' -or
                $typedOutput -notmatch 'func.func @sum_f\d+' -or $typedOutput -notmatch 'func.func @importedMatch_f\d+' -or
                $typedOutput -match 'tsnet.make_function|tsnet.clr_delegate|func.call @__tsnet_(frame_|function_)'){
                throw 'Expected initialized module const calls to use direct CLR methods'
            }
        }
        if($fixture -eq 'mlir-typed-module-arrow-array-capture'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.func (?:private )?@growBuffer_f\d+\(' -or
                $typedOutput -notmatch 'func\.func private @ensureSize_f\d+\(%capture\d+: memref<1x!tsnet\.uint8_array, "tsnet\.byref">' -or
                $typedOutput -notmatch 'func\.call @ensureSize_f\d+\(' -or
                $typedOutput -match 'func\.call @__tsnet_frame_'){
                throw 'Expected the nested grow helper to share the direct typed buffer slot.'
            }
        }
        if($fixture -eq 'mlir-typed-record-arguments'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.call @readTupleHeader_f\d+\([^\r\n]+ -> !tsnet.clr_record<'){
                throw 'Expected tuple destructuring to use a direct call with a typed result'
            }
            $scan=[regex]::Match($typedOutput,'(?ms)^  func.func (?:private )?@scanWithOptions_f\d+\(.*?^  \}').Value
            if(!$scan -or $scan -match '@__tsnet_(index_get|call_function|truthy)|func.call @filterInput_'){
                throw 'Expected the omitted filter lookup and call to be skipped'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-record-results'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            foreach($function in 'select','make','forward'){
                if($typedOutput -notmatch "func\.call @${function}_f\d+\([^\r\n]+ -> !tsnet.clr_record<"){
                    throw "Expected a direct call with a typed record result for $function"
                }
            }
            if($typedOutput -match 'tsnet.make_function|func.call @__tsnet_(frame_|function_|method_|property_get|object_fields)'){
                throw 'Expected record results to use the CLR call and field instructions'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-callbacks'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet.clr_delegate_call[^\r\n]+ -> !tsnet.regexp' -or
                $typedOutput -notmatch 'func.call @delayed_f\d+[^\r\n]+ -> !tsnet.regexp' -or
                $typedOutput -match 'tsnet.make_function|func.call @__tsnet_(function_call|construct\()'){
                throw 'Expected regex callbacks to use a typed delegate or a direct call'
            }
        }
        if($fixture -eq 'mlir-typed-regexp-rule-tables'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @fromText_f\d+' -or
                $typedOutput -notmatch 'func.call @replace_f\d+' -or
                $typedOutput -match 'tsnet.make_function|func.call @__tsnet_(property_get|construct\(|method_)'){
                throw 'Expected rule-table methods to compile to direct calls without callable storage'
            }
        }
        if($fixture -eq 'mlir-typed-record-list-factories'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @makeEntry_f\d+[^\r\n]+ -> !tsnet.clr_record<' -or
                $typedOutput -notmatch '"tsnet.clr_list_append"'){
                throw 'Expected a direct call returning a typed record and a typed list append'
            }
        }
        if($fixture -in @('mlir-typed-record-list-byte-fields','mlir-typed-snapshot-record-list')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_set_byte_view\(' -or
                $typedOutput -notmatch 'tsnet.clr_record_list<[^\r\n]+!tsnet.byte_view'){
                throw 'Expected typed list entries to store and copy byte views'
            }
        }
        if($fixture -eq 'mlir-typed-record-list-optional-numbers'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet.clr_record_list<[^\r\n]+!tsnet.number' -or
                $typedOutput -notmatch 'func.call @printHeader_f\d+[^\r\n]+!tsnet.clr_record<'){
                throw 'Expected an optional number field in the typed list layout and helper call'
            }
        }
        if($fixture -eq 'mlir-typed-local-byte-view-captures'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.func @at_f\d+\([^\r\n]+: !tsnet.byte_view' -or
                $typedOutput -notmatch 'func.call @at_f\d+\([^\r\n]+!tsnet.byte_view' -or
                $typedOutput -match 'func.call @__tsnet_frame_|tsnet.make_function'){
                throw 'Expected the local function to receive a typed view directly'
            }
        }
        if($fixture -eq 'mlir-typed-numeric-short-circuits'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -match 'func.call @__tsnet_(box_|numeric_binary)' -or
                $typedOutput -notmatch 'func.call @__tsnet_write_uint8_array\('){
                throw 'Expected direct numeric lowering at bitwise and typed-array operations'
            }
        }
        if($fixture -eq 'mlir-typed-local-date-getters'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_local_date_field\(' -or
                $typedOutput -match 'func.call @__tsnet_(builtin|construct|call_method)'){
                throw 'Expected direct timestamp construction and typed Date getters'
            }
        }
        if($fixture -eq 'mlir-typed-empty-tuple-record-copies'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -match 'func.func @merge_f\d+\(' -or
                $typedOutput -notmatch '!tsnet.clr_record<\{\}>' -or
                $typedOutput -notmatch 'func.call @headerSize_f\d+[^\r\n]+!tsnet.clr_record<'){
                throw 'Expected the empty tuple record and the merged header to stay typed'
            }
        }
        if($fixture -eq 'mlir-typed-tuple-record-forwarding'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @nextLevel_f\d+[^\r\n]+!tsnet.clr_record<' -or
                $typedOutput -notmatch '!tsnet.clr_ordered_record_map<'){
                throw 'Expected the tuple map to pass a typed record directly to its consumer'
            }
        }
        if($fixture -eq 'mlir-typed-tuple-record-arrays'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '!tsnet.clr_ordered_record_map<[^\r\n]+!tsnet.clr_record<[^\r\n]+!tsnet.uint8_array' -or
                $typedOutput -notmatch 'func.call @readOptions_f\d+[^\r\n]+!tsnet.clr_record<'){
                throw 'Expected the tuple map to store and forward a record with a typed byte array'
            }
        }
        if($fixture -eq 'mlir-typed-record-copies'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -match 'func.func @merge_f\d+\(' -or
                $typedOutput -notmatch '"tsnet.clr_record_new"\(\) : \(\) -> !tsnet.clr_record<'){
                throw 'Expected a typed record in place of the copy loops'
            }
        }
        if($fixture -in @('mlir-typed-byte-record-fields','mlir-typed-byte-record-fields-list')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.func @headerSize_f\d+\([^\r\n]+!tsnet.clr_record<[^\r\n]+!tsnet.byte_record' -or
                $typedOutput -notmatch '"tsnet.clr_record_read"[^\r\n]+ -> !tsnet.byte_record'){
                throw 'Expected a direct read of the typed byte record field'
            }
        }
        if($fixture -eq 'mlir-typed-optional-byte-records'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.func @copyHeader_f\d+\([^\r\n]+!tsnet.byte_record' -or
                $typedOutput -notmatch '"tsnet.clr_record_missing"\(\) : \(\) -> !tsnet.byte_record'){
                throw 'Expected an optional byte record in the direct call signature'
            }
        }
        if($fixture -eq 'mlir-typed-optional-byte-record-for-in'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_byte_record_for_in_keys[^\r\n]+ -> !tsnet.string_array' -or
                $typedOutput -notmatch '"tsnet.clr_record_missing"\(\) : \(\) -> !tsnet.byte_record'){
                throw 'Expected typed for-in over a possibly missing byte record'
            }
        }
        if($fixture -in @('mlir-typed-absent-byte-record-fields','mlir-typed-copied-byte-record-fields')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '"tsnet.clr_record_read"[^\r\n]+ -> !tsnet.byte_record' -or
                $typedOutput -notmatch 'func.call @__tsnet_byte_record_for_in_keys[^\r\n]+ -> !tsnet.string_array' -or
                ($fixture -eq 'mlir-typed-absent-byte-record-fields' -and
                    $typedOutput -match 'func.call @__tsnet_new_(enumerable_)?byte_record') -or
                ($fixture -eq 'mlir-typed-copied-byte-record-fields' -and
                    ($typedOutput -match 'func.func @merge_f\d+\(' -or
                     $typedOutput -notmatch '!tsnet.clr_ordered_record_map<[^\r\n]+!tsnet.clr_record<[^\r\n]+!tsnet.byte_record'))){
                throw 'Expected the absent field to stay typed without creating a byte record'
            }
        }
        if($fixture -eq 'mlir-typed-byte-records'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_byte_record_keys[^\r\n]+ -> !tsnet.string_array'){
                throw 'Expected Object.keys on a byte record to return a typed string array'
            }
        }
        if($fixture -eq 'mlir-typed-callback-arguments'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.func @includeEntry_f\d+\([^\r\n]+, %a\d+: i1\)'){
                throw 'Expected a plain boolean for the optional callback presence'
            }
        }
        Copy-Item runtime/bin/Release/net10.0/Tsnet.Runtime.dll "$directory/Tsnet.Runtime.dll" -Force
        $assemblies=@('App')
        if($fixture -eq 'mlir-typed-byte-record-helper'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.call @inspect_' -or $typedOutput -notmatch 'func\.call @__tsnet_require_byte_view_index'){
                throw 'Expected direct calls and checked byte views in the helper'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw "Default and typed compilation differ: $fixture"
            }
            $assemblies+='Default'
        }
        if($fixture -in @('mlir-typed-tuple-map-bare-directories','mlir-typed-tuple-map-module-directory')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet\.clr_ordered_record_map' -or $typedOutput -notmatch 'tsnet\.clr_record_map_keys'){
                throw 'Expected a typed map for the nested directories'
            }
            if($fixture -eq 'mlir-typed-tuple-map-module-directory' -and $typedOutput -notmatch 'tsnet\.static_read'){
                throw 'Expected the checked module directory read'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw "Default and typed compilation differ: $fixture"
            }
            $assemblies+='Default'
        }
        if($fixture -in @('mlir-typed-class-static-methods','mlir-typed-class-static-construction','mlir-typed-class-static-alias')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($fixture -eq 'mlir-typed-class-static-methods'){
                if($typedOutput -notmatch 'tsnet\.static_check[^\r\n]*\r?\n[^\r\n]*func\.call @argument_' -or
                    $typedOutput -notmatch 'func\.call @Rules_check_'){
                    throw 'Expected a checked direct static method call'
                }
            } elseif($fixture -eq 'mlir-typed-class-static-alias'){
                if($typedOutput -notmatch 'tsnet\.static_check[^\r\n]*\r?\n[^\r\n]*tsnet\.static_mark' -or
                    $typedOutput -notmatch 'func\.call @Lexer_lex_'){
                    throw 'Expected a checked alias initialization and a direct static method call'
                }
            } elseif($typedOutput -notmatch 'tsnet\.clr_record_new' -or
                $typedOutput -notmatch 'func\.call @Lexer_constructor_'){
                throw 'Expected typed construction inside the static method'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw "Default and typed compilation differ: $fixture"
            }
            $assemblies+='Default'
        }
        if($fixture -eq 'mlir-typed-regexp-capture-local'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func\.call @__tsnet_match_capture\(' -or
                $typedOutput -notmatch 'func\.call @tag_f\d+\([^\r\n]+: \(!tsnet\.optional_string\)' -or
                $typedOutput -notmatch 'memref<1x!tsnet\.string>'){
                throw 'Expected a typed capture local and direct string argument'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different regex capture locals'
            }
        }
        if($fixture -eq 'mlir-typed-string-fallback-receiver'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            foreach($callee in @('trim_text', 'regexp_exec', 'read_string_index', 'require_property_receiver')){
                if($typedOutput -notmatch "func\.call @__tsnet_$callee\("){
                    throw "Missing typed string operation $callee"
                }
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation emitted different string receiver code'
            }
        }
        if($fixture -eq 'mlir-typed-string-match'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_regexp_exec' -or $typedOutput -notmatch 'func.call @__tsnet_match_capture'){
                throw 'Expected typed match and capture calls'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw "Default and typed compilation differ: $fixture"
            }
            $assemblies+='Default'
        }
        if($fixture -in @('mlir-typed-unused-object-spread','mlir-typed-unused-object-field','mlir-typed-unused-closure-factory')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -match 'clr_record_new|func.call @__tsnet_object_fields'){
                throw 'Expected initializer effects without allocating the unused objects'
            }
            if($fixture -eq 'mlir-typed-unused-closure-factory' -and
                ($typedOutput -match '@memoize_f\d+\(' -or $typedOutput -notmatch 'func.call @announce_f\d+\(')){
                throw 'Expected factory arguments without the unused factory call'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw "Default and typed compilation differ: $fixture"
            }
            $assemblies+='Default'
        }
        if($fixture -eq 'mlir-typed-unused-weak-map'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -match 'clr_weak_map_new|func\.func @lookup_'){
                throw 'Expected the unused WeakMap and helper to be absent'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw "Default and typed compilation differ: $fixture"
            }
            $assemblies+='Default'
        }
        if($fixture -eq 'mlir-typed-computed-record-reads'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet.clr_record_read' -or $typedOutput -notmatch 'tsnet.string_equal'){
                throw 'Expected typed field reads selected by string comparison'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw "Default and typed compilation differ: $fixture"
            }
            $assemblies+='Default'
        }
        if($fixture -eq 'mlir-typed-nested-record-producer'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '!tsnet.clr_record<\{[^\r\n]* = !tsnet.clr_record<'){
                throw 'Expected the producer to supply a nested CLR record layout'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw "Default and typed compilation differ: $fixture"
            }
            $assemblies+='Default'
        }
        if($fixture -eq 'mlir-typed-record-list-at'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet.clr_list_read' -or $typedOutput -notmatch 'tsnet_record_list_at_index'){
                throw 'Expected typed record list reads and relative index conversion'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw "Default and typed compilation differ: $fixture"
            }
            $assemblies+='Default'
        }
        if($fixture -eq 'mlir-typed-computed-record-writes'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet.clr_record_write' -or $typedOutput -notmatch 'tsnet.string_equal'){
                throw 'Expected direct record writes selected by string comparison'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw "Default and typed compilation differ: $fixture"
            }
            $assemblies+='Default'
        }
        if($fixture -eq 'mlir-typed-weak-map-record-lists'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch '!tsnet.clr_weak_map<!tsnet.clr_record_list<' -or
                $typedOutput -notmatch 'tsnet.clr_list_remove_last'){
                throw 'Expected a WeakMap of typed record lists and direct list mutation'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw "Default and typed compilation differ: $fixture"
            }
            $assemblies+='Default'
        }
        if($fixture -eq 'mlir-typed-record-list-pop'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet.clr_list_remove_last'){
                throw 'Expected direct removal from the typed record list'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw "Default and typed compilation differ: $fixture"
            }
            $assemblies+='Default'
        }
        if($fixture -eq 'mlir-typed-weak-maps'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'tsnet.clr_weak_map_new' -or $typedOutput -notmatch 'tsnet.clr_weak_map_call'){
                throw 'Expected typed weak-map allocation and operations'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --no-dynamic --no-optimize $source "$directory/NoOptimize.dll"
            if($LASTEXITCODE){throw "Unoptimized compilation failed: $fixture"}
            $assemblies+='NoOptimize'
        }
        if($fixture -eq 'mlir-typed-guarded-function-variants'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            $measure=[regex]::Matches($typedOutput,'(?m)^  func\.func @measure_f\d+\([^\r\n]*')
            if($measure.Count -ne 2 -or $measure[0].Value -notmatch '!tsnet\.(optional_)?string' -or
                $measure[1].Value -notmatch '!tsnet\.clr_record'){
                throw 'Expected separate typed string and record calls'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/default.mlir") -cne $typedOutput){
                throw 'Default and typed-only compilation must emit the same guarded function variants'
            }
            $assemblies+= 'Default'
        }
        if($fixture -eq 'mlir-typed-date-inputs'){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($typedOutput -notmatch 'func.call @__tsnet_parse_date\(' -or
                $typedOutput -notmatch 'func.call @__tsnet_parse_number\(' -or
                $typedOutput -match 'func.call @__tsnet_(construct|loose_equal)'){
                throw 'Expected typed Date input and scalar equality'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --no-dynamic --no-optimize $source "$directory/NoOptimize.dll"
            if($LASTEXITCODE){throw "Unoptimized compilation failed: $fixture"}
            $assemblies+= 'NoOptimize'
        }
        if($options.Count -ne 0){
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --emit-mlir "$directory/default.mlir" $source "$directory/Default.dll"
            if($LASTEXITCODE){throw "Default compilation failed: $fixture"}
            if([IO.File]::ReadAllText("$directory/selected.mlir") -cne [IO.File]::ReadAllText("$directory/default.mlir")){
                throw "Default compilation changed typed lowering: $fixture"
            }
            $assemblies+= 'Default'
        }
        if($fixture -in @('mlir-typed-record-list-comment-values','mlir-typed-short-circuited-byte-lengths','mlir-typed-comment-arguments','mlir-typed-truthy-byte-lengths','mlir-typed-guarded-byte-copy','mlir-typed-mixed-primitive-flags','mlir-typed-tuple-record-copies-options','mlir-typed-tuple-map-literals')){
            $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
            if($fixture -eq 'mlir-typed-record-list-comment-values' -and
                $typedOutput -notmatch '!tsnet.clr_record_list<\{[^\r\n]+ = !tsnet.string_or_byte_view\}>'){
                throw 'Expected a typed comment field in the record list'
            }
            if($fixture -eq 'mlir-typed-short-circuited-byte-lengths' -and
                ($typedOutput -notmatch 'call @__tsnet_primitive_loose_equal' -or
                 $typedOutput -notmatch 'call @__tsnet_primitive_as_number')){
                throw 'Expected a typed length comparison and numeric fallback'
            }
            if($fixture -eq 'mlir-typed-comment-arguments' -and
                ($typedOutput -notmatch '@inspect_f\d+\(%a\d+: !tsnet.string_or_byte_view\)' -or
                 $typedOutput -notmatch '@inspectArrow_f\d+\(%a\d+: !tsnet.string_or_byte_view\)')){
                throw 'Expected typed comment parameters in both callees'
            }
            if($fixture -eq 'mlir-typed-truthy-byte-lengths' -and
                ($typedOutput -notmatch 'call @__tsnet_primitive_as_number' -or
                 $typedOutput -notmatch '@sumBytes_f\d+\(%a\d+: !tsnet.number\)')){
                throw 'Expected a numeric projection and a numeric parameter'
            }
            if($fixture -eq 'mlir-typed-guarded-byte-copy' -and
                ($typedOutput -notmatch 'call @__tsnet_text_or_bytes_as_view' -or
                 $typedOutput -notmatch 'call @__tsnet_set_byte_view')){
                throw 'Expected the guarded source to use the typed byte-view copy'
            }
            if($fixture -eq 'mlir-typed-mixed-primitive-flags' -and
                ($typedOutput -notmatch '!tsnet.clr_record_list<\{[^\r\n]+ = !tsnet.primitive_value\}>' -or
                 $typedOutput -notmatch '@writeFlag_f\d+\([^\r\n]+: !tsnet.primitive_value\)' -or
                 $typedOutput -notmatch 'call @__tsnet_primitive_to_number')){
                throw 'Expected a typed flag in the list and callee with numeric coercion at the write'
            }
            if($fixture -eq 'mlir-typed-tuple-map-literals' -and
                ($typedOutput -notmatch '@print_f\d+\(%a\d+: !tsnet.clr_ordered_record_map<' -or
                 [regex]::Matches($typedOutput, '"tsnet.clr_record_map_write"').Count -ne 3)){
                throw 'Expected the literal entries to initialize the typed ordered map'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --no-dynamic --no-optimize $source "$directory/NoOptimize.dll"
            if($LASTEXITCODE){throw "Unoptimized compilation failed: $fixture"}
            $assemblies+= 'NoOptimize'
        }
        if($fixture -in @('mlir-typed-byte-view-prefix','mlir-typed-tuple-map-reads','mlir-typed-mixed-tuple-map','mlir-typed-tuple-map-unwrap','mlir-typed-tuple-map-overlay','mlir-typed-tuple-map-overlay-defaults','mlir-typed-record-reassignment-sequence','mlir-typed-chained-record-copies','mlir-typed-tuple-map-list-bytes','mlir-typed-tuple-map-overlay-named-base','mlir-typed-tuple-map-overlay-empty-rebind','mlir-typed-tuple-map-overlay-shared-base','mlir-typed-tuple-map-overlay-variable-keys','mlir-typed-tuple-map-overlay-mixed-values','mlir-typed-tuple-map-flat-recursion','mlir-typed-tuple-map-nested-directories','mlir-typed-tuple-map-directory-options','mlir-typed-tuple-map-shared-directory')){
            if($fixture -eq 'mlir-typed-tuple-map-overlay-mixed-values'){
                $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
                if($typedOutput -notmatch '= !tsnet.primitive_value' -or
                    $typedOutput -notmatch 'func.call @__tsnet_date_from_primitive\('){
                    throw 'Expected the mixed option field and Date conversion to stay typed'
                }
            }
            if($fixture -eq 'mlir-typed-tuple-map-shared-directory' -and
                [regex]::Matches([IO.File]::ReadAllText("$directory/selected.mlir"), '"tsnet.clr_record_map_new"').Count -ne 2){
                throw 'Expected one map for the shared directory and one for the root'
            }
            if($fixture -eq 'mlir-typed-tuple-map-flat-recursion' -and
                [regex]::Matches([IO.File]::ReadAllText("$directory/selected.mlir"), 'func.call @flatten_f\d+\(').Count -ne 1){
                throw 'Expected one entry call and no recursive call for the proved flat input'
            }
            if($fixture -eq 'mlir-typed-tuple-map-list-bytes' -and
                [IO.File]::ReadAllText("$directory/selected.mlir") -notmatch 'call @__tsnet_set_byte_view'){
                throw 'Expected a typed copy from the byte view stored in the list'
            }
            if($fixture -eq 'mlir-typed-tuple-map-overlay-defaults'){
                $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
                if($typedOutput -notmatch 'func.func private @print_f\d+\([^\r\n]+, %a\d+: !tsnet.optional_boolean\)' -or
                    $typedOutput -notmatch 'func.func private @start_f\d+\([^\r\n]+, %a\d+: !tsnet.optional_boolean\)'){
                    throw 'Expected the forwarded undefined parameters to use the omitted scalar ABI'
                }
            }
            if($fixture -eq 'mlir-typed-mixed-tuple-map'){
                $typedOutput=[IO.File]::ReadAllText("$directory/selected.mlir")
                if([regex]::Matches($typedOutput,'"tsnet.clr_record_map_read"').Count -ne 1 -or
                    !$typedOutput.Contains('"\49\74\65\6D\33" = i1')){
                    throw 'Expected one typed map lookup and a tuple tag on the entry'
                }
            }
            if($fixture -eq 'mlir-typed-tuple-map-reads' -and
                [regex]::Matches([IO.File]::ReadAllText("$directory/selected.mlir"), '"tsnet.clr_record_map_read"').Count -ne 3){
                throw 'Expected one lookup for the alias and one each for the direct test and read'
            }
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --no-dynamic --no-optimize $source "$directory/NoOptimize.dll"
            if($LASTEXITCODE){throw "Unoptimized compilation failed: $fixture"}
            $assemblies+= 'NoOptimize'
        }
        if($fixture -eq 'mlir-typed-copied-byte-record-fields'){
            $project=Join-Path $directory 'tsconfig.json'
            $config=@{compilerOptions=@{strict=$false;target='ES2022';module='esnext';types=@()};files=@((Resolve-Path $source).Path)}
            [IO.File]::WriteAllText($project,($config | ConvertTo-Json -Depth 4))
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --project $project --no-dynamic --emit-mlir "$directory/nonstrict-typed.mlir" $source "$directory/NonStrictTyped.dll"
            if($LASTEXITCODE){throw "Typed compilation failed with strict checks disabled: $fixture"}
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --project $project --emit-mlir "$directory/nonstrict-default.mlir" $source "$directory/NonStrictDefault.dll"
            if($LASTEXITCODE -or [IO.File]::ReadAllText("$directory/nonstrict-typed.mlir") -cne [IO.File]::ReadAllText("$directory/nonstrict-default.mlir")){
                throw "Default compilation changed typed lowering with strict checks disabled: $fixture"
            }
            $assemblies+= 'NonStrictTyped','NonStrictDefault'
        }
        if($fixture -in @('mlir-typed-regexp-matches','mlir-typed-regexp-records','mlir-typed-regexp-optional-concat','mlir-typed-string-replace','mlir-typed-regexp-returns','mlir-typed-string-regexp-union','mlir-typed-regexp-method-arguments','mlir-typed-regexp-replacement','mlir-typed-regexp-editor','mlir-typed-regexp-rule-tables','mlir-typed-regexp-callbacks','mlir-typed-math-extrema','mlir-typed-regexp-arrays','mlir-typed-regexp-closures','mlir-typed-regexp-closure-fields','mlir-typed-regexp-shared-records','mlir-typed-regexp-shared-records-import','mlir-typed-regexp-shared-records-write','mlir-typed-regexp-record-spread','mlir-typed-regexp-record-results','mlir-typed-module-arrows','mlir-typed-module-arrows-tdz','mlir-typed-local-arrows','mlir-typed-local-arrow-cells','mlir-typed-mutable-returned-closures','mlir-typed-returned-closure-rows','mlir-typed-nested-row-factory','mlir-typed-sibling-row-factory','mlir-typed-string-row-iteration','mlir-typed-string-iteration','mlir-typed-owned-integer-arrays','mlir-typed-integer-array-iteration','mlir-typed-owned-array-destructuring','mlir-typed-array-constructor-aliases','mlir-typed-byte-constructor-alias','mlir-typed-array-arrow-results','mlir-typed-record-initializer-static','mlir-typed-array-assignments','mlir-typed-array-reused-counter','mlir-typed-sized-byte-arrays','mlir-typed-array-assignments-byte-write','mlir-typed-byte-window-copies','mlir-typed-byte-window-order','mlir-typed-byte-bitwise-reads','mlir-typed-byte-window-sets','mlir-typed-byte-window-set-order','mlir-typed-byte-array-conversions','mlir-typed-byte-records','mlir-typed-record-list-slices','mlir-typed-string-rows','mlir-typed-string-row-arguments')){
            dotnet compiler/bin/Release/net10.0/tsnetc.dll --no-dynamic --no-optimize $source "$directory/NoOptimize.dll"
            if($LASTEXITCODE){throw "Unoptimized compilation failed: $fixture"}
            $assemblies+= 'NoOptimize'
        }
        try {
            $ErrorActionPreference='Continue'
            foreach($assembly in $assemblies){
                $actual=(& dotnet exec --runtimeconfig compiler/bin/Release/net10.0/tsnetc.runtimeconfig.json "$directory/$assembly.dll" 2> "$directory/$assembly-stderr.txt") -join "`n"
                if($LASTEXITCODE -ne $expectedExit -or $actual -cne $expected){throw "Output or exit status differs from Node: $fixture ($assembly)"}
                if($fixture -eq 'mlir-typed-string-rows-missing' -and
                    ((Get-Content "$directory/$assembly-stderr.txt" -Raw) -notmatch "TypeError: Cannot read properties of undefined \(reading '0'\)")){
                    throw "Expected a JavaScript TypeError with the numeric index: $fixture ($assembly)"
                }
                if($fixture -eq 'mlir-typed-module-arrows-tdz' -and
                    ((Get-Content "$directory/$assembly-stderr.txt" -Raw) -notmatch 'ReferenceError: Cannot access binding before initialization')){
                    throw "Expected a JavaScript ReferenceError: $fixture ($assembly)"
                }
            }
        } finally { $ErrorActionPreference=$previous }
    }
    & "$PSScriptRoot/test-mlir-closed-generic-classes.ps1" -SkipBuild
    if($LASTEXITCODE){throw 'Closed generic class checks failed'}
    & "$PSScriptRoot/test-mlir-class-array-fields.ps1" -SkipBuild
    if($LASTEXITCODE){throw 'Class array field checks failed'}
    & "$PSScriptRoot/test-mlir-raw-string-arrays.ps1" -SkipBuild
    if($LASTEXITCODE){throw 'Raw string array checks failed'}
    & "$PSScriptRoot/test-mlir-raw-mixed-arrays.ps1" -SkipBuild
    if($LASTEXITCODE){throw 'Raw mixed array checks failed'}
    & "$PSScriptRoot/test-mlir-modules.ps1" -SkipBuild
    & "$PSScriptRoot/test-mlir-decorators.ps1" -SkipBuild
    & "$PSScriptRoot/test-mlir-builtins.ps1" -SkipBuild
    & "$PSScriptRoot/test-mlir-union-record-list-filter.ps1" -SkipBuild
    if($LASTEXITCODE){throw 'Union record filter checks failed'}
    # Expected compiler failures above must not leak a failure exit code to a
    # caller that chains this script with other checks.
    $global:LASTEXITCODE=0
} finally { Pop-Location }
