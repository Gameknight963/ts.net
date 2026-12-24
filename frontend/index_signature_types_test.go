package main

import (
	"testing"

	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/checker"
)

func TestIndexSignatureValueTypesRemainDistinct(t *testing.T) {
	withReflectionProgram(t, `
type Numeric = Record<number, Uint8Array>;
type OptionalNumeric = Record<number, Uint8Array> | undefined;
type NullableNumeric = Record<number, Uint8Array> | null;
type NullishNumeric = Record<number, Uint8Array> | null | undefined;
type StringKey = Record<string, Uint8Array>;
interface Both {
  [key: string]: Uint8Array;
  [key: number]: Uint8Array;
}
`, func(b *irBuilder, file *ast.SourceFile) {
		b.textIDs = map[string]int{}
		b.typeIDs = map[*checker.Type]int{}
		b.primitives = map[int]int{}
		b.symbolIDs = map[*ast.Symbol]int{}

		for _, test := range []struct {
			name       string
			wantNumber bool
			wantFamily int
			wantFlags  int
		}{
			{name: "Numeric", wantNumber: true, wantFamily: 1},
			{name: "OptionalNumeric", wantNumber: true, wantFamily: 1, wantFlags: irNumberIndexMayBeUndefined},
			{name: "NullableNumeric", wantNumber: true, wantFamily: 1, wantFlags: irNumberIndexMayBeNull},
			{name: "NullishNumeric", wantNumber: true, wantFamily: 1,
				wantFlags: irNumberIndexMayBeUndefined | irNumberIndexMayBeNull},
			{name: "StringKey"},
			{name: "Both", wantNumber: true, wantFamily: 1},
		} {
			id := b.typ(b.c.GetDeclaredTypeOfSymbol(file.Locals[test.name]))
			typ := b.types[id-1]
			if got := typ.numberElement != 0; got != test.wantNumber {
				t.Errorf("%s numeric index present = %t, want %t", test.name, got, test.wantNumber)
			}
			if typ.numberElementArrayFamily != test.wantFamily {
				t.Errorf("%s numeric index array family = %d, want %d", test.name,
					typ.numberElementArrayFamily, test.wantFamily)
			}
			if typ.numberIndexFlags != test.wantFlags {
				t.Errorf("%s numeric index flags = %d, want %d", test.name, typ.numberIndexFlags, test.wantFlags)
			}
		}
	})
}
