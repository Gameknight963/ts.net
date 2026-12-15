package main

import (
	"testing"

	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/checker"
)

func TestRecordUnionViewsExposeCommonFields(t *testing.T) {
	withReflectionProgram(t, `
type Token =
  | { type: 'space'; raw: string }
  | { type: 'text'; raw: string; text: string }
  | { [key: string]: any; type: string; raw: string };
type Item = { tokens: Token[] };
function read(item: Item): string { return item.tokens[0].raw; }
`, func(b *irBuilder, file *ast.SourceFile) {
		b.textIDs = map[string]int{}
		b.typeIDs = map[*checker.Type]int{}
		b.primitives = map[int]int{}
		b.symbolIDs = map[*ast.Symbol]int{}

		tokenID := b.typ(b.c.GetDeclaredTypeOfSymbol(file.Locals["Token"]))
		token := b.types[tokenID-1]
		if token.kind != 9 {
			t.Fatalf("Token kind = %d, want record shape", token.kind)
		}
		fields := map[string]int{}
		for field := token.fields; field != 0; field = b.fields[field-1].next {
			entry := b.fields[field-1]
			for name, id := range b.textIDs {
				if id == entry.name {
					fields[name] = entry.typ
					break
				}
			}
		}
		for _, name := range []string{"type", "raw"} {
			if fields[name] == 0 {
				t.Errorf("common field %q is missing", name)
			}
		}
		if fields["text"] != 0 {
			t.Errorf("variant-only field text leaked into the union's common view")
		}

		item := b.c.GetDeclaredTypeOfSymbol(file.Locals["Item"])
		itemID := b.typ(item)
		itemType := b.types[itemID-1]
		field := itemType.fields
		if field == 0 || b.types[b.fields[field-1].typ-1].kind != 7 {
			t.Fatalf("Item.tokens is not represented as an array")
		}
		arrayElement := b.types[b.fields[field-1].typ-1].element
		if arrayElement != tokenID {
			t.Errorf("Item.tokens element type = %d, want union view %d", arrayElement, tokenID)
		}
	})
}

func TestRecordUnionViewsRejectMixedValues(t *testing.T) {
	withReflectionProgram(t, `
type Mixed = { type: 'text'; raw: string } | string;
type Nullish = { type: 'text'; raw: string } | null;
`, func(b *irBuilder, file *ast.SourceFile) {
		b.textIDs = map[string]int{}
		b.typeIDs = map[*checker.Type]int{}
		b.primitives = map[int]int{}
		b.symbolIDs = map[*ast.Symbol]int{}

		for _, name := range []string{"Mixed", "Nullish"} {
			id := b.typ(b.c.GetDeclaredTypeOfSymbol(file.Locals[name]))
			if got := b.types[id-1].kind; got != 4 {
				t.Errorf("%s kind = %d, want general value", name, got)
			}
		}
	})
}
