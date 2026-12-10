package main

import "github.com/microsoft/typescript-go/internal/ast"

// A namespace writes exported values by assignment. Even when its binding
// is unused, an inherited setter could observe the new object. Work in
// module execution order and stop once the built-ins could have changed.
func (b *irBuilder) pristineNamespaceInitializers(files []*ast.SourceFile, entry *ast.SourceFile) map[*ast.Node]bool {
	candidates := map[*ast.Node]bool{}
	for _, file := range files {
		if file == entry {
			continue
		}
		for _, statement := range file.Statements.Nodes {
			if b.literalNamespace(statement) {
				candidates[statement] = true
			}
		}
	}
	if len(candidates) == 0 {
		return nil
	}

	safe := map[*ast.Node]bool{}
	initializedNumbers := map[*ast.Symbol]bool{}
	isNumber := func(node *ast.Node) bool {
		return node.Kind == ast.KindNumericLiteral ||
			node.Kind == ast.KindIdentifier && initializedNumbers[b.c.GetSymbolAtLocation(node)]
	}
	var harmlessExpression func(*ast.Node) bool
	harmlessExpression = func(node *ast.Node) bool {
		if node == nil {
			return false
		}
		if b.moduleLiteralHasNoEffects(node) || functionExpression(node) ||
			b.hoistedNamespaceFunction(node) != nil || isNumber(node) {
			return true
		}
		switch node.Kind {
		case ast.KindObjectLiteralExpression:
			for _, property := range node.AsObjectLiteralExpression().Properties.Nodes {
				if property.Kind != ast.KindPropertyAssignment || ast.IsComputedPropertyName(property.Name()) {
					return false
				}
				name, known := b.literalPropertyName(property.Name())
				if !known || name == "__proto__" || !harmlessExpression(property.Initializer()) {
					return false
				}
			}
			return true
		case ast.KindCallExpression:
			return b.harmlessArrayMap(node, isNumber)
		}
		return false
	}

	for _, file := range files {
		for _, statement := range file.Statements.Nodes {
			switch statement.Kind {
			case ast.KindImportDeclaration, ast.KindExportDeclaration, ast.KindFunctionDeclaration,
				ast.KindInterfaceDeclaration, ast.KindTypeAliasDeclaration, ast.KindEmptyStatement:
				continue
			case ast.KindModuleDeclaration:
				if candidates[statement] {
					safe[statement] = true
					if len(safe) == len(candidates) {
						return safe
					}
					continue
				}
			case ast.KindEnumDeclaration:
				if ast.IsEnumConst(statement) || ast.HasAmbientModifier(statement) {
					continue
				}
			case ast.KindExpressionStatement:
				if harmlessExpression(statement.Expression()) {
					continue
				}
			case ast.KindVariableStatement:
				binding := singleModuleConst(statement)
				if binding != nil && harmlessExpression(binding.Initializer()) {
					if symbol := b.c.GetSymbolAtLocation(binding.Name()); symbol != nil &&
						uniqueModuleImplementation(binding, symbol.Declarations) && isNumber(binding.Initializer()) {
						initializedNumbers[symbol] = true
					}
					continue
				}
			}
			return safe
		}
	}
	return safe
}

func (b *irBuilder) literalNamespace(statement *ast.Node) bool {
	if statement.Kind != ast.KindModuleDeclaration || statement.Name().Kind != ast.KindIdentifier ||
		ast.HasAmbientModifier(statement) || statement.Body() == nil || statement.Body().Kind != ast.KindModuleBlock {
		return false
	}
	symbol := b.c.GetSymbolAtLocation(statement.Name())
	if symbol == nil || !uniqueModuleImplementation(statement, symbol.Declarations) {
		return false
	}
	for _, member := range enumNamespaceBody(statement) {
		binding := singleModuleConst(member)
		if binding == nil || !namespaceExported(member) || binding.Name().Text() == "__proto__" ||
			!b.moduleLiteralHasNoEffects(binding.Initializer()) {
			return false
		}
	}
	return true
}

// These intrinsic calls are harmless only while the prototypes and Array
// species are pristine. The receiver is fresh and the callback cannot expose it.
func (b *irBuilder) harmlessArrayMap(call *ast.Node, isNumber func(*ast.Node) bool) bool {
	fill, callback := unaryMemberCall(call, "map")
	if fill == nil || callback.Kind != ast.KindArrowFunction || ast.HasModifier(callback, ast.ModifierFlagsAsync) {
		return false
	}
	array, value := unaryMemberCall(fill, "fill")
	if array == nil || !isNumber(value) || array.Kind != ast.KindNewExpression {
		return false
	}
	args := array.AsNewExpression().Arguments
	constructor := array.Expression()
	if args == nil || len(args.Nodes) != 1 || !isNumber(args.Nodes[0]) ||
		constructor.Kind != ast.KindIdentifier || constructor.Text() != "Array" || !b.isBuiltinIdentifier(constructor) {
		return false
	}

	parameters := callback.Parameters()
	if len(parameters) != 2 {
		return false
	}
	for _, parameter := range parameters {
		if parameter.Name().Kind != ast.KindIdentifier || parameter.Initializer() != nil ||
			parameter.AsParameterDeclaration().DotDotDotToken != nil {
			return false
		}
	}
	index := b.c.GetSymbolAtLocation(parameters[1].Name())
	if index == nil {
		return false
	}
	body := callback.Body()
	if body.Kind == ast.KindBlock {
		statements := body.AsBlock().Statements.Nodes
		if len(statements) != 1 || statements[0].Kind != ast.KindReturnStatement || statements[0].Expression() == nil {
			return false
		}
		body = statements[0].Expression()
	}

	var harmlessString func(*ast.Node) bool
	harmlessString = func(node *ast.Node) bool {
		switch node.Kind {
		case ast.KindStringLiteral, ast.KindNoSubstitutionTemplateLiteral:
			return true
		case ast.KindBinaryExpression:
			binary := node.AsBinaryExpression()
			return binary.OperatorToken.Kind == ast.KindPlusToken && harmlessString(binary.Left) && harmlessString(binary.Right)
		case ast.KindCallExpression:
			text, count := unaryMemberCall(node, "repeat")
			return text != nil && text.Kind == ast.KindStringLiteral && count.Kind == ast.KindIdentifier &&
				b.c.GetSymbolAtLocation(count) == index
		}
		return false
	}
	return harmlessString(body)
}

func unaryMemberCall(node *ast.Node, method string) (*ast.Node, *ast.Node) {
	if node.Kind != ast.KindCallExpression {
		return nil, nil
	}
	call := node.AsCallExpression()
	member := call.Expression
	if call.QuestionDotToken != nil || len(call.Arguments.Nodes) != 1 ||
		member.Kind != ast.KindPropertyAccessExpression || member.AsPropertyAccessExpression().QuestionDotToken != nil ||
		member.Name().Text() != method || call.Arguments.Nodes[0].Kind == ast.KindSpreadElement {
		return nil, nil
	}
	return member.Expression(), call.Arguments.Nodes[0]
}
