package main

import "github.com/microsoft/typescript-go/internal/ast"

// A class or its unused instance can be dropped only if evaluating it cannot
// execute user code or throw. Follow the ordered, synchronous execution prefix
// so the bases are initialized and no earlier code can change their prototypes.
func (b *irBuilder) pristineClassInitializers(files []*ast.SourceFile, entry *ast.SourceFile) map[*ast.Node]*ast.Node {
	order := map[*ast.SourceFile]int{}
	for i, file := range files {
		order[file] = i
	}
	for i, file := range files {
		for _, dependency := range b.moduleDependencies[file] {
			if position, found := order[dependency]; !found || position >= i {
				return nil
			}
		}
	}

	removable := map[*ast.Node]*ast.Node{}
	defaultConstructors := map[*ast.Symbol]bool{}
	for _, file := range files {
		if file == entry {
			break
		}
		initializedStrings := map[*ast.Symbol]bool{}
		for _, statement := range file.Statements.Nodes {
			switch statement.Kind {
			case ast.KindImportDeclaration, ast.KindExportDeclaration, ast.KindFunctionDeclaration,
				ast.KindInterfaceDeclaration, ast.KindTypeAliasDeclaration, ast.KindEmptyStatement:
				continue
			case ast.KindClassDeclaration:
				if statement.Name() == nil || ast.HasAmbientModifier(statement) || !b.classMembersHaveNoEffects(statement) {
					return removable
				}
				symbol := b.moduleBinding(b.c.GetSymbolAtLocation(statement.Name()))
				if symbol == nil || !uniqueModuleImplementation(statement, symbol.Declarations) {
					return removable
				}
				harmlessBase := true
				if heritage := statement.ClassLikeData().HeritageClauses; heritage != nil {
					for _, clause := range heritage.Nodes {
						base := clause.AsHeritageClause()
						if base.Token == ast.KindImplementsKeyword {
							continue
						}
						if base.Token != ast.KindExtendsKeyword || len(base.Types.Nodes) != 1 {
							return removable
						}
						value := base.Types.Nodes[0].Expression()
						if value.Kind != ast.KindIdentifier {
							return removable
						}
						var initialized bool
						harmlessBase, initialized = defaultConstructors[b.moduleBinding(b.c.GetSymbolAtLocation(value))]
						if !initialized {
							return removable
						}
					}
				}
				defaultConstructors[symbol] = harmlessBase && b.defaultConstructionHasNoEffects(statement, file, order)
				removable[statement] = statement
				continue
			case ast.KindVariableStatement:
				binding := singleModuleConst(statement)
				if binding == nil {
					return removable
				}
				value := binding.Initializer()
				if b.initializedString(value, initializedStrings) {
					initializedStrings[b.moduleBinding(b.c.GetSymbolAtLocation(binding.Name()))] = true
					continue
				}
				if b.moduleLiteralHasNoEffects(value) || functionExpression(value) {
					continue
				}
				// Preserve the regex initializer, which can throw. If it finishes,
				// it has not exposed a class binding or invoked user code.
				if b.pristineRegExpInitializer(value, initializedStrings) {
					continue
				}
				if value != nil && value.Kind == ast.KindNewExpression {
					construction := value.AsNewExpression()
					target := construction.Expression
					if target.Kind == ast.KindIdentifier &&
						(construction.Arguments == nil || len(construction.Arguments.Nodes) == 0) &&
						defaultConstructors[b.moduleBinding(b.c.GetSymbolAtLocation(target))] {
						removable[statement] = binding
						continue
					}
				}
			}
			return removable
		}
	}
	return removable
}

func (b *irBuilder) initializedString(value *ast.Node, initialized map[*ast.Symbol]bool) bool {
	if value == nil {
		return false
	}
	switch value.Kind {
	case ast.KindStringLiteral, ast.KindNoSubstitutionTemplateLiteral:
		return true
	case ast.KindIdentifier:
		symbol := b.c.GetSymbolAtLocation(value)
		return symbol != nil && symbol.Flags&ast.SymbolFlagsAlias == 0 && initialized[b.moduleBinding(symbol)]
	case ast.KindParenthesizedExpression:
		return b.initializedString(value.Expression(), initialized)
	case ast.KindTemplateExpression:
		for _, span := range value.AsTemplateExpression().TemplateSpans.Nodes {
			if !b.initializedString(span.AsTemplateSpan().Expression, initialized) {
				return false
			}
		}
		return true
	}
	return false
}

func (b *irBuilder) pristineRegExpInitializer(value *ast.Node, initialized map[*ast.Symbol]bool) bool {
	if value == nil {
		return false
	}
	if value.Kind == ast.KindRegularExpressionLiteral {
		return true
	}
	if value.Kind != ast.KindNewExpression {
		return false
	}
	construction := value.AsNewExpression()
	target := construction.Expression
	if target.Kind != ast.KindIdentifier || target.Text() != "RegExp" || !b.isBuiltinIdentifier(target) {
		return false
	}
	if construction.Arguments == nil {
		return true
	}
	for _, argument := range construction.Arguments.Nodes {
		if !b.initializedString(argument, initialized) {
			return false
		}
	}
	return true
}

func (b *irBuilder) defaultConstructionHasNoEffects(class *ast.Node, file *ast.SourceFile, order map[*ast.SourceFile]int) bool {
	for _, member := range class.Members() {
		if member.Kind == ast.KindConstructor {
			return false
		}
		if member.Kind != ast.KindPropertyDeclaration || ast.IsStatic(member) {
			continue
		}
		if ast.HasModifier(member, ast.ModifierFlagsAccessor) || b.assignClassFields {
			return false
		}
		value := member.Initializer()
		if value == nil || b.moduleLiteralHasNoEffects(value) || functionExpression(value) {
			continue
		}
		if value.Kind != ast.KindIdentifier {
			return false
		}
		reference := b.c.GetSymbolAtLocation(value)
		if reference == nil || reference.Flags&ast.SymbolFlagsAlias != 0 && b.c.GetTypeOnlyAliasDeclaration(reference) != nil {
			return false
		}
		symbol := b.moduleBinding(reference)
		if symbol == nil {
			return false
		}
		// A hoisted function in this module or an earlier static module is
		// already initialized when a class field reads its binding.
		function := symbol.ValueDeclaration
		if function == nil || function.Kind != ast.KindFunctionDeclaration || function.Body() == nil ||
			function.Parent == nil || function.Parent.Kind != ast.KindSourceFile || !uniqueModuleImplementation(function, symbol.Declarations) {
			return false
		}
		position, ordered := order[function.Parent.AsSourceFile()]
		if !ordered || position > order[file] {
			return false
		}
	}
	return true
}
