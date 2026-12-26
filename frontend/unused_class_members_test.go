package main

import (
	"context"
	"os"
	"path/filepath"
	"testing"

	"github.com/microsoft/typescript-go/internal/ast"
)

func TestUnusedClassMembers(t *testing.T) {
	const imports = `import { Render as Renderer } from "./renderer.js";`
	const source = `
export class Render {
    value: number = 5;
    constructor() {}
    live(): number { return this.helper(); }
    helper(): number { return this.value; }
    hidden(): number { return 7; }
}
`
	tests := []struct {
		name, source, entry string
		omitHidden          bool
	}{
		{"direct", source, `console.log(new Renderer().live());`, true},
		{"local", source, `const renderer = new Renderer(); console.log(renderer.live());`, true},
		{"assign own field", source, `const renderer = new Renderer(); renderer.value = 8; console.log(renderer.live());`, true},
		{"read method in field assignment", source, `const renderer = new Renderer(); renderer.value = renderer.hidden(); console.log(renderer.live());`, false},
		{"assign computed field", source, `const renderer = new Renderer(); renderer["value"] = 8; console.log(renderer.live());`, false},
		{"read own property names", source, `const renderer = new Renderer(); Object.getOwnPropertyNames(renderer); console.log(renderer.live());`, false},
		{"spread instance", source, `const renderer = new Renderer(); const copy = { ...renderer }; console.log(renderer.live());`, false},
		{"define property", source, `const renderer = new Renderer(); Object.defineProperty(renderer, "hidden", { value: 8 }); console.log(renderer.live());`, false},
		{"reflective has", source, `const renderer = new Renderer(); Reflect.has(renderer, "hidden"); console.log(renderer.live());`, false},
		{"assign field then reflect", source, `const renderer = new Renderer(); renderer.value = 8; console.log(Reflect.get(renderer, "hidden").call(renderer));`, false},
		{"replace method", source, `const renderer = new Renderer(); renderer.hidden = () => 8; console.log(renderer.hidden());`, false},
		{"delete field then assign", source, `const renderer = new Renderer(); Reflect.deleteProperty(renderer, "value"); renderer.value = 8; console.log(renderer.live());`, false},
		{"reflective member", source, `const renderer = new Renderer(); console.log(Reflect.get(renderer, "hidden").call(renderer));`, false},
		{"escaped constructor", source, `console.log(Reflect.get(Renderer.prototype, "hidden"));`, false},
		{"exported class", source, `export { Renderer }; console.log(new Renderer().live());`, false},
		{"exported instance", source, `export const renderer = new Renderer(); console.log(renderer.live());`, false},
		{"inherited receiver", `
export class Render {
    live(): string {
        // @ts-expect-error JavaScript can access Object.prototype here.
        return super.toString();
    }
    hidden(): number { return 7; }
}
`, `console.log(new Renderer().live());`, false},
		{"constructor metaproperty", `
export class Render {
    constructor() { console.log(Reflect.get(new.target.prototype, "hidden")); }
    live(): number { return 5; }
    hidden(): number { return 7; }
}
`, `console.log(new Renderer().live());`, false},
		{"callback receiver", `
export class Render {
    callback: () => number;
    constructor(callback: () => number) { this.callback = callback; }
    live(): number { return this.callback(); }
    hidden(): number { return 7; }
}
`, `console.log(new Renderer(function(this: Renderer) { return Reflect.get(this, "hidden").call(this); }).live());`, false},
		{"nested closure method", `
export class Render {
    live(): number { const read = (): number => this.hidden(); return read(); }
    hidden(): number { return 7; }
}
`, `console.log(new Renderer().live());`, false},
	}
	for _, test := range tests {
		t.Run(test.name, func(t *testing.T) {
			dir := t.TempDir()
			library := filepath.Join(dir, "renderer.ts")
			entry := filepath.Join(dir, "main.ts")
			for path, contents := range map[string]string{library: test.source, entry: imports + test.entry} {
				if err := os.WriteFile(path, []byte(contents), 0600); err != nil {
					t.Fatal(err)
				}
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
			omitted := b.unusedClassMembers(s.file, files)
			hidden := false
			for method := range omitted {
				if label := method.Name().Text(); label != "hidden" {
					t.Errorf("live method %s was omitted", label)
				} else {
					hidden = true
				}
			}
			if hidden != test.omitHidden {
				t.Errorf("hidden omitted = %t, want %t", hidden, test.omitHidden)
			}
		})
	}
}

func TestUnusedImportedClassFields(t *testing.T) {
	tests := []struct {
		name, main, factory string
		wantOmitted         bool
		wantClassOmitted    bool
	}{
		{
			name: "earlier local class",
			main: `class Factory {}
class Owner { factory = Factory; }
const owner = new Owner();
export {};`,
			wantOmitted:      true,
			wantClassOmitted: true,
		},
		{
			name: "open script",
			main: `class Factory {}
class Owner { factory = Factory; }
const owner = new Owner();`,
		},
		{
			name: "unread field",
			main: `import { Factory } from "./factory.js";
class Owner { factory = Factory; }
const owner = new Owner();`,
			factory:          `export class Factory {}`,
			wantOmitted:      true,
			wantClassOmitted: true,
		},
		{
			name: "unused implements-only class",
			main: `import { Owner } from "./factory.js";
console.log(new Owner().value());`,
			factory: `interface Input {}
export class Factory implements Input {}
export class Owner { value(): number { return 7; } }`,
			wantClassOmitted: true,
		},
		{
			name: "implementing classes only reference each other when unused",
			main: `import { Owner } from "./factory.js";
console.log(new Owner().value());`,
			factory: `interface Input { push(): number; }
export class Factory implements Input { push(): number { return 1; } }
class UnusedDeflate implements Input {
    constructor() { Factory.call(this); }
    push(): number { return Factory.prototype.push.call(this); }
}
export class Owner { value(): number { return 7; } }`,
			wantClassOmitted: true,
		},
		{
			name: "used implements-only class",
			main: `import { Factory } from "./factory.js";
console.log(new Factory().value());`,
			factory: `interface Input {}
export class Factory implements Input { value(): number { return 7; } }`,
		},
		{
			name: "runtime base remains",
			main: `import { Factory } from "./factory.js";
console.log(new Factory().value());`,
			factory: `class Base { base = 5; }
export class Factory extends Base { value(): number { return this.base; } }`,
		},
		{
			name: "dependency exported instance",
			main: `import { owner } from "./factory.js";
console.log(owner.value());`,
			factory: `class Factory {}
class Owner { factory = Factory; value(): number { return 1; } }
export const owner = new Owner();`,
			wantOmitted:      true,
			wantClassOmitted: true,
		},
		{
			name: "entry exported instance",
			main: `import { Factory } from "./factory.js";
class Owner { factory = Factory; }
export const owner = new Owner();`,
			factory: `export class Factory {}`,
		},
		{
			name: "read field",
			main: `import { Factory } from "./factory.js";
class Owner { factory = Factory; }
const owner = new Owner();
console.log(owner.factory);`,
			factory: `export class Factory {}`,
		},
		{
			name: "reflected instance",
			main: `import { Factory } from "./factory.js";
class Owner { factory = Factory; }
const owner = new Owner();
console.log(Object.keys(owner));`,
			factory: `export class Factory {}`,
		},
		{
			name: "module cycle",
			main: `import { Factory } from "./factory.js";
export const marker = 0;
class Owner { factory = Factory; }
const owner = new Owner();
console.log(marker);`,
			factory: `import { marker } from "./main.js";
export class Factory { value = marker; }`,
		},
	}
	for _, test := range tests {
		t.Run(test.name, func(t *testing.T) {
			dir := t.TempDir()
			entry := filepath.Join(dir, "main.ts")
			factory := filepath.Join(dir, "factory.ts")
			if err := os.WriteFile(entry, []byte(test.main), 0600); err != nil {
				t.Fatal(err)
			}
			if test.factory != "" {
				if err := os.WriteFile(factory, []byte(test.factory), 0600); err != nil {
					t.Fatal(err)
				}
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
			b.unusedModuleDeclarations(s.file, files)
			fieldOmitted := false
			classOmitted := false
			for member := range b.omittedClassMembers {
				if member.Name() != nil && member.Name().Text() == "factory" {
					fieldOmitted = true
				}
				if member.Kind == ast.KindClassDeclaration && member.Name() != nil && member.Name().Text() == "Factory" {
					classOmitted = true
				}
			}
			if fieldOmitted != test.wantOmitted {
				t.Errorf("factory field omitted = %t, want %t", fieldOmitted, test.wantOmitted)
			}
			if classOmitted != test.wantClassOmitted {
				t.Errorf("Factory class omitted = %t, want %t", classOmitted, test.wantClassOmitted)
			}
		})
	}
}
