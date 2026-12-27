package main

import "github.com/microsoft/typescript-go/internal/ast"

// Module reachability and class lowering share the omission map. Constructors
// and observable field initializers remain roots for the closed-instance walk.
func (b *irBuilder) unusedClassMembers(entry *ast.SourceFile, files []*ast.SourceFile) map[*ast.Node]bool {
	if b.assignClassFields || b.moduleLoader {
		return nil
	}
	type closedClass struct {
		declaration     *ast.Node
		members         map[string]*ast.Node
		fieldCandidates map[*ast.Node]bool
		roots           []*ast.Node
	}
	classes := map[*ast.Symbol]*closedClass{}
	for _, file := range files {
		for _, declaration := range file.Statements.Nodes {
			if declaration.Kind != ast.KindClassDeclaration || declaration.Name() == nil || b.dotnetClasses[declaration] >= dotnetLocal ||
				ast.HasAmbientModifier(declaration) || !b.classDefinitionHasNoEffects(declaration) {
				continue
			}
			symbol := b.moduleBinding(b.c.GetSymbolAtLocation(declaration.Name()))
			if symbol == nil || !uniqueModuleImplementation(declaration, symbol.Declarations) {
				continue
			}
			class := &closedClass{
				declaration:     declaration,
				members:         map[string]*ast.Node{},
				fieldCandidates: map[*ast.Node]bool{},
			}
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
					if b.classValueFieldCandidate(member, files) {
						class.fieldCandidates[member] = true
					} else {
						class.roots = append(class.roots, member.Initializer())
					}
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
	dependencyExport := func(reference *ast.Node) bool {
		if ast.GetSourceFileOfNode(reference) == entry {
			return false
		}
		for parent := reference.Parent; parent != nil && parent.Kind != ast.KindSourceFile; parent = parent.Parent {
			if parent.Kind == ast.KindExportSpecifier {
				return true
			}
			if parent.Kind == ast.KindExportDeclaration {
				return false
			}
		}
		return false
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
				valid := closedNamespaceMemberRead(use) ||
					allowFieldStore && consumer != nil && consumer.Kind == ast.KindBinaryExpression &&
						consumer.AsBinaryExpression().Left == use &&
						consumer.AsBinaryExpression().OperatorToken.Kind == ast.KindEqualsToken
				if valid {
					live[member] = true
				}
				return valid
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
				(reference.Parent.Kind == ast.KindImportSpecifier || reference.Parent.Kind == ast.KindImportClause) ||
				dependencyExport(reference) {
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
			if binding == nil || exported[binding] || len(binding.Declarations) != 1 ||
				binding.Declarations[0] != declaration {
				closed = false
				break
			}
			for _, use := range references[binding] {
				// Defined fields are own data properties on the closed instance.
				if use != declaration.Name() && use.Parent != nil &&
					(use.Parent.Kind == ast.KindImportSpecifier || use.Parent.Kind == ast.KindImportClause || dependencyExport(use)) {
					continue
				}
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
				if class.fieldCandidates[member] && !live[member] {
					unused[member] = true
				}
			}
		}
	}
	// A class whose only remaining value reads are in fields just proven dead
	// is dead too. Keep class declarations with decorators or class-evaluation
	// effects; dropping their methods alone would not preserve those effects.
	deadClasses := map[*ast.Node]bool{}
	for changed := true; changed; {
		changed = false
		for symbol, class := range classes {
			declaration := class.declaration
			if deadClasses[declaration] || len(declaration.Decorators()) != 0 || !b.classMembersHaveNoEffects(declaration) {
				continue
			}
			decorated := false
			for _, member := range declaration.Members() {
				if len(member.Decorators()) != 0 {
					decorated = true
					break
				}
			}
			if decorated {
				continue
			}
			dead := true
			for _, reference := range references[symbol] {
				if reference == declaration.Name() || reference.Parent != nil &&
					(reference.Parent.Kind == ast.KindImportSpecifier || reference.Parent.Kind == ast.KindImportClause) ||
					insideClassDeclaration(reference, declaration) || insideDeadClass(reference, deadClasses) {
					continue
				}
				if field := reference.Parent; field != nil && field.Kind == ast.KindPropertyDeclaration &&
					field.Initializer() == reference && unused[field] {
					continue
				}
				dead = false
				break
			}
			if dead {
				deadClasses[declaration] = true
				unused[declaration] = true
				changed = true
			}
		}
	}
	return unused
}

func insideDeadClass(node *ast.Node, dead map[*ast.Node]bool) bool {
	for current := node; current != nil; current = current.Parent {
		if dead[current] {
			return true
		}
	}
	return false
}

func insideClassDeclaration(node, declaration *ast.Node) bool {
	for node != nil && node != declaration {
		node = node.Parent
	}
	return node == declaration
}

// A direct imported class value has no field-initializer effect once the field
// is proven unobservable. A module cycle keeps the initializer: reading the
// imported binding during construction could observe it in the temporal dead
// zone.
func (b *irBuilder) classValueFieldCandidate(member *ast.Node, files []*ast.SourceFile) bool {
	if member.Kind != ast.KindPropertyDeclaration || member.Name() == nil ||
		member.Name().Kind != ast.KindIdentifier || ast.IsStatic(member) ||
		len(member.Decorators()) != 0 || ast.HasModifier(member, ast.ModifierFlagsAccessor) {
		return false
	}
	initializer := member.Initializer()
	if initializer == nil || initializer.Kind != ast.KindIdentifier {
		return false
	}
	alias := b.c.GetSymbolAtLocation(initializer)
	if alias == nil {
		return false
	}
	target := alias
	if alias.Flags&ast.SymbolFlagsAlias != 0 {
		target = b.c.GetAliasedSymbol(alias)
	}
	if target == nil {
		return false
	}
	var classDeclaration *ast.Node
	for _, declaration := range target.Declarations {
		if declaration.Kind == ast.KindClassDeclaration {
			classDeclaration = declaration
			break
		}
	}
	if classDeclaration == nil {
		return false
	}
	ownerFile := ast.GetSourceFileOfNode(member)
	targetFile := ast.GetSourceFileOfNode(classDeclaration)
	if ownerFile == nil || targetFile == nil {
		return false
	}
	if ownerFile == targetFile {
		ownerClass := member.Parent
		return ownerClass != nil && ownerClass.Kind == ast.KindClassDeclaration &&
			classDeclaration != ownerClass && classDeclaration.End() <= ownerClass.Pos()
	}
	seen := map[*ast.SourceFile]bool{}
	var reachesOwner func(*ast.SourceFile) bool
	reachesOwner = func(file *ast.SourceFile) bool {
		if file == ownerFile {
			return true
		}
		if seen[file] {
			return false
		}
		seen[file] = true
		for _, dependency := range b.moduleDependencies[file] {
			if reachesOwner(dependency) {
				return true
			}
		}
		return false
	}
	for _, file := range files {
		if file == targetFile {
			return !reachesOwner(targetFile)
		}
	}
	return false
}
