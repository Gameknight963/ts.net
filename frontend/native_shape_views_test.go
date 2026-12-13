package main

import (
	"slices"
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

func TestNativeShapeViewsUseCompatibleUnionMembers(t *testing.T) {
	const declarations = `
interface Entry { hunks: number[] }
interface TextView { length: number }
interface LabeledClock { getTime(): number; label: string }
declare function read(input: string | Entry | TextView | Date | LabeledClock): void;
`
	shapes := []string{"Entry", "TextView", "LabeledClock"}
	for _, test := range []struct {
		name    string
		body    string
		general []string
	}{
		{"string", `read("patch");`, []string{"TextView"}},
		{"reference", `const clock: Date = Object.assign(new Date(), { label: "clock" }); read(clock);`, shapes},
		{"unmatched scalar", "// @ts-expect-error\nread(42);", shapes},
	} {
		t.Run(test.name, func(t *testing.T) {
			withReflectionProgram(t, declarations+test.body, func(b *irBuilder, file *ast.SourceFile) {
				b.prepareNativeShapeViews([]*ast.SourceFile{file}, nil)
				for _, name := range shapes {
					shape := b.c.GetDeclaredTypeOfSymbol(file.Locals[name])
					if got, want := b.nativeShapeViews[shape], slices.Contains(test.general, name); got != want {
						t.Errorf("native shape for %s = %v, want %v", name, got, want)
					}
				}
			})
		})
	}
}
