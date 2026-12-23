package main

import (
	"strconv"

	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/checker"
)

// A private typed-array table can be dropped with its module initializer when
// no retained module code reads it. Keeping the proof here (rather than
// treating arbitrary calls and loops as pure) protects module side effects.
func (b *irBuilder) unusedTypedArrayAllocation(node *ast.Node) bool {
	if node == nil {
		return false
	}
	if node.Kind == ast.KindParenthesizedExpression || node.Kind == ast.KindAsExpression ||
		node.Kind == ast.KindTypeAssertionExpression || node.Kind == ast.KindNonNullExpression {
		return b.unusedTypedArrayAllocation(node.Expression())
	}
	if node.Kind != ast.KindNewExpression || !b.unusedTypedArrayConstructor(node.Expression()) {
		return false
	}
	args := node.AsNewExpression().Arguments
	if args == nil || len(args.Nodes) == 0 {
		return true
	}
	if len(args.Nodes) != 1 || args.Nodes[0].Kind == ast.KindSpreadElement {
		return false
	}
	argument := args.Nodes[0]
	if numberLiteral(argument) {
		return true
	}
	if argument.Kind != ast.KindArrayLiteralExpression {
		return false
	}
	for _, element := range argument.AsArrayLiteralExpression().Elements.Nodes {
		if element.Kind != ast.KindOmittedExpression && !numberLiteral(element) {
			return false
		}
	}
	return true
}

func (b *irBuilder) unusedTypedArrayConstructor(node *ast.Node) bool {
	if node == nil || node.Kind != ast.KindIdentifier {
		return false
	}
	if binaryBuiltinName(node.Text()) && b.isBuiltinIdentifier(node) {
		return true
	}
	symbol := b.c.GetSymbolAtLocation(node)
	if symbol == nil || symbol.ValueDeclaration == nil || symbol.ValueDeclaration.Kind != ast.KindVariableDeclaration {
		return false
	}
	declaration := symbol.ValueDeclaration
	if declaration.Initializer() == nil || declaration.Initializer().Kind != ast.KindIdentifier ||
		ast.GetCombinedNodeFlags(declaration.Parent)&ast.NodeFlagsConst == 0 ||
		!binaryBuiltinName(declaration.Initializer().Text()) || !b.isBuiltinIdentifier(declaration.Initializer()) {
		return false
	}
	return uniqueModuleImplementation(declaration, symbol.Declarations)
}

// unusedTypedArrayFillTarget recognizes a terminating top-level loop whose
// only observable writes go to one private typed-array binding. Arithmetic and
// loop locals are kept deliberately simple so calls, getters, and other global
// effects cannot hide inside the loop.
func (b *irBuilder) unusedTypedArrayFillTarget(statement *ast.Node) *ast.Symbol {
	if statement == nil || statement.Kind != ast.KindForStatement {
		return nil
	}
	loop := statement.AsForStatement()
	if loop.Initializer == nil || loop.Initializer.Kind != ast.KindVariableDeclarationList ||
		ast.GetCombinedNodeFlags(loop.Initializer)&ast.NodeFlagsConst != 0 {
		return nil
	}
	declarations := loop.Initializer.AsVariableDeclarationList().Declarations.Nodes
	if len(declarations) != 1 || declarations[0].Name().Kind != ast.KindIdentifier ||
		!numberLiteral(declarations[0].Initializer()) {
		return nil
	}
	counter := b.c.GetSymbolAtLocation(declarations[0].Name())
	if counter == nil || !b.numberTyped(declarations[0].Initializer()) {
		return nil
	}
	initial, initialOK := integerLiteral(declarations[0].Initializer())
	if !initialOK || loop.Condition == nil || loop.Condition.Kind != ast.KindBinaryExpression ||
		loop.Incrementor == nil || loop.Statement.Kind != ast.KindBlock {
		return nil
	}
	condition := loop.Condition.AsBinaryExpression()
	limit, limitOK := integerLiteral(condition.Right)
	if condition.OperatorToken.Kind != ast.KindLessThanToken || !limitOK || limit < initial || limit > 1<<31 ||
		condition.Left.Kind != ast.KindIdentifier || b.c.GetSymbolAtLocation(condition.Left) != counter ||
		!b.increments(loop.Incrementor, counter) {
		return nil
	}

	locals := map[*ast.Symbol]bool{counter: true}
	table := (*ast.Symbol)(nil)
	writes := 0
	pureNumber := func(node *ast.Node) bool { return false }
	pureNumber = func(node *ast.Node) bool {
		if node == nil || !b.numberTyped(node) {
			return false
		}
		switch node.Kind {
		case ast.KindNumericLiteral:
			return true
		case ast.KindIdentifier:
			return locals[b.c.GetSymbolAtLocation(node)]
		case ast.KindParenthesizedExpression, ast.KindAsExpression, ast.KindTypeAssertionExpression:
			return pureNumber(node.Expression())
		case ast.KindPrefixUnaryExpression:
			expression := node.AsPrefixUnaryExpression()
			return (expression.Operator == ast.KindPlusToken || expression.Operator == ast.KindMinusToken ||
				expression.Operator == ast.KindTildeToken) && pureNumber(expression.Operand)
		case ast.KindBinaryExpression:
			expression := node.AsBinaryExpression()
			return expression.OperatorToken.Kind != ast.KindCommaToken &&
				!ast.IsAssignmentOperator(expression.OperatorToken.Kind) &&
				pureNumber(expression.Left) && pureNumber(expression.Right)
		default:
			return false
		}
	}
	for _, body := range loop.Statement.AsBlock().Statements.Nodes {
		switch body.Kind {
		case ast.KindVariableStatement:
			list := body.AsVariableStatement().DeclarationList.AsVariableDeclarationList()
			for _, declaration := range list.Declarations.Nodes {
				if declaration.Name().Kind != ast.KindIdentifier || declaration.Initializer() == nil ||
					!pureNumber(declaration.Initializer()) {
					return nil
				}
				symbol := b.c.GetSymbolAtLocation(declaration.Name())
				if symbol == nil || locals[symbol] {
					return nil
				}
				locals[symbol] = true
			}
		case ast.KindExpressionStatement:
			expression := body.Expression()
			if expression.Kind != ast.KindBinaryExpression {
				return nil
			}
			assignment := expression.AsBinaryExpression()
			if assignment.OperatorToken.Kind != ast.KindEqualsToken || !pureNumber(assignment.Right) {
				return nil
			}
			switch assignment.Left.Kind {
			case ast.KindIdentifier:
				if !locals[b.c.GetSymbolAtLocation(assignment.Left)] {
					return nil
				}
			case ast.KindElementAccessExpression:
				access := assignment.Left.AsElementAccessExpression()
				if access.ArgumentExpression == nil || !pureNumber(access.ArgumentExpression) ||
					access.Expression.Kind != ast.KindIdentifier || !pureNumber(assignment.Right) {
					return nil
				}
				symbol := b.c.GetSymbolAtLocation(access.Expression)
				if symbol == nil || table != nil && table != symbol {
					return nil
				}
				table = symbol
				writes++
			default:
				return nil
			}
		default:
			return nil
		}
	}
	if table == nil || writes == 0 || table.ValueDeclaration == nil ||
		table.ValueDeclaration.Kind != ast.KindVariableDeclaration ||
		!b.unusedTypedArrayAllocation(table.ValueDeclaration.Initializer()) ||
		ast.GetCombinedNodeFlags(table.ValueDeclaration.Parent)&ast.NodeFlagsConst == 0 ||
		!uniqueModuleImplementation(table.ValueDeclaration, table.Declarations) {
		return nil
	}
	return table
}

func (b *irBuilder) numberTyped(node *ast.Node) bool {
	t := b.c.GetTypeAtLocation(node)
	return t != nil && t.Flags()&checker.TypeFlagsNumberLike != 0
}

func numberLiteral(node *ast.Node) bool {
	return node != nil && node.Kind == ast.KindNumericLiteral
}

func integerLiteral(node *ast.Node) (int, bool) {
	if !numberLiteral(node) {
		return 0, false
	}
	value, err := strconv.Atoi(node.Text())
	return value, err == nil
}

func (b *irBuilder) increments(node *ast.Node, symbol *ast.Symbol) bool {
	if node == nil {
		return false
	}
	if node.Kind == ast.KindPrefixUnaryExpression {
		expression := node.AsPrefixUnaryExpression()
		return expression.Operator == ast.KindPlusPlusToken &&
			expression.Operand.Kind == ast.KindIdentifier &&
			b.c.GetSymbolAtLocation(expression.Operand) == symbol
	}
	if node.Kind == ast.KindPostfixUnaryExpression {
		expression := node.AsPostfixUnaryExpression()
		return expression.Operator == ast.KindPlusPlusToken &&
			expression.Operand.Kind == ast.KindIdentifier &&
			b.c.GetSymbolAtLocation(expression.Operand) == symbol
	}
	return false
}
