package main

import (
	"context"
	"os"
	"path/filepath"
	"testing"
)

func TestUnusedClassMethods(t *testing.T) {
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
			omitted := b.unusedClassMethods(s.file, files)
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
