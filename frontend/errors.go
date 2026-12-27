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

// On a failed instanceof, every enclosing operator must skip its right
// operand. Otherwise a CLR catch would silently discard work on a mismatch.
func catchTypeTest(condition *ast.Node) (test *ast.Node, mismatch bool, compound bool) {
	condition = ast.SkipParentheses(condition)
	if condition.Kind == ast.KindPrefixUnaryExpression && condition.AsPrefixUnaryExpression().Operator == ast.KindExclamationToken {
		test, mismatch, compound = catchTypeTest(condition.AsPrefixUnaryExpression().Operand)
		return test, !mismatch, compound
	}
	if condition.Kind != ast.KindBinaryExpression {
		return nil, false, false
	}
	expr := condition.AsBinaryExpression()
	switch expr.OperatorToken.Kind {
	case ast.KindInstanceOfKeyword:
		return condition, false, false
	case ast.KindAmpersandAmpersandToken, ast.KindBarBarToken:
		test, mismatch, _ = catchTypeTest(expr.Left)
		if mismatch == (expr.OperatorToken.Kind == ast.KindBarBarToken) {
			return test, mismatch, true
		}
	}
	return nil, false, false
}

// A guard that immediately rethrows every non-match is a CLR catch clause.
// No other statements may run before the match, including on the rejected path.
func (b *irBuilder) dotnetCatch(clause *ast.CatchClause) (int, []*ast.Node, *ast.Node) {
	statements := clause.Block.AsBlock().Statements.Nodes
	if clause.VariableDeclaration == nil || clause.VariableDeclaration.Name().Kind != ast.KindIdentifier ||
		len(statements) == 0 || statements[0].Kind != ast.KindIfStatement {
		return 0, nil, nil
	}
	guard := statements[0].AsIfStatement()
	condition, mismatch, compound := catchTypeTest(guard.Expression)
	if condition == nil {
		return 0, nil, nil
	}
	rejected := guard.ElseStatement
	if mismatch {
		rejected = guard.ThenStatement
	} else if rejected == nil && len(statements) > 1 {
		rejected = statements[1]
	}
	if rejected == nil {
		return 0, nil, nil
	}
	if rejected.Kind == ast.KindBlock && len(rejected.AsBlock().Statements.Nodes) == 1 {
		rejected = rejected.AsBlock().Statements.Nodes[0]
	}
	if rejected.Kind != ast.KindThrowStatement {
		return 0, nil, nil
	}
	test := condition.AsBinaryExpression()
	binding := b.symbol(clause.VariableDeclaration.Name())
	matches := func(n *ast.Node) bool {
		n = ast.SkipParentheses(n)
		return n.Kind == ast.KindIdentifier && b.symbol(n) == binding
	}
	if binding == 0 || !matches(test.Left) || !matches(rejected.Expression()) {
		return 0, nil, nil
	}
	target := ast.SkipParentheses(test.Right)
	symbol := b.c.GetSymbolAtLocation(target)
	if symbol != nil && symbol.Flags&ast.SymbolFlagsAlias != 0 {
		symbol = b.c.GetAliasedSymbol(symbol)
	}
	if symbol == nil || symbol.ValueDeclaration == nil || !b.directDotnetName(target, symbol.ValueDeclaration) ||
		symbol.ValueDeclaration.Kind != ast.KindClassDeclaration || len(symbol.ValueDeclaration.TypeParameters()) != 0 {
		return 0, nil, nil
	}
	kind := b.dotnetClasses[symbol.ValueDeclaration]
	if kind == 0 {
		return 0, nil, nil
	}
	var writes func(*ast.Node) bool
	writes = func(n *ast.Node) bool {
		return n.Kind == ast.KindIdentifier && ast.IsAssignmentTarget(n) && matches(n) || n.ForEachChild(writes)
	}
	if writes(clause.Block) {
		return 0, nil, nil
	}
	if !compound {
		if mismatch && guard.ElseStatement == nil {
			return kind, statements[1:], nil
		}
		if !mismatch && guard.ElseStatement != nil && len(statements) == 1 {
			return kind, []*ast.Node{guard.ThenStatement}, nil
		}
	}
	// Keep the entire handler, including a throw after a matching branch
	// that can fall through. Only the type test has already been performed.
	return kind, statements, condition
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
