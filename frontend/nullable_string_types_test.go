package main

import (
	"testing"

	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/checker"
)

func TestNullableStringTypeKeepsItsIdentity(t *testing.T) {
	withReflectionProgram(t, `
type NullableString = string | null;
type WithUndefined = string | null | undefined;
type Unrelated = number | null;
type PlainString = string;
type General = any;
`, func(b *irBuilder, file *ast.SourceFile) {
		b.typeIDs = map[*checker.Type]int{}
		b.primitives = map[int]int{}
		for _, test := range []struct {
			name        string
			kind, flags int
		}{
			{"General", 4, 0},
			{"NullableString", 4, irNullableStringFlag},
			{"WithUndefined", 4, 0},
			{"Unrelated", 4, 0},
			{"PlainString", 1, 0},
		} {
			id := b.typ(b.c.GetDeclaredTypeOfSymbol(file.Locals[test.name]))
			got := b.types[id-1]
			if got.kind != test.kind || got.flags != test.flags {
				t.Errorf("%s: kind=%d flags=%d, want kind=%d flags=%d", test.name,
					got.kind, got.flags, test.kind, test.flags)
			}
		}
	})
}
