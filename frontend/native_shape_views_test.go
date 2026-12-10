package main

import (
	"testing"

	"github.com/microsoft/typescript-go/internal/ast"
)

func TestNativeShapeViewsKeepRetainedInitializer(t *testing.T) {
	source := `interface View { getTime(): number }
function read(value: View): number { return value.getTime(); }
const discarded = { effect: read(new Date(42)) };`
	withReflectionProgram(t, source, func(b *irBuilder, file *ast.SourceFile) {
		shape := b.c.GetDeclaredTypeOfSymbol(file.Locals["View"])
		statement := file.Statements.Nodes[2]
		literal := file.Locals["discarded"].ValueDeclaration.Initializer()
		effect := literal.AsObjectLiteralExpression().Properties.Nodes[0].Initializer()

		omitted := map[*ast.Node][]*ast.Node{statement: nil}
		b.prepareNativeShapeViews([]*ast.SourceFile{file}, omitted)
		if b.nativeShapeViews[shape] {
			t.Fatal("omitted initializer affected the native shape")
		}

		omitted[statement] = []*ast.Node{effect}
		b.prepareNativeShapeViews([]*ast.SourceFile{file}, omitted)
		if !b.nativeShapeViews[shape] {
			t.Fatal("retained initializer lost the native shape")
		}
	})
}
