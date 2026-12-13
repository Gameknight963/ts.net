package main

import (
	"context"
	"os"
	"path/filepath"
	"testing"

	"github.com/microsoft/typescript-go/internal/ast"
)

func TestUnusedClassInitializers(t *testing.T) {
	const pureBase = "export default class Base {}"
	const pureLibrary = `
import Base from "./base.js";
class Child extends Base { parser = parse; }
export const singleton = new Child();
export function parse(): number { return 5; }
`
	const unusedEntry = `import { parse } from "./library.js"; console.log(parse());`
	const baseWithParser = pureBase + ` export function tokenize(): number { return 7; }`
	const importedParser = `
import Base, { tokenize as parse } from "./base.js";
class Child extends Base { parser = parse; }
export const singleton = new Child();
export function run(): number { return 5; }
`
	const unusedImportedEntry = `import { run } from "./library.js"; console.log(run());`
	tests := []struct {
		name, base, library, entry string
		assignmentFields, omitted  bool
	}{
		{"unused", pureBase, pureLibrary, unusedEntry, false, true},
		{"referenced", pureBase, pureLibrary, `import { singleton } from "./library.js"; console.log(singleton.parser());`, false, false},
		{"imported function", baseWithParser, importedParser, unusedImportedEntry, false, true},
		{"used imported function", baseWithParser, importedParser, `
import { tokenize } from "./base.js";
import { singleton } from "./library.js";
console.log(singleton.parser === tokenize);
`, false, false},
		{"erased import", baseWithParser, `
import Base, { type tokenize as parse } from "./base.js";
class Child extends Base {
    // @ts-expect-error An erased import cannot initialize a field.
    parser = parse;
}
export const singleton = new Child();
export function run(): number { return 5; }
`, unusedImportedEntry, false, false},
		{"dependency assignment", baseWithParser + `
// @ts-expect-error A runtime assignment can replace this function binding.
tokenize = () => 9;
`, importedParser, unusedImportedEntry, false, false},
		{"regex construction", pureBase, `
import Base from "./base.js";
const chars = "abc";
const pattern = new RegExp(` + "`[${chars}]+`" + `, "g");
class Child extends Base {}
export const singleton = new Child();
export function parse(): number { return 5; }
`, unusedEntry, false, true},
		{"regex literal", pureBase, `
import Base from "./base.js";
const pattern = /x/;
class Child extends Base {}
export const singleton = new Child();
export function parse(): number { return 5; }
`, unusedEntry, false, true},
		{"invalid regex", pureBase, `
import Base from "./base.js";
const pattern = new RegExp("[");
class Child extends Base {}
export const singleton = new Child();
export function parse(): number { return 5; }
`, unusedEntry, false, true},
		{"shadowed regex constructor", pureBase, `
import Base from "./base.js";
class RegExp { constructor(value: string) { console.log(value); } }
const pattern = new RegExp("x");
class Child extends Base {}
export const singleton = new Child();
export function parse(): number { return 5; }
`, unusedEntry, false, false},
		{"regex template coercion", pureBase, `
import Base from "./base.js";
const pattern = new RegExp(` + "`${{ toString() { console.log('coerced'); return 'a'; } }}`" + `);
class Child extends Base {}
export const singleton = new Child();
export function parse(): number { return 5; }
`, unusedEntry, false, false},
		{"base constructor", `export default class Base { constructor() { console.log("base"); } }`, pureLibrary, unusedEntry, false, false},
		{"field initializer", pureBase, `
import Base from "./base.js";
class Child extends Base { value = (console.log("field"), 1); }
export const singleton = new Child();
export function parse(): number { return 5; }
`, unusedEntry, false, false},
		{"preceding effect", pureBase, `
import Base from "./base.js";
class Child extends Base {}
class Replacement { constructor() { console.log("replacement"); } }
Object.setPrototypeOf(Child, Replacement);
export const singleton = new Child();
export function parse(): number { return 5; }
`, unusedEntry, false, false},
		{"dependency effect", `
class Parent {}
export default class Base extends Parent {}
Object.setPrototypeOf(Base, class { constructor() { console.log("replacement"); } });
`, pureLibrary, unusedEntry, false, false},
		{"assignment fields", `export default class Base { set field(value: number) { console.log(value); } }`, `
import Base from "./base.js";
class Child extends Base {
    // @ts-expect-error Assignment-mode fields can invoke an inherited setter.
    field = 1;
}
export const singleton = new Child();
export function parse(): number { return 5; }
`, unusedEntry, true, false},
		{"cycle", `
import { parse } from "./library.js";
export function callParse() { return parse(); }
export default class Base {}
`, pureLibrary, unusedEntry, false, false},
		{"forward base", pureBase, `
// @ts-expect-error Keep the class definition that reads Later in its TDZ.
class Child extends Later {}
class Later {}
export const singleton = new Child();
export function parse(): number { return 5; }
`, unusedEntry, false, false},
	}

	for _, test := range tests {
		t.Run(test.name, func(t *testing.T) {
			dir := t.TempDir()
			write := func(name, contents string) string {
				t.Helper()
				path := filepath.Join(dir, name)
				if err := os.WriteFile(path, []byte(contents), 0600); err != nil {
					t.Fatal(err)
				}
				return path
			}
			write("base.ts", test.base)
			write("library.ts", test.library)
			entry := write("main.ts", test.entry)
			project := ""
			if test.assignmentFields {
				project = write("tsconfig.json", `{"compilerOptions":{"target":"ES2022","module":"ESNext","moduleResolution":"bundler","strict":true,"useDefineForClassFields":false},"files":["main.ts"]}`)
			}
			s, report, status := loadProject(entry, false, project)
			if status != ok {
				t.Fatalf("TypeScript check: %s", report)
			}
			c, release := s.program.GetTypeCheckerForFileExclusive(context.Background(), s.file)
			release()
			b := &irBuilder{c: c, assignClassFields: !s.program.Options().GetUseDefineForClassFields()}
			files := b.moduleFiles(s)
			c, release = s.program.GetTypeCheckerForFileExclusive(context.Background(), s.file)
			defer release()
			b.c = c
			unused, _ := b.unusedModuleDeclarations(s.file, files)
			singleton := false
			for _, file := range files {
				for _, statement := range file.Statements.Nodes {
					if statement.Kind == ast.KindClassDeclaration && statement.Name().Text() == "Child" {
						if _, omitted := unused[statement]; omitted != test.omitted {
							t.Errorf("class omitted = %t, want %t", omitted, test.omitted)
						}
					}
					binding := singleModuleConst(statement)
					if binding != nil && binding.Name().Text() == "pattern" {
						if _, omitted := unused[statement]; omitted {
							t.Error("regex initializer was removed")
						}
					}
					if binding != nil && binding.Name().Text() == "singleton" {
						singleton = true
						if _, omitted := unused[statement]; omitted != test.omitted {
							t.Errorf("singleton omitted = %t, want %t", omitted, test.omitted)
						}
					}
				}
			}
			if !singleton {
				t.Fatal("singleton declaration missing")
			}
		})
	}
}
