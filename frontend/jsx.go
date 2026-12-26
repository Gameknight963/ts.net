package main

import (
	"fmt"

	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/core"
	"github.com/microsoft/typescript-go/internal/transformers"
	"github.com/microsoft/typescript-go/internal/transformers/jsxtransforms"
)

// Run before taking the exclusive checker lock. The JSX transformer calls
// the emit resolver to resolve the factory pragmas for each source file.
func (b *irBuilder) prepareJSX(files []*ast.SourceFile, options *core.CompilerOptions) {
	for _, file := range files {
		if file.AsNode().SubtreeFacts()&ast.SubtreeContainsJsx == 0 {
			continue
		}
		if options.Jsx == core.JsxEmitPreserve || options.Jsx == core.JsxEmitReactNative ||
			ast.GetJSXImplicitImportBase(options, file) != "" {
			panic(fmt.Sprintf("%s: ts.net requires classic JSX (set compilerOptions.jsx to \"react\")", file.FileName()))
		}
		if b.jsxCalls == nil {
			b.jsxCalls = make(map[*ast.Node]*ast.CallExpression)
		}
		// Our IR supports object spread regardless of the JavaScript target.
		// Avoid generating a reference to TypeScript's JS-only __assign helper.
		opts := options.Clone()
		opts.Target = core.ScriptTargetESNext
		tx := jsxtransforms.NewJSXTransformer(&transformers.TransformOptions{
			CompilerOptions: opts, EmitResolver: b.c.GetEmitResolver(),
		})
		// Save the factory call, but leave its parent holding the original
		// expression. Nested JSX and user expressions keep their checked nodes.
		visit := tx.Visitor().Visit
		tx.Visitor().Visit = func(n *ast.Node) *ast.Node {
			out := visit(n)
			if n != nil && (ast.IsJsxElement(n) || ast.IsJsxSelfClosingElement(n) || ast.IsJsxFragment(n)) {
				call := out.AsCallExpression()
				// The checker only resolves expression identifiers. The
				// opening tag is syntax, the enclosing element is an expression.
				root := jsxRoot(call.Expression)
				root.Parent, root.Loc = n, n.Loc
				if ast.IsJsxFragment(n) {
					fragment := jsxRoot(call.Arguments.Nodes[0])
					fragment.Parent, fragment.Loc = n, n.Loc
				}
				b.jsxCalls[n] = call
				return n
			}
			return out
		}
		tx.TransformSourceFile(file)
	}
}

func jsxRoot(n *ast.Node) *ast.Node {
	for ast.IsPropertyAccessExpression(n) {
		n = n.Expression()
	}
	return n
}

func (b *irBuilder) lowerJSX(n *ast.Node) int {
	call := b.jsxCalls[n]
	if call == nil {
		b.unsupported(n)
	}
	id := b.node(6, n, "(")
	callee := b.jsxValue(n, call.Expression)
	args := call.Arguments.Nodes
	if !ast.IsJsxFragment(n) && !ast.IsStringLiteral(args[0]) {
		// The transformer clones component names. Use the checked reference
		// for components, including members such as <UI.Button />.
		opening := n
		if ast.IsJsxElement(n) {
			opening = n.AsJsxElement().OpeningElement
		}
		args[0] = opening.TagName()
	}
	children := b.jsxList(n, args)
	b.nodes[id-1].left = callee
	b.nodes[id-1].children = children
	b.nodes[id-1].typ = b.typ(b.c.GetTypeAtLocation(n))
	return id
}

func (b *irBuilder) jsxList(site *ast.Node, nodes []*ast.Node) int {
	return b.lowerList(nodes, func(node *ast.Node) int { return b.jsxValue(site, node) })
}

// Only the generated parts of the call lack checker types. In particular
// the root factory identifier has a parse-tree parent for lexical lookup.
func (b *irBuilder) jsxValue(site, n *ast.Node) int {
	if ast.IsParseTreeNode(n) {
		return b.lower(n)
	}
	var id int
	switch n.Kind {
	case ast.KindStringLiteral:
		id = b.node(1, site, n.Text())
		b.nodes[id-1].typ = b.typ(b.c.GetStringType())
	case ast.KindNullKeyword:
		id = b.node(21, site, "null")
		b.nodes[id-1].typ = b.typ(b.c.GetNullType())
	case ast.KindTrueKeyword:
		id = b.node(2, site, "true")
		b.nodes[id-1].typ = b.typ(b.c.GetBooleanType())
	case ast.KindPropertyAccessExpression:
		owner := b.jsxValue(site, n.Expression())
		id = b.node(5, site, n.Name().Text())
		b.nodes[id-1].left = owner
		b.nodes[id-1].name = b.text(n.Name().Text())
		b.nodes[id-1].typ = b.typ(b.c.GetAnyType())
	case ast.KindObjectLiteralExpression:
		properties := b.jsxList(site, n.Properties())
		id = b.node(4, site, "{")
		b.nodes[id-1].children = properties
		b.nodes[id-1].typ = b.typ(b.c.GetAnyType())
	case ast.KindPropertyAssignment:
		value := b.jsxValue(site, n.Initializer())
		id = b.node(5, site, "property")
		b.nodes[id-1].name = b.text(n.Name().Text())
		b.nodes[id-1].left = value
		b.nodes[id-1].typ = b.nodes[value-1].typ
		if n.Name().Text() == "__proto__" {
			marker := b.node(20, site, "prototype setter")
			b.nodes[id-1].fourth = marker
		}
	case ast.KindSpreadAssignment, ast.KindSpreadElement:
		value := b.jsxValue(site, n.Expression())
		id = b.node(35, site, "...")
		b.nodes[id-1].left = value
	default:
		b.unsupported(site)
	}
	return id
}
