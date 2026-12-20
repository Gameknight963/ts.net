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
  read: () => number;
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
		for _, name := range []string{"onValue", "read", "generic", "overloaded", "rest", "withThis"} {
			if fields[name].mayBeCallable == 0 {
				t.Errorf("%s lost callable type information", name)
			}
		}
		if fields["value"].mayBeCallable != 0 {
			t.Error("non-callable field marked callable")
		}
		for _, name := range []string{"onValue", "read"} {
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
	})
}
