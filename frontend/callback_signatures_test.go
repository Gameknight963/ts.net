package main

import (
	"testing"

	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/checker"
)

func TestShapeFieldsExportSimpleCallbackSignatures(t *testing.T) {
	withReflectionProgram(t, `
interface Context { value: number }
interface Visitor {
  value: number;
  onValue?: (value: number) => void;
  onAny: (value: any) => void;
  read: () => number;
  createRegex: (source: string) => RegExp;
  generic: <T>(value: T) => T;
  overloaded: { (value: number): number; (value: string): string };
  rest: (...values: number[]) => number;
  withThis: (this: Context, value: number) => void;
}

interface OtherVisitor { onValue?: (value: number) => void }
`, func(b *irBuilder, file *ast.SourceFile) {
		b.textIDs = map[string]int{}
		b.typeIDs = map[*checker.Type]int{}
		b.primitives = map[int]int{}
		b.symbolIDs = map[*ast.Symbol]int{}

		id := b.typ(b.c.GetDeclaredTypeOfSymbol(file.Locals["Visitor"]))
		shape := b.types[id-1]
		fields := map[string]irField{}
		for field := shape.fields; field != 0; field = b.fields[field-1].next {
			entry := b.fields[field-1]
			fields[b.texts[entry.name-1]] = entry
		}
		for _, name := range []string{"onValue", "onAny", "read", "createRegex", "generic", "overloaded", "rest", "withThis"} {
			if fields[name].mayBeCallable == 0 {
				t.Errorf("%s lost callable type information", name)
			}
		}
		if fields["value"].mayBeCallable != 0 {
			t.Error("non-callable field marked callable")
		}
		for _, name := range []string{"onValue", "onAny", "read", "createRegex"} {
			if fields[name].callbackSignature == 0 {
				t.Errorf("%s has no exported callback signature", name)
			}
		}
		if fields["onValue"].callbackSignature == 0 || fields["read"].callbackSignature == 0 {
			return
		}
		if fields["onValue"].optional == 0 {
			t.Error("onValue lost its optional field marker")
		}
		otherID := b.typ(b.c.GetDeclaredTypeOfSymbol(file.Locals["OtherVisitor"]))
		for field := b.types[otherID-1].fields; field != 0; field = b.fields[field-1].next {
			entry := b.fields[field-1]
			if b.texts[entry.name-1] == "onValue" && entry.callbackSignature != fields["onValue"].callbackSignature {
				t.Error("equivalent callback fields received different signature IDs")
			}
		}
		for _, name := range []string{"generic", "overloaded", "rest", "withThis"} {
			if fields[name].callbackSignature != 0 {
				t.Errorf("unsupported callback %s was exported", name)
			}
		}

		voidSignature := b.types[fields["onValue"].callbackSignature-1]
		if voidSignature.kind != 10 || voidSignature.flags&1 == 0 ||
			b.types[b.fields[voidSignature.fields-1].typ-1].kind != 0 {
			t.Errorf("unexpected onValue signature: %+v", voidSignature)
		}
		readSignature := b.types[fields["read"].callbackSignature-1]
		if readSignature.kind != 10 || readSignature.flags != 0 || readSignature.fields != 0 ||
			b.types[readSignature.element-1].kind != 0 {
			t.Errorf("unexpected read signature: %+v", readSignature)
		}
		regexSignature := b.types[fields["createRegex"].callbackSignature-1]
		if regexSignature.kind != 10 || regexSignature.flags != 0 || regexSignature.fields == 0 ||
			b.types[regexSignature.element-1].kind != irRegExpTypeKind {
			t.Errorf("unexpected RegExp callback signature: %+v", regexSignature)
		}
		anySignature := b.types[fields["onAny"].callbackSignature-1]
		if anySignature.kind != 10 || anySignature.flags&1 == 0 || anySignature.fields == 0 ||
			b.types[b.fields[anySignature.fields-1].typ-1].kind != 4 {
			t.Errorf("unexpected any callback signature: %+v", anySignature)
		}
	})
}

func TestNullableCallbackSignatureKeepsNullishStatesDistinct(t *testing.T) {
	withReflectionProgram(t, `
interface NullableVisitor {
  handler: ((value: number) => number) | null;
  optionalHandler?: ((value: number) => number) | null;
  maybeUndefined: ((value: number) => number) | undefined;
  maybeEither: ((value: number) => number) | null | undefined;
}
`, func(b *irBuilder, file *ast.SourceFile) {
		b.textIDs = map[string]int{}
		b.typeIDs = map[*checker.Type]int{}
		b.primitives = map[int]int{}
		b.symbolIDs = map[*ast.Symbol]int{}

		id := b.typ(b.c.GetDeclaredTypeOfSymbol(file.Locals["NullableVisitor"]))
		fields := map[string]irField{}
		for field := b.types[id-1].fields; field != 0; field = b.fields[field-1].next {
			entry := b.fields[field-1]
			fields[b.texts[entry.name-1]] = entry
		}
		if fields["handler"].callbackSignature == 0 {
			t.Error("a required callback | null field lost its signature")
		}
		if fields["maybeUndefined"].callbackSignature == 0 {
			t.Error("a callback | undefined field lost its signature")
		}
		for _, name := range []string{"optionalHandler", "maybeEither"} {
			if fields[name].callbackSignature != 0 {
				t.Errorf("%s collapsed distinct nullish states into a nullable delegate", name)
			}
		}
	})
}

func TestShapeFieldsExportTypedReferenceCallbackSignatures(t *testing.T) {
	withReflectionProgram(t, `
interface DataHandler {
  onData?: (error: Error | null, chunk: Uint8Array, final: boolean) => void;
  onFlateError?: (error: FlateError | null, chunk: Uint8Array, final: boolean) => void;
  onFlateErrorValue?: (error: FlateError) => void;
  onError?: (error: ErrorLookalike | null) => void;
  onSubclassError?: (error: NativeErrorSubclass | null) => void;
  onWords?: (chunk: Uint16Array) => void;
  lookalike?: (chunk: { readonly length: number; readonly [index: number]: number }) => void;
}

interface FlateError extends Error { code: number }
interface ErrorLookalike { name: string; message: string; code: number }
class NativeErrorSubclass extends Error { code = 0 }
class CallbackOwner {
  handler!: (error: Error | null, chunk: Uint8Array, final: boolean) => void;
  send(error: Error | null, chunk: Uint8Array): void { this.handler(error, chunk, true); }
}

`, func(b *irBuilder, file *ast.SourceFile) {
		b.textIDs = map[string]int{}
		b.typeIDs = map[*checker.Type]int{}
		b.primitives = map[int]int{}
		b.symbolIDs = map[*ast.Symbol]int{}

		id := b.typ(b.c.GetDeclaredTypeOfSymbol(file.Locals["DataHandler"]))
		fields := map[string]irField{}
		for field := b.types[id-1].fields; field != 0; field = b.fields[field-1].next {
			entry := b.fields[field-1]
			fields[b.texts[entry.name-1]] = entry
		}
		signatureID := fields["onData"].callbackSignature
		if signatureID == 0 {
			t.Fatal("onData has no exported callback signature")
		}
		flateErrorSignatureID := fields["onFlateError"].callbackSignature
		if flateErrorSignatureID == 0 {
			t.Fatal("an explicit Error subtype has no exported callback signature")
		}
		if fields["onError"].callbackSignature != 0 {
			t.Fatal("a structural Error lookalike received the native Error ABI")
		}
		if fields["onSubclassError"].callbackSignature != 0 {
			t.Fatal("a class extending Error received the native Error ABI")
		}
		if flateErrorSignatureID != signatureID {
			t.Fatal("an explicit Error subtype did not share the native Error callback ABI")
		}
		if fields["onFlateErrorValue"].callbackSignature == 0 {
			t.Fatal("a non-null explicit Error subtype has no callback signature")
		}
		flateError := b.c.GetDeclaredTypeOfSymbol(file.Locals["FlateError"])
		flateErrorID := b.typ(flateError)
		if b.types[flateErrorID-1].kind == 4 {
			t.Fatal("an Error subtype was erased to the native Error type outside callback metadata")
		}
		foundCode := false
		for field := b.types[flateErrorID-1].fields; field != 0; field = b.fields[field-1].next {
			if b.texts[b.fields[field-1].name-1] == "code" {
				foundCode = true
				break
			}
		}
		if !foundCode {
			t.Fatal("an Error subtype lost its code field")
		}
		if fields["lookalike"].callbackSignature != 0 {
			t.Fatal("a typed-array lookalike received a direct array ABI")
		}
		if fields["onWords"].callbackSignature != 0 {
			t.Fatal("an unsupported typed-array family received a direct callback ABI")
		}
		signature := b.types[signatureID-1]
		if signature.kind != 10 || signature.flags&1 == 0 {
			t.Fatalf("unexpected onData signature: %+v", signature)
		}
		parameters := make([]irField, 0, 3)
		for field := signature.fields; field != 0; field = b.fields[field-1].next {
			parameters = append(parameters, b.fields[field-1])
		}
		if len(parameters) != 3 {
			t.Fatalf("onData has %d parameters, want 3", len(parameters))
		}
		if b.types[parameters[0].typ-1].kind != 4 || b.types[parameters[0].typ-1].flags&irTypedErrorFlag == 0 {
			t.Errorf("error | null was not preserved as the typed Error reference")
		}
		if parameters[1].arrayFamily != 1 {
			t.Errorf("Uint8Array callback parameter has family %d, want Uint8", parameters[1].arrayFamily)
		}
		if b.types[parameters[2].typ-1].kind != 2 {
			t.Errorf("final parameter has type kind %d, want boolean", b.types[parameters[2].typ-1].kind)
		}
		owner := b.c.GetDeclaredTypeOfSymbol(file.Locals["CallbackOwner"])
		send := b.c.GetTypeOfPropertyOfType(owner, "send")
		signatures := b.c.GetSignaturesOfType(send, checker.SignatureKindCall)
		if len(signatures) != 1 {
			t.Fatal("CallbackOwner.send has no call signature")
		}
		if sendError := b.typ(b.c.GetTypeOfSymbol(signatures[0].Parameters()[0])); b.types[sendError-1].flags&irTypedErrorFlag == 0 {
			t.Errorf("Error | null method parameter was not preserved as the typed Error reference")
		}
		for _, statement := range file.Statements.Nodes {
			b.lower(statement)
		}
		methodError := false
		methodErrorSymbol := 0
		for _, node := range b.nodes {
			if node.kind == 13 && node.name != 0 && b.texts[node.name-1] == "error" {
				methodError = true
				methodErrorSymbol = node.symbol
				if b.types[node.typ-1].flags&irTypedErrorFlag == 0 {
					t.Errorf("lowered Error | null parameter has type flags %d", b.types[node.typ-1].flags)
				}
			}
		}
		if !methodError {
			t.Error("no lowered Error | null method parameter was found")
		}
		if methodErrorSymbol != 0 && b.symbols[methodErrorSymbol-1].typ > 0 &&
			b.types[b.symbols[methodErrorSymbol-1].typ-1].flags&irTypedErrorFlag == 0 {
			t.Errorf("Error | null parameter symbol has type flags %d", b.types[b.symbols[methodErrorSymbol-1].typ-1].flags)
		}
		for _, node := range b.nodes {
			if node.kind == 3 && node.name != 0 && b.texts[node.name-1] == "error" && node.symbol == methodErrorSymbol &&
				b.types[node.typ-1].flags&irTypedErrorFlag == 0 {
				t.Errorf("Error | null parameter read has type flags %d", b.types[node.typ-1].flags)
			}
		}
	})
}

func TestInferredObjectExportsAnyCallbackSignature(t *testing.T) {
	withReflectionProgram(t, `
const visitor = { onValue: (value: any): void => {} };
`, func(b *irBuilder, file *ast.SourceFile) {
		b.textIDs = map[string]int{}
		b.typeIDs = map[*checker.Type]int{}
		b.primitives = map[int]int{}
		b.symbolIDs = map[*ast.Symbol]int{}

		id := b.typ(b.c.GetTypeOfSymbol(file.Locals["visitor"]))
		for field := b.types[id-1].fields; field != 0; field = b.fields[field-1].next {
			entry := b.fields[field-1]
			if b.texts[entry.name-1] != "onValue" {
				continue
			}
			if entry.callbackSignature == 0 {
				t.Fatal("an inferred any callback has no exported signature")
			}
			signature := b.types[entry.callbackSignature-1]
			if signature.kind != 10 || signature.flags&1 == 0 || signature.fields == 0 ||
				b.types[b.fields[signature.fields-1].typ-1].kind != 4 {
				t.Fatalf("unexpected inferred any callback signature: %+v", signature)
			}
			return
		}
		t.Fatal("the inferred callback field was not exported")
	})
}
