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
		property             string
		omitProperty         bool
		preserveValueRead    bool
	}{
		{
			name: "unused function property",
			library: `let state = 0;
function api() { return state; }
api.configure = (next: number) => { state = next; };
api.run = () => state;
export function run() { return api.run(); }
`,
			entry:        `import { run } from "./library"; console.log(run());`,
			omitProperty: true,
		},
		{
			name: "called function property",
			library: `function api() { return 0; }
api.configure = () => 4;
export function run() { return api.configure(); }
`,
			entry:        `import { run } from "./library"; console.log(run());`,
			omitProperty: false,
		},
		{
			name: "unused exported property alias",
			library: `function api() { return 0; }
api.configure = () => 4;
export const configure = api.configure;
export function run() { return api(); }
`,
			entry:        `import { run } from "./library"; console.log(run());`,
			omitProperty: true,
		},
		{
			name: "escaped function receiver",
			library: `function api() { return 0; }
api.configure = () => 4;
export function expose() { return api; }
`,
			entry:        `import { expose } from "./library"; console.log(expose()());`,
			omitProperty: false,
		},
		{
			name: "reflected function receiver",
			library: `function api() { return 0; }
api.configure = () => 4;
export function keys() { return Object.keys(api).join(","); }
`,
			entry:        `import { keys } from "./library"; console.log(keys());`,
			omitProperty: false,
		},
		{
			name: "unused record property keeps its value read",
			library: `let calls = 0;
function makeDefaults() { calls++; return {}; }
function api() { return 0; }
const defaults = makeDefaults();
api.defaults = defaults;
export function run() { return api() + calls; }
`,
			entry:             `import { run } from "./library"; console.log(run());`,
			property:          "defaults",
			omitProperty:      true,
			preserveValueRead: true,
		},
		{
			name: "read record property",
			library: `function api() { return 0; }
api.defaults = { enabled: true };
export function run() { return api.defaults.enabled ? 1 : 0; }
`,
			entry:        `import { run } from "./library"; console.log(run());`,
			property:     "defaults",
			omitProperty: false,
		},
		{
			name: "object prototype setter can observe function property write",
			library: `function api() { return 0; }
(Object.prototype as any).__defineSetter__("configure", function(_value: unknown): void {});
api.configure = () => 4;
export function run() { return api(); }
`,
			entry:        `import { run } from "./library"; console.log(run());`,
			omitProperty: false,
		},
		{
			name: "object prototype writes can affect function property writes",
			library: `function api() { return 0; }
(Object.prototype as any).configure = 0;
api.configure = () => 4;
export function run() { return api(); }
`,
			entry:        `import { run } from "./library"; console.log(run());`,
			omitProperty: false,
		},
		{
			name: "object prototype read does not block function property pruning",
			library: `function api() { return 0; }
Object.prototype.toString.call(0);
api.configure = () => 4;
export function run() { return api(); }
`,
			entry:        `import { run } from "./library"; console.log(run());`,
			omitProperty: true,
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
			property := test.property
			if property == "" {
				property = "configure"
			}
			omitted := false
			preservedValue := false
			for statement, effects := range unused {
				if statement.Kind != ast.KindExpressionStatement || statement.Expression() == nil ||
					statement.Expression().Kind != ast.KindBinaryExpression {
					continue
				}
				assignment := statement.Expression().AsBinaryExpression()
				if assignment.Left.Kind != ast.KindPropertyAccessExpression || assignment.Left.Name().Text() != property {
					continue
				}
				omitted = true
				if test.preserveValueRead {
					for _, effect := range effects {
						if effect == assignment.Right {
							preservedValue = true
						}
					}
				}
			}
			if omitted != test.omitProperty {
				t.Fatalf("%s property omitted = %v, want %v", property, omitted, test.omitProperty)
			}
			if preservedValue != test.preserveValueRead {
				t.Fatalf("%s value read preserved = %v, want %v", property, preservedValue, test.preserveValueRead)
			}
		})
	}
}
