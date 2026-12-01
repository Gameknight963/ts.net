package main

import "github.com/microsoft/typescript-go/internal/ast"

// Only declaration-file globals use the host object environment. Missing local
// storage must never be mistaken for an ambient binding.
func (b *irBuilder) ambientGlobal(n *ast.Node) bool {
	symbol := b.c.GetSymbolAtLocation(n)
	if n.Parent != nil && n.Parent.Kind == ast.KindShorthandPropertyAssignment {
		symbol = b.c.GetShorthandAssignmentValueSymbol(n.Parent)
	}
	if symbol == nil || symbol.Flags&ast.SymbolFlagsAlias != 0 ||
		symbol.Flags&(ast.SymbolFlagsVariable|ast.SymbolFlagsFunction) == 0 || len(symbol.Declarations) == 0 {
		return false
	}
	value := false
	for _, declaration := range symbol.Declarations {
		file := ast.GetSourceFileOfNode(declaration)
		if file == nil || !file.IsDeclarationFile || file.ExternalModuleIndicator != nil {
			return false
		}
		parent := declaration.Parent
		switch declaration.Kind {
		case ast.KindVariableDeclaration:
			if parent == nil || parent.Kind != ast.KindVariableDeclarationList || parent.Parent == nil || parent.Parent.Kind != ast.KindVariableStatement {
				return false
			}
			parent = parent.Parent.Parent
			value = true
		case ast.KindFunctionDeclaration:
			value = true
		case ast.KindInterfaceDeclaration, ast.KindTypeAliasDeclaration:
			// Type-only declarations may share the global value's name.
		default:
			return false
		}
		if parent == nil || parent.Kind != ast.KindSourceFile {
			return false
		}
	}
	return value
}

func ambientContext(n *ast.Node) *ast.Node {
	for n.Parent != nil {
		switch n.Parent.Kind {
		case ast.KindParenthesizedExpression, ast.KindAsExpression, ast.KindTypeAssertionExpression, ast.KindSatisfiesExpression, ast.KindNonNullExpression:
			n = n.Parent
		default:
			return n
		}
	}
	return n
}

func (b *irBuilder) ambientGlobalReference(n *ast.Node) int {
	if b.file.ExternalModuleIndicator == nil {
		b.unsupported(n) // Sloppy-script bindings need a separate contract.
	}
	context := ambientContext(n)
	if context.Parent != nil && context.Parent.Kind == ast.KindDeleteExpression {
		b.unsupported(n)
	}
	name := b.node(1, n, n.Text())
	b.nodes[name-1].typ = b.typ(b.c.GetStringType())
	reference := b.builtinCall(n, "__globalReference", name)
	key := "value"
	if context.Parent != nil && context.Parent.Kind == ast.KindTypeOfExpression {
		key = "typeofValue"
	}
	property := b.node(5, n, ".")
	b.nodes[property-1].left = reference
	b.nodes[property-1].name = b.text(key)
	b.nodes[property-1].typ = b.typ(b.c.GetTypeAtLocation(n))
	if key == "typeofValue" {
		b.nodes[property-1].typ = b.typ(b.c.GetAnyType())
	}
	if identifierWrite(context) {
		return property
	}
	// A global environment reference is not a method reference. Preserve that
	// for ordinary, optional, asserted, tagged and suspended calls alike.
	zero := b.node(0, n, "0")
	b.nodes[zero-1].typ = b.typ(b.c.GetNumberType())
	result := b.node(31, n, ",")
	b.nodes[result-1].left = zero
	b.nodes[result-1].right = property
	b.nodes[result-1].typ = b.nodes[property-1].typ
	return result
}
