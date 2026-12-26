package main

import (
	"os"
	"path/filepath"
	"strings"

	"github.com/microsoft/typescript-go/internal/ast"
)

// A project's tsconfig can include the declarations for editor support.
// Avoid loading a second copy from the compiler installation in that case.
func withDotnetDeclarations(files []string) []string {
	for _, file := range files {
		if filepath.Base(file) == "dotnet.d.ts" {
			return files
		}
	}
	if executable, err := os.Executable(); err == nil {
		path := filepath.Join(filepath.Dir(executable), "dotnet.d.ts")
		if _, err := os.Stat(path); err == nil {
			return append(files, filepath.ToSlash(path))
		}
	}
	return files
}

const (
	dotnetInt     = 1
	dotnetDouble  = 2
	dotnetBoolean = 3
	dotnetString  = 4
	dotnetGeneric = 5
)

// TypeScript erases both aliases to number. Resolve the declaration rather
// than reserving the spelling "int" in user programs.
func (b *irBuilder) numericAnnotation(n *ast.Node) int {
	if n == nil || n.Kind != ast.KindTypeReference {
		return 0
	}
	symbol := b.c.GetSymbolAtLocation(n.AsTypeReferenceNode().TypeName)
	if symbol != nil && symbol.Flags&ast.SymbolFlagsAlias != 0 {
		symbol = b.c.GetAliasedSymbol(symbol)
	}
	if symbol == nil || len(symbol.Declarations) != 1 {
		return 0
	}
	d := symbol.Declarations[0]
	if d.Kind != ast.KindTypeAliasDeclaration || d.Parent.Kind != ast.KindModuleBlock ||
		d.Parent.Parent.Kind != ast.KindModuleDeclaration || d.Parent.Parent.Name().Text() != "dotnet" {
		return 0
	}
	switch d.Name().Text() {
	case "int":
		return dotnetInt
	case "double":
		return dotnetDouble
	}
	return 0
}

func (b *irBuilder) recordDotnetBinding(n *ast.Node, symbol int, exported bool) {
	if symbol == 0 {
		return
	}
	typ := n.Type()
	kind := b.numericAnnotation(typ)
	fn := n
	if n.Kind == ast.KindParameter {
		fn = n.Parent
		_, exported = b.dotnetExports[fn]
	}
	if exported && kind == 0 {
		if typ != nil {
			switch typ.Kind {
			case ast.KindNumberKeyword:
				kind = dotnetDouble
			case ast.KindBooleanKeyword:
				kind = dotnetBoolean
			case ast.KindStringKeyword:
				kind = dotnetString
			case ast.KindTypeReference:
				for i, p := range fn.TypeParameters() {
					if b.c.GetSymbolAtLocation(typ.AsTypeReferenceNode().TypeName) == b.c.GetSymbolAtLocation(p.Name()) {
						kind = dotnetGeneric + i
					}
				}
			}
		}
		if kind == 0 {
			panic("@dotnet requires explicit int, double, number, boolean, string or method type parameters and return type")
		}
	}
	if kind != 0 {
		b.dotnetTypes[symbol] = kind
	}
}

func (b *irBuilder) prepareDotnetExports(files []*ast.SourceFile) {
	b.dotnetExports = map[*ast.Node]string{}
	b.dotnetTypes = map[int]int{}
	b.dotnetOwners = map[int]int{}
	for _, file := range files {
		for _, n := range file.Statements.Nodes {
			if n.Flags&ast.NodeFlagsHasJSDoc == 0 {
				continue
			}
			for _, doc := range n.JSDoc(file) {
				tags := doc.AsJSDoc().Tags
				if tags == nil {
					continue
				}
				for _, tag := range tags.Nodes {
					if tag.Kind != ast.KindJSDocUnknownTag || tag.TagName().Text() != "dotnet" {
						continue
					}
					if n.Kind != ast.KindFunctionDeclaration || n.Name() == nil || n.Body() == nil ||
						!ast.HasModifier(n, ast.ModifierFlagsExport) ||
						generatorFunction(n) || ast.HasModifier(n, ast.ModifierFlagsAsync) {
						panic("@dotnet requires an exported, named synchronous function")
					}
					for _, p := range n.TypeParameters() {
						t := p.AsTypeParameterDeclaration()
						if t.Constraint != nil || t.DefaultType != nil {
							panic("@dotnet does not support generic constraints or defaults")
						}
					}
					if _, found := b.dotnetExports[n]; found {
						panic("duplicate @dotnet directive")
					}
					for _, p := range n.Parameters() {
						param := p.AsParameterDeclaration()
						if p.Name().Kind != ast.KindIdentifier || param.QuestionToken != nil || param.DotDotDotToken != nil || p.Initializer() != nil {
							panic("@dotnet requires simple, required parameters")
						}
					}
					b.dotnetExports[n] = strings.TrimSpace(file.Text()[tag.TagName().End():tag.End()])
				}
			}
		}
	}
}
