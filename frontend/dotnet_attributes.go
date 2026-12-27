package main

import (
	"encoding/json"
	"path/filepath"
	"strings"

	"github.com/microsoft/typescript-go/internal/ast"
)

func dotnetHelper(decl *ast.Node, name string) bool {
	if decl == nil || decl.Kind != ast.KindFunctionDeclaration && decl.Kind != ast.KindVariableDeclaration ||
		decl.Name() == nil || decl.Name().Kind != ast.KindIdentifier || decl.Name().Text() != name {
		return false
	}
	file := ast.GetSourceFileOfNode(decl)
	return file.IsDeclarationFile && filepath.Base(file.FileName()) == "dotnet.d.ts"
}

func (b *irBuilder) attributeSymbol(n *ast.Node) *ast.Symbol {
	symbol := b.c.GetSymbolAtLocation(n)
	if symbol != nil && symbol.Flags&ast.SymbolFlagsAlias != 0 {
		symbol = b.c.GetAliasedSymbol(symbol)
	}
	return symbol
}

// Only direct imports and namespace accesses can disappear without evaluating a receiver.
func (b *irBuilder) attributeImport(n *ast.Node) bool {
	for n.Kind == ast.KindPropertyAccessExpression {
		n = n.Expression()
	}
	return n.Kind == ast.KindIdentifier && b.dotnetBindings[b.c.GetSymbolAtLocation(n)]
}

func (b *irBuilder) attributeCall(call *ast.Node) *ast.Node {
	if call.Kind != ast.KindCallExpression || !b.attributeImport(call.Expression()) {
		return nil
	}
	if signature := b.c.GetResolvedSignature(call); signature != nil {
		return signature.Declaration()
	}
	return nil
}

func (b *irBuilder) attributeConstant(n *ast.Node) string {
	switch n.Kind {
	case ast.KindStringLiteral, ast.KindNoSubstitutionTemplateLiteral:
		text, _ := json.Marshal(n.Text())
		return string(text)
	case ast.KindTrueKeyword:
		return "true"
	case ast.KindFalseKeyword:
		return "false"
	case ast.KindNullKeyword:
		return "null"
	case ast.KindNumericLiteral:
		return n.Text()
	case ast.KindPrefixUnaryExpression:
		unary := n.AsPrefixUnaryExpression()
		if unary.Operator == ast.KindMinusToken && unary.Operand.Kind == ast.KindNumericLiteral {
			return "-" + unary.Operand.Text()
		}
	case ast.KindArrayLiteralExpression:
		return "[" + b.attributeArguments(n.AsArrayLiteralExpression().Elements.Nodes) + "]"
	case ast.KindParenthesizedExpression:
		return b.attributeConstant(n.Expression())
	}
	panic("CLR attribute arguments must be constants")
}

func (b *irBuilder) attributeArguments(args []*ast.Node) string {
	values := make([]string, len(args))
	for i, arg := range args {
		values[i] = b.attributeConstant(arg)
	}
	return strings.Join(values, ",")
}

func (b *irBuilder) attributeAnnotation(call *ast.Node) string {
	name := b.dotnetFactories[b.attributeCall(call)]
	if name == "" {
		return ""
	}
	return name + "(" + b.attributeArguments(call.AsCallExpression().Arguments.Nodes) + ")"
}

func (b *irBuilder) targetMember(n *ast.Node) string {
	if n.Kind == ast.KindPropertyAccessExpression && b.attributeImport(n.Expression()) {
		if symbol := b.attributeSymbol(n.Expression()); symbol != nil && dotnetHelper(symbol.ValueDeclaration, "target") {
			return n.Name().Text()
		}
	}
	return ""
}

func (b *irBuilder) prepareAttributes(files []*ast.SourceFile) {
	if b.dotnetImports == nil {
		return
	}
	b.dotnetGlobalAttributes = map[string][]string{}
	for _, file := range files {
		for _, n := range file.Statements.Nodes {
			if n.Kind != ast.KindExpressionStatement || !dotnetHelper(b.attributeCall(n.Expression()), "attribute") {
				continue
			}
			args := n.Expression().AsCallExpression().Arguments.Nodes
			if len(args) != 2 {
				panic("attribute requires a target and a CLR attribute")
			}
			annotation := b.attributeAnnotation(args[1])
			if annotation == "" {
				panic("attribute requires a direct CLR attribute factory call")
			}
			switch kind := b.targetMember(args[0]); kind {
			case "assembly", "module", "entryPoint":
				b.dotnetGlobalAttributes[kind] = append(b.dotnetGlobalAttributes[kind], annotation)
			default:
				panic("expected a CLR attribute target")
			}
			b.typeOnlyAssignments[n] = true
		}
	}
}
