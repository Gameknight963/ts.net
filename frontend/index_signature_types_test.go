package main

import (
	"testing"

	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/checker"
)

func TestIndexSignatureValueTypesRemainDistinct(t *testing.T) {
	withReflectionProgram(t, `
type Numeric = Record<number, Uint8Array>;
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
		}{
			{name: "Numeric", wantNumber: true},
			{name: "StringKey"},
			{name: "Both", wantNumber: true},
		} {
			id := b.typ(b.c.GetDeclaredTypeOfSymbol(file.Locals[test.name]))
			typ := b.types[id-1]
			if got := typ.numberElement != 0; got != test.wantNumber {
				t.Errorf("%s numeric index present = %t, want %t", test.name, got, test.wantNumber)
			}
		}
	})
}
