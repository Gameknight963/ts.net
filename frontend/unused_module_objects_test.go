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
	}{
		{"later const", `
// @ts-expect-error This fixture must preserve the read before initialization.
export const dropped = { value: later };
const later = 1;
`, ast.KindIdentifier},
		{"scalar assertion", `
export const dropped = { value: {} as unknown as number };
`, ast.KindAsExpression},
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
				return
			}
			t.Fatal("unused object was retained")
		})
	}
}
