package main

import (
	"testing"

	"github.com/microsoft/typescript-go/internal/ast"
)

func TestBuiltinArrayGuardWithTypeReferences(t *testing.T) {
	const guard = `const probe = Array.isArray([]);`
	tests := []struct {
		name, source string
		intrinsic    bool
	}{
		{"array annotation", `const items: Array<number> = [];`, true},
		{"constructor type query", `type Constructor = typeof Array;`, true},
		{"interface heritage", `interface Items extends Array<number> {}`, true},
		{"asserted alias", `const alias = Array as typeof Array; alias.isArray = (value: unknown): value is unknown[] => false;`, false},
		{"generic value", `const alias = Array<number>;`, false},
		{"class heritage", `class Items extends Array<number> {}`, false},
		{"computed key", `const value = { [String(Array)]: 1 };`, false},
	}
	for _, test := range tests {
		t.Run(test.name, func(t *testing.T) {
			withReflectionProgram(t, test.source+guard, func(b *irBuilder, file *ast.SourceFile) {
				b.prepareBuiltinMethodWrites([]*ast.SourceFile{file})
				call := file.Locals["probe"].ValueDeclaration.Initializer()
				if got := b.isBuiltinArrayTest(call); got != test.intrinsic {
					t.Errorf("Array.isArray intrinsic = %v, want %v", got, test.intrinsic)
				}
			})
		})
	}
}
