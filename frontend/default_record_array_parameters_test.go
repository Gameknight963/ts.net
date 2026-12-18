package main

import (
	"testing"

	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/checker"
)

func TestEmptyDefaultKeepsTypedRecordArrayParameter(t *testing.T) {
	withReflectionProgram(t, `
interface ParseError { error: number; offset: number }
function parse(errors: ParseError[] = []): void {
  errors.push({ error: 1, offset: 2 });
}
`, func(b *irBuilder, file *ast.SourceFile) {
		b.textIDs = map[string]int{}
		b.typeIDs = map[*checker.Type]int{}
		b.primitives = map[int]int{}
		b.symbolIDs = map[*ast.Symbol]int{}

		value := b.functionValue(file.Locals["parse"].ValueDeclaration)
		function := b.nodes[value-1].left
		parameter := b.nodes[b.nodes[function-1].children-1]
		if parameter.typ == 0 || b.types[parameter.typ-1].kind != 7 {
			t.Fatalf("defaulted ParseError[] parameter kind = %v, want array", parameter.typ)
		}
		element := b.types[b.types[parameter.typ-1].element-1]
		if element.kind != 6 || element.fields == 0 {
			t.Fatalf("defaulted ParseError[] element = %+v, want a typed record shape", element)
		}
	})
}
