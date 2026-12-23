package main

import (
	"testing"

	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/checker"
)

func TestNullableAndOptionalStringTypesKeepTheirIdentity(t *testing.T) {
	withReflectionProgram(t, `
type NullableString = string | null;
type OptionalString = string | undefined;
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
			{"OptionalString", 4, irOptionalStringFlag},
			{"WithUndefined", 4, 0},
			{"Unrelated", 4, 0},
			{"PlainString", 1, 0},
		} {
			typeValue := b.c.GetDeclaredTypeOfSymbol(file.Locals[test.name])
			id := b.typ(typeValue)
			got := b.types[id-1]
			if got.kind != test.kind || got.flags != test.flags {
				t.Errorf("%s (%s): kind=%d flags=%d, want kind=%d flags=%d", test.name,
					b.c.TypeToString(typeValue), got.kind, got.flags, test.kind, test.flags)
			}
		}
	})
}
