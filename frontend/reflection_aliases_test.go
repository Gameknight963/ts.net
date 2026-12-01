package main

import (
	"context"
	"os"
	"path/filepath"
	"testing"

	"github.com/microsoft/typescript-go/internal/ast"
)

func TestMixedReflectionAliases(t *testing.T) {
	tests := []struct {
		name, source, query string
		want                int
	}{
		{"assignment", `let alias:any=Reflect; alias=Reflect.deleteProperty; const probe=alias;`, "delete", 3},
		{"array", `const values=[Reflect,Reflect.deleteProperty];const key:number=0;const probe=values[key];`, "delete", 3},
		{"returns", `function pick(flag:boolean):any{if(flag)return Reflect;return Reflect.deleteProperty;}const probe=pick(true);`, "delete", 3},
		{"properties", `const values={a:Reflect,b:Reflect.deleteProperty};const key:keyof typeof values='a';const probe=values[key];`, "delete", 3},
		{"conditional", `function pick(flag:boolean):any{return flag?Reflect:Reflect.deleteProperty;}const probe=pick(true);`, "delete", 3},
		{"definition", `function pick(flag:boolean):any{return flag?Object:Object.defineProperty;}const probe=pick(true);`, "define", 3},
		{"mixed get function", `function pick(flag:boolean):any{return flag?Reflect:Reflect.deleteProperty;}const ns=pick(true);const probe=ns.get;`, "get", 1},
		{"mixed get argument", `function pick(flag:boolean):any{return flag?Reflect:Reflect.deleteProperty;}const ns=pick(true);const probe=Reflect.get(ns,'deleteProperty');`, "delete", 3},
		{"mixed destructuring", `function pick(flag:boolean):any{return flag?Reflect:Reflect.deleteProperty;}const ns=pick(true);const {deleteProperty}=ns;const probe=deleteProperty;`, "delete", 3},
		{"mixed definition destructuring", `function pick(flag:boolean):any{return flag?Object:Object.defineProperty;}const ns=pick(true);const {defineProperty}=ns;const probe=defineProperty;`, "define", 3},
	}
	for _, test := range tests {
		t.Run(test.name, func(t *testing.T) {
			withReflectionProgram(t, test.source, func(b *irBuilder, file *ast.SourceFile) {
				symbol := file.Locals["probe"]
				if symbol == nil {
					t.Fatal("probe binding missing")
				}
				expression := symbol.ValueDeclaration.Initializer()
				classify := b.reflectionDeletionValue
				if test.query == "define" {
					classify = b.reflectionDefinitionValue
				}
				if test.query == "get" {
					classify = b.reflectionGetFunction
				}
				if got := classify(expression, map[*ast.Node]bool{}); got != test.want {
					t.Fatalf("classification=%d, want %d", got, test.want)
				}
			})
		})
	}
}

func withReflectionProgram(t *testing.T, source string, check func(*irBuilder, *ast.SourceFile)) {
	t.Helper()
	path := filepath.Join(t.TempDir(), "input.ts")
	if err := os.WriteFile(path, []byte(source), 0600); err != nil {
		t.Fatal(err)
	}
	s, report, status := load(path)
	if status != ok {
		t.Fatalf("TypeScript check: %s", report)
	}
	c, release := s.program.GetTypeCheckerForFileExclusive(context.Background(), s.file)
	release()
	b := &irBuilder{c: c, file: s.file}
	files := b.moduleFiles(s)
	c, release = s.program.GetTypeCheckerForFileExclusive(context.Background(), s.file)
	defer release()
	b.c = c
	b.prepareReflectionSources(files)
	check(b, s.file)
}
