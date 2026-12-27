package main

import "github.com/microsoft/typescript-go/internal/ast"

func errorKind(name string) bool {
	switch name {
	case "Error", "TypeError", "RangeError", "ReferenceError", "SyntaxError", "URIError", "EvalError", "AggregateError", "SuppressedError":
		return true
	}
	return false
}

func (b *irBuilder) catchBinding(id int) {
	if id == 0 {
		return
	}
	kind := b.nodes[id-1].kind
	if kind == 13 {
		b.nodes[id-1].fourth = 0
	}
	if kind == 37 {
		b.nodes[id-1].name = b.text("let")
		b.catchBinding(b.nodes[id-1].right)
	}
	if kind == 36 {
		for child := b.nodes[id-1].children; child != 0; child = b.nodes[child-1].next {
			b.catchBinding(child)
		}
	}
}

// A guard that immediately rethrows every non-match is a CLR catch clause.
// No other statements may run before the match, including on the rejected path.
func (b *irBuilder) dotnetCatch(clause *ast.CatchClause) (int, []*ast.Node) {
	statements := clause.Block.AsBlock().Statements.Nodes
	if clause.VariableDeclaration == nil || clause.VariableDeclaration.Name().Kind != ast.KindIdentifier ||
		len(statements) == 0 || statements[0].Kind != ast.KindIfStatement {
		return 0, nil
	}
	guard := statements[0].AsIfStatement()
	condition := ast.SkipParentheses(guard.Expression)
	var rejected *ast.Node
	var accepted []*ast.Node
	if condition.Kind == ast.KindPrefixUnaryExpression && condition.AsPrefixUnaryExpression().Operator == ast.KindExclamationToken {
		if guard.ElseStatement != nil {
			return 0, nil
		}
		condition = ast.SkipParentheses(condition.AsPrefixUnaryExpression().Operand)
		rejected, accepted = guard.ThenStatement, statements[1:]
	} else if len(statements) == 1 && guard.ElseStatement != nil {
		rejected, accepted = guard.ElseStatement, []*ast.Node{guard.ThenStatement}
	} else {
		return 0, nil
	}
	if rejected.Kind == ast.KindBlock && len(rejected.AsBlock().Statements.Nodes) == 1 {
		rejected = rejected.AsBlock().Statements.Nodes[0]
	}
	if rejected.Kind != ast.KindThrowStatement || condition.Kind != ast.KindBinaryExpression {
		return 0, nil
	}
	test := condition.AsBinaryExpression()
	binding := b.symbol(clause.VariableDeclaration.Name())
	matches := func(n *ast.Node) bool {
		n = ast.SkipParentheses(n)
		return n.Kind == ast.KindIdentifier && b.symbol(n) == binding
	}
	if binding == 0 || test.OperatorToken.Kind != ast.KindInstanceOfKeyword || !matches(test.Left) || !matches(rejected.Expression()) {
		return 0, nil
	}
	target := ast.SkipParentheses(test.Right)
	symbol := b.c.GetSymbolAtLocation(target)
	if symbol != nil && symbol.Flags&ast.SymbolFlagsAlias != 0 {
		symbol = b.c.GetAliasedSymbol(symbol)
	}
	if symbol == nil || symbol.ValueDeclaration == nil || !b.directDotnetName(target, symbol.ValueDeclaration) ||
		symbol.ValueDeclaration.Kind != ast.KindClassDeclaration || len(symbol.ValueDeclaration.TypeParameters()) != 0 {
		return 0, nil
	}
	kind := b.dotnetClasses[symbol.ValueDeclaration]
	if kind == 0 {
		return 0, nil
	}
	var writes func(*ast.Node) bool
	writes = func(n *ast.Node) bool {
		return n.Kind == ast.KindIdentifier && ast.IsAssignmentTarget(n) && matches(n) || n.ForEachChild(writes)
	}
	if writes(clause.Block) {
		return 0, nil
	}
	return kind, accepted
}

func usesCatchBinding(clause *ast.CatchClause) bool {
	if clause.VariableDeclaration == nil {
		return false
	}
	name := clause.VariableDeclaration.Name()
	if name.Kind != ast.KindIdentifier {
		return true
	}
	text := name.Text()
	var usesBinding func(*ast.Node) bool
	usesBinding = func(node *ast.Node) bool {
		// Text also covers shorthand properties, nested functions, and
		// declarations sharing the name. Eval can see the binding directly.
		if node.Kind == ast.KindIdentifier && (node.Text() == text || node.Text() == "eval") {
			return true
		}
		return node.ForEachChild(usesBinding)
	}
	return usesBinding(clause.Block)
}
