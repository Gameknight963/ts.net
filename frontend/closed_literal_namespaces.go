package main

import "github.com/microsoft/typescript-go/internal/ast"

// A pristine, private namespace whose own members are only read has no
// observable namespace object. Its member values still initialize once, in
// their original order, and must keep their identities.
func (b *irBuilder) prepareClosedLiteralNamespaces(files []*ast.SourceFile, pristine map[*ast.Node]bool,
	unused map[*ast.Node][]*ast.Node) {
	type namespace struct {
		declaration *ast.Node
		members     map[*ast.Symbol]*ast.Node
		reads       map[*ast.Node]*ast.Node
		escapes     bool
	}
	candidates := map[*ast.Symbol]*namespace{}
	for declaration := range pristine {
		if _, omitted := unused[declaration]; omitted || namespaceExported(declaration) {
			continue
		}
		owner := b.moduleBinding(b.c.GetSymbolAtLocation(declaration.Name()))
		if owner == nil {
			continue
		}
		plan := &namespace{declaration: declaration, members: map[*ast.Symbol]*ast.Node{}, reads: map[*ast.Node]*ast.Node{}}
		for _, statement := range enumNamespaceBody(declaration) {
			binding := singleModuleConst(statement)
			member := b.moduleBinding(b.c.GetSymbolAtLocation(binding.Name()))
			if member == nil {
				plan.escapes = true
				break
			}
			plan.members[member] = binding
		}
		candidates[owner] = plan
	}
	if len(candidates) == 0 {
		return
	}

	var visit func(*ast.Node) bool
	visit = func(node *ast.Node) bool {
		if ast.IsTypeNode(node) && node.Kind != ast.KindExpressionWithTypeArguments {
			return false
		}
		if node.Kind == ast.KindIdentifier {
			symbol := b.c.GetSymbolAtLocation(node)
			if node.Parent != nil && node.Parent.Kind == ast.KindShorthandPropertyAssignment {
				symbol = b.c.GetShorthandAssignmentValueSymbol(node.Parent)
			}
			if plan := candidates[b.moduleBinding(symbol)]; plan != nil && node != plan.declaration.Name() {
				member := node.Parent
				if member == nil || member.Kind != ast.KindPropertyAccessExpression || member.Expression() != node ||
					chainNode(member) || !closedNamespaceMemberRead(member) {
					plan.escapes = true
				} else if binding := plan.members[b.moduleBinding(b.c.GetSymbolAtLocation(member.Name()))]; binding != nil {
					plan.reads[member] = binding
				} else {
					plan.escapes = true
				}
			}
		}
		return node.ForEachChild(visit)
	}
	for _, file := range files {
		if symbol := file.AsNode().Symbol(); symbol != nil {
			for _, export := range b.c.GetExportsOfModule(symbol) {
				if plan := candidates[b.moduleBinding(export)]; plan != nil {
					plan.escapes = true
				}
			}
		}
		visit(file.AsNode())
	}
	b.flatNamespaces = map[*ast.Node]bool{}
	b.flatNamespaceReads = map[*ast.Node]int{}
	for _, file := range files {
		for _, declaration := range file.Statements.Nodes {
			if !pristine[declaration] {
				continue
			}
			plan := candidates[b.moduleBinding(b.c.GetSymbolAtLocation(declaration.Name()))]
			if plan == nil || plan.escapes || len(plan.reads) == 0 {
				continue
			}
			b.flatNamespaces[declaration] = true
			symbols := map[*ast.Node]int{}
			for _, statement := range enumNamespaceBody(declaration) {
				binding := singleModuleConst(statement)
				name := binding.Name()
				qualified := declaration.Name().Text() + "." + name.Text()
				symbols[binding] = b.symbolFor(b.c.GetSymbolAtLocation(name), qualified)
			}
			for read, binding := range plan.reads {
				b.flatNamespaceReads[read] = symbols[binding]
			}
		}
	}
}

func closedNamespaceMemberRead(node *ast.Node) bool {
	for node.Parent != nil {
		if ast.IsWriteAccess(node) || builtinPropertyMayBeWritten(node) {
			return false
		}
		parent := node.Parent
		switch parent.Kind {
		case ast.KindCallExpression:
			return parent.Expression() != node
		case ast.KindTaggedTemplateExpression, ast.KindDeleteExpression:
			return false
		case ast.KindParenthesizedExpression, ast.KindAsExpression, ast.KindTypeAssertionExpression,
			ast.KindSatisfiesExpression, ast.KindNonNullExpression, ast.KindArrayLiteralExpression,
			ast.KindObjectLiteralExpression, ast.KindSpreadElement, ast.KindSpreadAssignment:
		case ast.KindPropertyAssignment:
			if parent.Initializer() != node {
				return true
			}
		default:
			return true
		}
		node = parent
	}
	return true
}
