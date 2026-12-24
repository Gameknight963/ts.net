package main

import (
	"context"
	"os"
	"path/filepath"
	"testing"

	"github.com/microsoft/typescript-go/internal/ast"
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

func TestUnusedTypedArrayTables(t *testing.T) {
	for _, test := range []struct {
		name, library string
		omitted       bool
		alias         bool
	}{
		{"dead table and fill loop", `
const u8 = Uint8Array, u16 = Uint16Array, i32 = Int32Array;
const reverse = new u16(4);
for (let i = 0; i < 4; ++i) {
    let value = ((i & 0xAAAA) >> 1) | ((i & 0x5555) << 1);
    value = ((value & 0xCCCC) >> 2) | ((value & 0x3333) << 2);
    value = ((value & 0xF0F0) >> 4) | ((value & 0x0F0F) << 4);
    reverse[i] = (((value & 0xFF00) >> 8) | ((value & 0x00FF) << 8)) >> 1;
}
export function live() { return 5; }
`, true, true},
		{"live table", `
const reverse = new Uint16Array(4);
for (let i = 0; i < 4; ++i) reverse[i] = i;
export function live() { return reverse[0]; }
`, false, false},
		{"effectful fill loop", `
const reverse = new Uint16Array(4);
for (let i = 0; i < 4; ++i) {
    console.log(i);
    reverse[i] = i;
}
export function live() { return 5; }
`, false, false},
		{"effectful allocation", `
function size() { console.log("size"); return 4; }
const reverse = new Uint16Array(size());
for (let i = 0; i < 4; ++i) reverse[i] = i;
export function live() { return 5; }
`, false, false},
		{"effectful table value", `
function value() { console.log("value"); return 4; }
const reverse = new Uint16Array(4);
for (let i = 0; i < 4; ++i) reverse[i] = -value();
export function live() { return 5; }
`, false, false},
	} {
		t.Run(test.name, func(t *testing.T) {
			dir := t.TempDir()
			entry := filepath.Join(dir, "main.ts")
			library := filepath.Join(dir, "library.ts")
			if err := os.WriteFile(library, []byte(test.library), 0600); err != nil {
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
			tableOmitted, loopOmitted, aliasOmitted := false, false, false
			for statement := range unused {
				if statement.Kind == ast.KindForStatement && containsIdentifier(statement, "reverse") {
					loopOmitted = true
				}
				if statement.Kind == ast.KindVariableStatement {
					for _, declaration := range statement.AsVariableStatement().DeclarationList.AsVariableDeclarationList().Declarations.Nodes {
						if declaration.Name().Kind == ast.KindIdentifier && declaration.Name().Text() == "reverse" {
							tableOmitted = true
						}
						if declaration.Name().Kind == ast.KindIdentifier && declaration.Name().Text() == "u16" {
							aliasOmitted = true
						}
					}
				}
			}
			if tableOmitted != test.omitted || loopOmitted != test.omitted || aliasOmitted != test.alias {
				t.Fatalf("table omitted = %v, loop omitted = %v, alias omitted = %v; want %v, %v, %v",
					tableOmitted, loopOmitted, aliasOmitted, test.omitted, test.omitted, test.alias)
			}
		})
	}
}

func TestUnusedAnnotatedModuleCalls(t *testing.T) {
	for _, test := range []struct {
		name, library string
		omitted       bool
	}{
		{"standard PURE annotation", `function makeValue() { console.log("ran"); return 1; } const hidden = /*#__PURE__*/ makeValue(); export function live() { return 5; }`, true},
		{"at PURE annotation", `function makeValue() { return 1; } const hidden = /* @__PURE__ */ makeValue(); export function live() { return 5; }`, true},
		{"mentions without annotation", `function makeValue() { return 1; } /* this call is not #__PURE__ */ const hidden = makeValue(); export function live() { return 5; }`, false},
		{"unannotated call", `function makeValue() { return 1; } const hidden = makeValue(); export function live() { return 5; }`, false},
	} {
		t.Run(test.name, func(t *testing.T) {
			dir := t.TempDir()
			entry := filepath.Join(dir, "main.ts")
			if err := os.WriteFile(filepath.Join(dir, "library.ts"), []byte(test.library), 0600); err != nil {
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
				if statement.Kind != ast.KindVariableStatement {
					continue
				}
				for _, declaration := range statement.AsVariableStatement().DeclarationList.AsVariableDeclarationList().Declarations.Nodes {
					if declaration.Name().Text() == "hidden" {
						omitted = true
					}
				}
			}
			if omitted != test.omitted {
				t.Fatalf("hidden omitted = %v, want %v", omitted, test.omitted)
			}
		})
	}
}

func containsIdentifier(node *ast.Node, name string) bool {
	if node.Kind == ast.KindIdentifier && node.Text() == name {
		return true
	}
	return node.ForEachChild(func(child *ast.Node) bool { return containsIdentifier(child, name) })
}
