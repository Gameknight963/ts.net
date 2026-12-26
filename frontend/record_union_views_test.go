package main

import (
	"context"
	"os"
	"path/filepath"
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

func TestImportedRecordUnionViewExposesCommonFields(t *testing.T) {
	directory := t.TempDir()
	typesPath := filepath.Join(directory, "types.ts")
	inputPath := filepath.Join(directory, "input.ts")
	if err := os.WriteFile(typesPath, []byte(`
export interface Space { type: 'space'; raw: string }
export interface Text { type: 'text'; raw: string; text: string }
export type Token = Space | Text;
`), 0600); err != nil {
		t.Fatal(err)
	}
	if err := os.WriteFile(inputPath, []byte(`
import type { Token } from './types';
function read(token: Token): string { return token.raw; }
`), 0600); err != nil {
		t.Fatal(err)
	}
	s, report, status := load(inputPath)
	if status != ok {
		t.Fatalf("TypeScript check: %s", report)
	}
	c, release := s.program.GetTypeCheckerForFileExclusive(context.Background(), s.file)
	defer release()
	b := &irBuilder{c: c, file: s.file, textIDs: map[string]int{}, typeIDs: map[*checker.Type]int{}, primitives: map[int]int{}, symbolIDs: map[*ast.Symbol]int{}}
	id := b.typ(c.GetDeclaredTypeOfSymbol(s.file.Locals["Token"]))
	token := b.types[id-1]
	if token.kind != 9 {
		t.Fatalf("Token kind = %d, want record union", token.kind)
	}
	fields := map[string]int{}
	for field := token.fields; field != 0; field = b.fields[field-1].next {
		entry := b.fields[field-1]
		fields[b.texts[entry.name-1]] = entry.typ
	}
	for _, name := range []string{"type", "raw"} {
		if fields[name] == 0 {
			t.Errorf("common field %q is missing", name)
		}
	}
	if fields["text"] != 0 {
		t.Errorf("variant-only field text leaked into the imported union view")
	}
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
