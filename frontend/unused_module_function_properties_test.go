package main

import (
	"context"
	"os"
	"path/filepath"
	"testing"

	"github.com/microsoft/typescript-go/internal/ast"
)

func TestUnusedModuleFunctionProperties(t *testing.T) {
	for _, test := range []struct {
		name, library, entry string
		omitConfigure        bool
	}{
		{
			name: "unused function property",
			library: `let state = 0;
function api() { return state; }
api.configure = (next: number) => { state = next; };
api.run = () => state;
export function run() { return api.run(); }
`,
			entry:         `import { run } from "./library"; console.log(run());`,
			omitConfigure: true,
		},
		{
			name: "called function property",
			library: `function api() { return 0; }
api.configure = () => 4;
export function run() { return api.configure(); }
`,
			entry:         `import { run } from "./library"; console.log(run());`,
			omitConfigure: false,
		},
		{
			name: "unused exported property alias",
			library: `function api() { return 0; }
api.configure = () => 4;
export const configure = api.configure;
export function run() { return api(); }
`,
			entry:         `import { run } from "./library"; console.log(run());`,
			omitConfigure: true,
		},
		{
			name: "escaped function receiver",
			library: `function api() { return 0; }
api.configure = () => 4;
export function expose() { return api; }
`,
			entry:         `import { expose } from "./library"; console.log(expose()());`,
			omitConfigure: false,
		},
		{
			name: "reflected function receiver",
			library: `function api() { return 0; }
api.configure = () => 4;
export function keys() { return Object.keys(api).join(","); }
`,
			entry:         `import { keys } from "./library"; console.log(keys());`,
			omitConfigure: false,
		},
	} {
		t.Run(test.name, func(t *testing.T) {
			dir := t.TempDir()
			entry := filepath.Join(dir, "main.ts")
			library := filepath.Join(dir, "library.ts")
			if err := os.WriteFile(library, []byte(test.library), 0600); err != nil {
				t.Fatal(err)
			}
			if err := os.WriteFile(entry, []byte(test.entry), 0600); err != nil {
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
				if statement.Kind == ast.KindExpressionStatement &&
					containsIdentifier(statement, "configure") {
					omitted = true
				}
			}
			if omitted != test.omitConfigure {
				t.Fatalf("configure omitted = %v, want %v", omitted, test.omitConfigure)
			}
		})
	}
}
