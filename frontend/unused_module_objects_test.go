package main

import (
	"context"
	"os"
	"path/filepath"
	"testing"

	"github.com/microsoft/typescript-go/internal/ast"
)

func TestUnusedObjectPreservesChecks(t *testing.T) {
	for _, test := range []struct {
		name, library string
		effect        ast.Kind
		callee        string
	}{
		{"later const", `
// @ts-expect-error This fixture must preserve the read before initialization.
export const dropped = { value: later };
const later = 1;
`, ast.KindIdentifier, ""},
		{"scalar assertion", `
export const dropped = { value: {} as unknown as number };
`, ast.KindAsExpression, ""},
		{"discarded closure factory", `
function announce(): number { console.log("argument"); return 1; }
function make(seed: number) {
    const cache: number[] = [];
    return () => { cache.push(seed); return cache.length; };
}
export const dropped = { value: make(announce()) };
`, ast.KindCallExpression, "announce"},
		{"default argument", `
function announce(): number { console.log("default"); return 1; }
function make(seed = announce()) { return () => seed; }
export const dropped = { value: make() };
`, ast.KindCallExpression, "make"},
		{"reassigned factory", `
function make() { return () => 1; }
// @ts-expect-error Deliberately replace the function at runtime.
make = () => { console.log("replacement"); return () => 2; };
export const dropped = { value: make() };
`, ast.KindCallExpression, "make"},
		{"effectful factory", `
function make() { console.log("factory body"); return () => 1; }
export const dropped = { value: make() };
`, ast.KindCallExpression, "make"},
	} {
		t.Run(test.name, func(t *testing.T) {
			dir := t.TempDir()
			library := filepath.Join(dir, "library.ts")
			entry := filepath.Join(dir, "main.ts")
			if err := os.WriteFile(library, []byte(test.library+"\nexport function live() { return 5; }"), 0600); err != nil {
				t.Fatal(err)
			}
			if err := os.WriteFile(entry, []byte(`import { live } from "./library"; console.log(live());`), 0600); err != nil {
				t.Fatal(err)
			}
			s, report, status := loadProject(entry, false, "")
			if status != ok {
				t.Fatalf("TypeScript check: %s", report)
			}
			c, release := s.program.GetTypeCheckerForFileExclusive(context.Background(), s.file)
			release()
			b := &irBuilder{c: c}
			files := b.moduleFiles(s)
			c, release = s.program.GetTypeCheckerForFileExclusive(context.Background(), s.file)
			defer release()
			b.c = c
			unused, _ := b.unusedModuleDeclarations(s.file, files)
			for statement, effects := range unused {
				binding := singleModuleConst(statement)
				if binding == nil || binding.Name().Text() != "dropped" {
					continue
				}
				if len(effects) != 1 || effects[0].Kind != test.effect {
					t.Fatalf("expected one %s effect, got %v", test.effect, effects)
				}
				if test.callee != "" && effects[0].Expression().Text() != test.callee {
					t.Fatalf("expected a call to %s, got %s", test.callee, effects[0].Expression().Text())
				}
				return
			}
			t.Fatal("unused object was retained")
		})
	}
}
