package main

import (
	"context"
	"os"
	"path/filepath"
	"testing"
)

func TestUnusedModuleDeclarationsWithEval(t *testing.T) {
	for _, test := range []struct {
		name, liveBody string
		omitHidden     bool
	}{
		{"object property name", `return { eval: true };`, true},
		{"property access name", `return { "eval": true }.eval;`, true},
		{"direct call", `return eval("hidden()");`, false},
		{"computed property name", `return { [eval("hidden()")]: true };`, false},
	} {
		t.Run(test.name, func(t *testing.T) {
			dir := t.TempDir()
			entry := filepath.Join(dir, "main.ts")
			library := `function hidden() { return "key"; }
export function live() { ` + test.liveBody + ` }`
			if err := os.WriteFile(filepath.Join(dir, "library.ts"), []byte(library), 0600); err != nil {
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
			omitted := false
			for statement := range unused {
				if name := statement.Name(); name != nil && name.Text() == "hidden" {
					omitted = true
				}
			}
			if omitted != test.omitHidden {
				t.Fatalf("hidden omitted = %v, want %v", omitted, test.omitHidden)
			}
		})
	}
}
