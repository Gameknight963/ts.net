package main

import (
	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/checker"
)

// Track ordinary assertions that do not lower to a checked scalar conversion.
func (b *irBuilder) unwrapDiscardedObject(node *ast.Node) *ast.Node {
	for node != nil {
		switch node.Kind {
		case ast.KindParenthesizedExpression:
		case ast.KindAsExpression, ast.KindTypeAssertionExpression, ast.KindSatisfiesExpression, ast.KindNonNullExpression:
			constAssertion := (node.Kind == ast.KindAsExpression || node.Kind == ast.KindTypeAssertionExpression) &&
				ast.IsConstAssertion(node)
			if !constAssertion {
				flags := b.c.GetBaseTypeOfLiteralType(b.c.GetTypeAtLocation(node)).Flags()
				if flags&(checker.TypeFlagsAny|checker.TypeFlagsUnknown|checker.TypeFlagsObject) == 0 ||
					flags&checker.TypeFlagsEnumLike != 0 {
					return node
				}
			}
		default:
			return node
		}
		node = node.Expression()
	}
	return node
}

type moduleObjectField struct {
	property   *ast.Node
	start, end int
}

func (b *irBuilder) moduleObjectEffects(file *ast.SourceFile, bindingWritten func(*ast.Symbol) bool) func(*ast.Node, *[]*ast.Node, *[]moduleObjectField) bool {
	type localConst struct {
		statement   *ast.Node
		declaration *ast.Node
	}
	constants := map[*ast.Symbol]localConst{}
	for _, statement := range file.Statements.Nodes {
		if declaration := singleModuleConst(statement); declaration != nil && declaration.Initializer() != nil &&
			!ast.HasAmbientModifier(statement) {
			symbol := b.c.GetSymbolAtLocation(declaration.Name())
			if symbol != nil && uniqueModuleImplementation(declaration, symbol.Declarations) {
				constants[symbol] = localConst{statement, declaration}
			}
		}
	}

	valueSymbol := func(node *ast.Node) *ast.Symbol {
		if node.Parent != nil && node.Parent.Kind == ast.KindShorthandPropertyAssignment {
			return b.c.GetShorthandAssignmentValueSymbol(node.Parent)
		}
		return b.c.GetSymbolAtLocation(node)
	}
	initialized := func(node *ast.Node) localConst {
		if node.Kind == ast.KindIdentifier {
			if local := constants[valueSymbol(node)]; local.statement != nil && local.statement.End() <= node.Pos() {
				return local
			}
		}
		return localConst{}
	}

	var references map[*ast.Symbol][]*ast.Node
	var exported map[*ast.Symbol]bool
	readReferences := func() {
		if references != nil {
			return
		}
		references = map[*ast.Symbol][]*ast.Node{}
		exported = map[*ast.Symbol]bool{}
		if module := file.AsNode().Symbol(); module != nil {
			for _, symbol := range b.c.GetExportsOfModule(module) {
				exported[b.moduleBinding(symbol)] = true
			}
		}
		var visit func(*ast.Node) bool
		visit = func(node *ast.Node) bool {
			if ast.IsTypeNode(node) && node.Kind != ast.KindExpressionWithTypeArguments {
				return false
			}
			if node.Kind == ast.KindIdentifier {
				symbol := valueSymbol(node)
				if local := constants[symbol]; local.declaration != nil && node != local.declaration.Name() {
					references[symbol] = append(references[symbol], node)
				}
			}
			return node.ForEachChild(visit)
		}
		visit(file.AsNode())
	}
	topLevel := func(node *ast.Node) *ast.Node {
		for node.Parent != nil && node.Parent.Kind != ast.KindSourceFile {
			node = node.Parent
		}
		return node
	}

	ownFields := map[*ast.Node]map[string]bool{}
	var spreadFields func(*ast.Node) map[string]bool
	fields := func(literal *ast.Node) map[string]bool {
		if result, seen := ownFields[literal]; seen {
			return result
		}
		ownFields[literal] = nil
		result := map[string]bool{}
		for _, property := range literal.AsObjectLiteralExpression().Properties.Nodes {
			if property.Kind == ast.KindSpreadAssignment {
				keys := spreadFields(property.Expression())
				if keys == nil {
					return nil
				}
				for name := range keys {
					result[name] = true
				}
				continue
			}
			if property.Kind != ast.KindPropertyAssignment && property.Kind != ast.KindShorthandPropertyAssignment {
				return nil
			}
			if property.Kind == ast.KindShorthandPropertyAssignment &&
				property.AsShorthandPropertyAssignment().ObjectAssignmentInitializer != nil {
				return nil
			}
			name, known := b.literalPropertyName(property.Name())
			if !known || name == "__proto__" {
				return nil
			}
			result[name] = true
		}
		ownFields[literal] = result
		return result
	}
	spreadFields = func(source *ast.Node) map[string]bool {
		local := initialized(source)
		if local.declaration == nil {
			return nil
		}
		readReferences()
		symbol := valueSymbol(source)
		if exported[symbol] {
			return nil
		}
		literal := b.unwrapDiscardedObject(local.declaration.Initializer())
		if literal.Kind != ast.KindObjectLiteralExpression {
			return nil
		}
		keys := fields(literal)
		if keys == nil {
			return nil
		}
		spreadStatement := topLevel(source)
		for _, read := range references[symbol] {
			parent := read.Parent
			if parent != nil && parent.Kind == ast.KindSpreadAssignment && parent.Expression() == read {
				continue
			}
			if parent != nil && parent.Kind == ast.KindPropertyAccessExpression && parent.Expression() == read &&
				keys[parent.Name().Text()] && closedNamespaceMemberRead(parent) {
				continue
			}
			// A later variable initializer cannot expose the object early.
			// Textually later function bodies can still run before the spread.
			statement := topLevel(read)
			if statement.Kind != ast.KindVariableStatement || statement.Pos() < spreadStatement.End() {
				return nil
			}
		}
		return keys
	}

	var effectsOf func(*ast.Node, *[]*ast.Node, *[]moduleObjectField) bool
	effectsOf = func(source *ast.Node, effects *[]*ast.Node, fields *[]moduleObjectField) bool {
		node := b.unwrapDiscardedObject(source)
		if (fields == nil || node.Kind != ast.KindObjectLiteralExpression) &&
			(b.moduleLiteralHasNoEffects(node) || functionExpression(node) || initialized(node).declaration != nil) {
			return true
		}
		switch node.Kind {
		case ast.KindCallExpression:
			call := node.AsCallExpression()
			if call.QuestionDotToken == nil && call.Expression.Kind == ast.KindIdentifier &&
				b.discardableModuleCall(file, call.Expression, bindingWritten) {
				var arguments []*ast.Node
				for _, argument := range call.Arguments.Nodes {
					if argument.Kind == ast.KindSpreadElement || !effectsOf(argument, &arguments, nil) {
						*effects = append(*effects, source)
						return true
					}
				}
				*effects = append(*effects, arguments...)
			} else {
				*effects = append(*effects, source)
			}
			return true
		case ast.KindObjectLiteralExpression:
			for _, property := range node.AsObjectLiteralExpression().Properties.Nodes {
				start := len(*effects)
				switch property.Kind {
				case ast.KindSpreadAssignment:
					if spreadFields(property.Expression()) == nil {
						return false
					}
				case ast.KindShorthandPropertyAssignment:
					if property.AsShorthandPropertyAssignment().ObjectAssignmentInitializer != nil ||
						!effectsOf(property.Name(), effects, nil) {
						return false
					}
				case ast.KindPropertyAssignment:
					name, known := b.literalPropertyName(property.Name())
					if !known || name == "__proto__" || !effectsOf(property.Initializer(), effects, nil) {
						return false
					}
				default:
					return false
				}
				if fields != nil {
					*fields = append(*fields, moduleObjectField{property, start, len(*effects)})
				}
			}
			return true
		default:
			// Class initializers can observe the name inferred from the property,
			// including when a checked assertion wraps the class expression.
			for expression := node; ; expression = expression.Expression() {
				switch expression.Kind {
				case ast.KindParenthesizedExpression, ast.KindAsExpression, ast.KindTypeAssertionExpression,
					ast.KindSatisfiesExpression, ast.KindNonNullExpression:
					continue
				case ast.KindClassExpression:
					return false
				}
				break
			}
			*effects = append(*effects, source)
			return true
		}
	}
	return effectsOf
}

// A call that only allocates a discarded value can be replaced by the
// evaluation of its arguments. The body of a returned closure never runs here.
func (b *irBuilder) discardableModuleCall(file *ast.SourceFile, callee *ast.Node, bindingWritten func(*ast.Symbol) bool) bool {
	symbol := b.c.GetSymbolAtLocation(callee)
	if symbol == nil || symbol.Flags&ast.SymbolFlagsAlias != 0 {
		return false
	}
	function := symbol.ValueDeclaration
	if function == nil || function.Kind != ast.KindFunctionDeclaration ||
		function.Parent != file.AsNode() || !uniqueModuleImplementation(function, symbol.Declarations) ||
		ast.HasAmbientModifier(function) || generatorFunction(function) ||
		ast.GetCombinedModifierFlags(function)&ast.ModifierFlagsAsync != 0 ||
		bindingWritten(symbol) {
		return false
	}
	body := function.Body()
	if body == nil || body.Kind != ast.KindBlock {
		return false
	}
	for _, parameter := range function.Parameters() {
		if parameter.Name().Kind != ast.KindIdentifier || parameter.Initializer() != nil ||
			parameter.AsParameterDeclaration().DotDotDotToken != nil {
			return false
		}
	}
	discardableValue := func(node *ast.Node) bool {
		return b.moduleLiteralHasNoEffects(node) || functionExpression(node)
	}
	statements := body.AsBlock().Statements.Nodes
	if len(statements) == 0 {
		return false
	}
	for _, statement := range statements[:len(statements)-1] {
		if declaration := singleModuleConst(statement); declaration == nil || !discardableValue(declaration.Initializer()) {
			return false
		}
	}
	result := statements[len(statements)-1]
	return result.Kind == ast.KindReturnStatement && discardableValue(result.Expression())
}
