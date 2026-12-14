package main

import "github.com/microsoft/typescript-go/internal/ast"

// The module reachability walk and class lowering use the same omission map.
// Constructor and field initializers always remain roots.
func (b *irBuilder) unusedClassMethods(entry *ast.SourceFile, files []*ast.SourceFile) map[*ast.Node]bool {
	if b.assignClassFields {
		return nil
	}
	type closedClass struct {
		declaration *ast.Node
		members     map[string]*ast.Node
		roots       []*ast.Node
	}
	classes := map[*ast.Symbol]*closedClass{}
	for _, file := range files {
		for _, declaration := range file.Statements.Nodes {
			if declaration.Kind != ast.KindClassDeclaration || declaration.Name() == nil ||
				ast.HasAmbientModifier(declaration) || declaration.ClassLikeData().HeritageClauses != nil ||
				!b.classMembersHaveNoEffects(declaration) {
				continue
			}
			symbol := b.moduleBinding(b.c.GetSymbolAtLocation(declaration.Name()))
			if symbol == nil || !uniqueModuleImplementation(declaration, symbol.Declarations) {
				continue
			}
			class := &closedClass{declaration: declaration, members: map[string]*ast.Node{}}
			for _, member := range declaration.Members() {
				if member.Kind == ast.KindConstructor && member.Body() != nil {
					class.roots = append(class.roots, member)
					for _, parameter := range member.Parameters() {
						if ast.GetCombinedModifierFlags(parameter)&ast.ModifierFlagsParameterPropertyModifier != 0 {
							class = nil
							break
						}
					}
					if class == nil {
						break
					}
					continue
				}
				if member.Name() == nil || member.Name().Kind != ast.KindIdentifier || ast.IsStatic(member) ||
					ast.GetCombinedModifierFlags(member)&(ast.ModifierFlagsAmbient|ast.ModifierFlagsAbstract|ast.ModifierFlagsAccessor) != 0 {
					class = nil
					break
				}
				name := member.Name().Text()
				if name == "constructor" || name == "__proto__" || class.members[name] != nil ||
					(member.Kind != ast.KindPropertyDeclaration && (member.Kind != ast.KindMethodDeclaration || member.Body() == nil)) {
					class = nil
					break
				}
				class.members[name] = member
				if member.Kind == ast.KindPropertyDeclaration && member.Initializer() != nil {
					class.roots = append(class.roots, member.Initializer())
				}
			}
			if class != nil {
				classes[symbol] = class
			}
		}
	}
	if len(classes) == 0 {
		return nil
	}
	exported := map[*ast.Symbol]bool{}
	if module := entry.AsNode().Symbol(); module != nil {
		for _, export := range b.c.GetExportsOfModule(module) {
			binding := b.moduleBinding(export)
			exported[binding] = true
			delete(classes, binding)
		}
	}
	if len(classes) == 0 {
		return nil
	}

	references := map[*ast.Symbol][]*ast.Node{}
	var index func(*ast.Node) bool
	index = func(node *ast.Node) bool {
		if ast.IsTypeNode(node) && node.Kind != ast.KindExpressionWithTypeArguments {
			return false
		}
		switch node.Kind {
		case ast.KindNamespaceImport, ast.KindNamespaceExport, ast.KindImportEqualsDeclaration:
			return true
		case ast.KindIdentifier:
			if node.Text() == "eval" && !ast.IsRightSideOfPropertyAccess(node) {
				return true
			}
			symbol := b.c.GetSymbolAtLocation(node)
			if node.Parent != nil && node.Parent.Kind == ast.KindShorthandPropertyAssignment {
				symbol = b.c.GetShorthandAssignmentValueSymbol(node.Parent)
			}
			if binding := b.moduleBinding(symbol); binding != nil {
				references[binding] = append(references[binding], node)
			}
		}
		return node.ForEachChild(index)
	}
	for _, file := range files {
		if !ast.IsExternalModule(file) || index(file.AsNode()) {
			return nil
		}
	}

	unused := map[*ast.Node]bool{}
	for symbol, class := range classes {
		live := map[*ast.Node]bool{}
		pending := class.roots
		memberUse := func(receiver *ast.Node, allowFieldStore bool) bool {
			use := receiver.Parent
			if use == nil || use.Kind != ast.KindPropertyAccessExpression || use.Expression() != receiver || chainNode(use) {
				return false
			}
			member := class.members[use.Name().Text()]
			if member == nil {
				return false
			}
			consumer := use.Parent
			if member.Kind == ast.KindPropertyDeclaration {
				return closedNamespaceMemberRead(use) ||
					allowFieldStore && consumer != nil && consumer.Kind == ast.KindBinaryExpression &&
						consumer.AsBinaryExpression().Left == use &&
						consumer.AsBinaryExpression().OperatorToken.Kind == ast.KindEqualsToken
			}
			if consumer == nil || consumer.Kind != ast.KindCallExpression ||
				consumer.Expression() != use || chainNode(consumer) {
				return false
			}
			if !live[member] {
				live[member] = true
				pending = append(pending, member)
			}
			return true
		}
		constructed := false
		closed := true
		for _, reference := range references[symbol] {
			if reference == class.declaration.Name() || reference.Parent != nil &&
				(reference.Parent.Kind == ast.KindImportSpecifier || reference.Parent.Kind == ast.KindImportClause) {
				continue
			}
			construction := reference.Parent
			if construction == nil || construction.Kind != ast.KindNewExpression || construction.Expression() != reference {
				closed = false
				break
			}
			constructed = true
			if memberUse(construction, false) {
				continue
			}
			declaration := construction.Parent
			if declaration == nil || declaration.Kind != ast.KindVariableDeclaration ||
				declaration.Initializer() != construction || declaration.Name().Kind != ast.KindIdentifier ||
				ast.GetCombinedNodeFlags(declaration)&ast.NodeFlagsConst == 0 {
				closed = false
				break
			}
			binding := b.moduleBinding(b.c.GetSymbolAtLocation(declaration.Name()))
			if binding == nil || exported[binding] || binding.ExportSymbol != nil || len(binding.Declarations) != 1 ||
				binding.Declarations[0] != declaration {
				closed = false
				break
			}
			for _, use := range references[binding] {
				// Defined fields are own data properties on the closed instance.
				if use != declaration.Name() && !memberUse(use, true) {
					closed = false
					break
				}
			}
			if !closed {
				break
			}
		}
		for i := 0; closed && i < len(pending); i++ {
			constructor := pending[i].Kind == ast.KindConstructor
			var visit func(*ast.Node) bool
			visit = func(node *ast.Node) bool {
				if ast.IsTypeNode(node) {
					return false
				}
				switch node.Kind {
				case ast.KindMetaProperty, ast.KindSuperKeyword:
					return true
				case ast.KindReturnStatement:
					if constructor && node.Expression() != nil {
						return true
					}
				case ast.KindThisKeyword:
					return !memberUse(node, true)
				}
				return node.ForEachChild(visit)
			}
			closed = !visit(pending[i])
		}
		if closed && constructed {
			for _, member := range class.members {
				if member.Kind == ast.KindMethodDeclaration && !live[member] {
					unused[member] = true
				}
			}
		}
	}
	return unused
}
