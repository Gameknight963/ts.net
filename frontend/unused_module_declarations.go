package main

import (
	"slices"
	"strings"

	"github.com/microsoft/typescript-go/internal/ast"
)

func (b *irBuilder) exportedModuleDeclarations(files []*ast.SourceFile) map[*ast.Node]bool {
	exported := map[*ast.Node]bool{}
	for _, file := range files {
		module := file.AsNode().Symbol()
		if !ast.IsExternalModule(file) || module == nil || !module.IsExternalModule() {
			return nil
		}
		for _, symbol := range b.c.GetExportsOfModule(module) {
			if symbol.Flags&ast.SymbolFlagsAlias != 0 {
				symbol = b.c.GetAliasedSymbol(symbol)
				if symbol == nil || len(symbol.Declarations) == 0 {
					return nil
				}
			}
			for _, declaration := range symbol.Declarations {
				exported[declaration] = true
			}
		}
		for _, statement := range file.Statements.Nodes {
			if statement.Kind != ast.KindExportAssignment {
				continue
			}
			if statement.AsExportAssignment().IsExportEquals {
				return nil
			}
			// A default export of a value can be a snapshot with its own symbol.
			expression := ast.SkipOuterExpressions(statement.Expression(), ast.OEKAll)
			if expression.Kind == ast.KindIdentifier {
				if symbol := b.c.GetSymbolAtLocation(expression); symbol != nil {
					for _, declaration := range symbol.Declarations {
						exported[declaration] = true
					}
				}
			}
		}
	}
	return exported
}

func (b *irBuilder) moduleLocalArrows(files []*ast.SourceFile) []int {
	if b.moduleLoader {
		return nil
	}
	exported := b.exportedModuleDeclarations(files)
	if exported == nil {
		return nil
	}
	var bindings []int
	for _, file := range files {
		for _, statement := range file.Statements.Nodes {
			if statement.Kind != ast.KindVariableStatement {
				continue
			}
			declaration := b.removableModuleDeclaration(statement)
			if declaration == nil || exported[declaration] || declaration.Initializer().Kind != ast.KindArrowFunction {
				continue
			}
			symbol := b.c.GetSymbolAtLocation(declaration.Name())
			if symbol == nil || symbol.ExportSymbol != nil || !uniqueModuleImplementation(declaration, symbol.Declarations) {
				continue
			}
			if id := b.symbolIDs[symbol]; id > 0 {
				bindings = append(bindings, id)
			}
		}
	}
	slices.Sort(bindings)
	return slices.Compact(bindings)
}

// Named declarations can be private to the bundle even when imported by
// another file. Preserve the entry exports and any open module namespace.
func (b *irBuilder) bundleLocalFunctions(entry *ast.SourceFile, files []*ast.SourceFile, functions map[*ast.Node]int) []int {
	if b.moduleLoader || len(functions) == 0 {
		return nil
	}
	exported := b.exportedModuleDeclarations([]*ast.SourceFile{entry})
	if exported == nil {
		return nil
	}
	var openNamespace func(*ast.Node) bool
	openNamespace = func(node *ast.Node) bool {
		if ast.IsTypeNode(node) && node.Kind != ast.KindExpressionWithTypeArguments {
			return false
		}
		switch node.Kind {
		case ast.KindNamespaceImport, ast.KindNamespaceExport, ast.KindImportEqualsDeclaration:
			return true
		case ast.KindExportAssignment:
			if node.AsExportAssignment().IsExportEquals {
				return true
			}
		case ast.KindIdentifier:
			if node.Text() == "eval" && !ast.IsRightSideOfPropertyAccess(node) {
				return true
			}
		}
		return node.ForEachChild(openNamespace)
	}
	for _, file := range files {
		if !ast.IsExternalModule(file) || openNamespace(file.AsNode()) {
			return nil
		}
	}
	var bindings []int
	for declaration, body := range functions {
		if _, public := b.dotnetExports[declaration]; public || declaration.Name() == nil || exported[declaration] {
			continue
		}
		symbol := b.c.GetSymbolAtLocation(declaration.Name())
		if symbol != nil && uniqueModuleImplementation(declaration, symbol.Declarations) {
			bindings = append(bindings, b.nodes[body-1].symbol)
		}
	}
	slices.Sort(bindings)
	return slices.Compact(bindings)
}

// Imported ES modules keep their initialization order. An omitted binding can
// still have initializer expressions that must execute at the declaration.
func (b *irBuilder) unusedModuleDeclarations(entry *ast.SourceFile, files []*ast.SourceFile) (map[*ast.Node][]*ast.Node, map[*ast.Node]bool) {
	if b.moduleLoader {
		return nil, nil
	}
	omittedClassMembers := b.unusedClassMembers(entry, files)
	if len(files) < 2 {
		b.omittedClassMembers = omittedClassMembers
		return nil, nil
	}

	candidates := map[*ast.Node]*ast.Node{} // declaration to containing statement
	unused := map[*ast.Node][]*ast.Node{}
	objectFields := map[*ast.Node][]moduleObjectField{}
	deadTypedArrayFills := map[*ast.Symbol][]*ast.Node{}
	pureNamespaces := b.pristineNamespaceInitializers(files, entry)
	pureClasses := b.pristineClassInitializers(files, entry)
	var writes map[*ast.Symbol]bool
	bindingWritten := func(symbol *ast.Symbol) bool {
		if writes == nil {
			writes = b.moduleBindingWrites(files)
		}
		return writes[b.moduleBinding(symbol)]
	}
	for _, file := range files {
		if !ast.IsExternalModule(file) {
			return nil, nil
		}
		var objectEffects func(*ast.Node, *[]*ast.Node, *[]moduleObjectField) bool
		if file != entry {
			objectEffects = b.moduleObjectEffects(file, bindingWritten)
		}
		for _, statement := range file.Statements.Nodes {
			if statement.Kind == ast.KindExportAssignment && statement.AsExportAssignment().IsExportEquals {
				return nil, nil
			}
			if _, exported := b.dotnetExports[statement]; file == entry || exported || b.dotnetClasses[statement] >= dotnetLocal {
				continue
			}
			declaration := b.removableModuleDeclaration(statement)
			if pureNamespaces[statement] {
				declaration = statement
			}
			if declaration == nil {
				declaration = pureClasses[statement]
			}
			var effects []*ast.Node
			var fields []moduleObjectField
			if binding := singleModuleConst(statement); binding != nil {
				if init := b.unwrapDiscardedObject(binding.Initializer()); init != nil &&
					init.Kind == ast.KindObjectLiteralExpression {
					var objectInitializers []*ast.Node
					if objectEffects(init, &objectInitializers, &fields) {
						declaration, effects = binding, objectInitializers
					} else {
						fields = nil
					}
				}
			}
			if declaration == nil {
				if bindings := b.removableModuleConstBindings(statement); len(bindings) != 0 {
					valid := true
					for _, binding := range bindings {
						symbol := b.c.GetSymbolAtLocation(binding.Name())
						if symbol == nil || !uniqueModuleImplementation(binding, symbol.Declarations) {
							valid = false
							break
						}
					}
					if valid {
						for _, binding := range bindings {
							candidates[binding] = statement
						}
						unused[statement] = nil
						continue
					}
				}
				if symbol := b.unusedTypedArrayFillTarget(statement); symbol != nil {
					unused[statement] = nil
					deadTypedArrayFills[b.moduleBinding(symbol)] = append(deadTypedArrayFills[b.moduleBinding(symbol)], statement)
				}
				continue
			}
			symbol := declaration.Symbol()
			if declaration.Kind != ast.KindExportAssignment {
				symbol = b.c.GetSymbolAtLocation(declaration.Name())
			}
			if symbol == nil || !uniqueModuleImplementation(declaration, symbol.Declarations) {
				continue
			}
			candidates[declaration] = statement
			unused[statement] = effects
			if len(fields) != 0 {
				objectFields[statement] = fields
			}
		}
	}
	functionPropertyWrites := b.moduleFunctionPropertyWrites(entry, files)
	for _, writes := range functionPropertyWrites {
		for _, statement := range writes {
			unused[statement] = b.moduleFunctionPropertyWriteEffects(statement)
		}
	}
	if len(functionPropertyWrites) != 0 {
		for _, file := range files {
			if file == entry {
				continue
			}
			for _, statement := range file.Statements.Nodes {
				binding := singleModuleConst(statement)
				if binding == nil || binding.Initializer() == nil || candidates[binding] != nil {
					continue
				}
				if binding.Initializer().Kind == ast.KindIdentifier &&
					b.bundleLocalFunction(b.moduleBinding(b.c.GetSymbolAtLocation(binding.Initializer())), file) {
					symbol := b.c.GetSymbolAtLocation(binding.Name())
					if symbol != nil && uniqueModuleImplementation(binding, symbol.Declarations) {
						candidates[binding] = statement
						unused[statement] = nil
					}
					continue
				}
				key, ok := b.moduleFunctionPropertyRead(binding.Initializer())
				if !ok || len(functionPropertyWrites[key]) == 0 || !b.moduleFunctionPropertyPrecedes(functionPropertyWrites[key], statement) {
					continue
				}
				symbol := b.c.GetSymbolAtLocation(binding.Name())
				if symbol == nil || !uniqueModuleImplementation(binding, symbol.Declarations) {
					continue
				}
				candidates[binding] = statement
				unused[statement] = nil
			}
		}
	}
	if len(unused) == 0 && len(omittedClassMembers) == 0 {
		return nil, nil
	}

	var pending []*ast.Node
	seenSymbols := map[*ast.Symbol]bool{}
	seenNodes := map[*ast.Node]bool{}
	var keepSymbol func(*ast.Symbol)
	keepSymbol = func(symbol *ast.Symbol) {
		if symbol == nil || seenSymbols[symbol] {
			return
		}
		seenSymbols[symbol] = true
		for _, declaration := range symbol.Declarations {
			if statement := candidates[declaration]; statement != nil {
				if _, omitted := unused[statement]; !omitted {
					continue
				}
				delete(unused, statement)
				pending = append(pending, statement)
			}
		}
		for _, fill := range deadTypedArrayFills[b.moduleBinding(symbol)] {
			if _, omitted := unused[fill]; omitted {
				delete(unused, fill)
				pending = append(pending, fill)
			}
		}
		if symbol.Flags&ast.SymbolFlagsAlias != 0 {
			keepSymbol(b.c.GetImmediateAliasedSymbol(symbol))
		}
		if symbol.IsExternalModule() && !hasFunctionImplementation(symbol) {
			for _, export := range b.c.GetExportsOfModule(symbol) {
				keepSymbol(export)
			}
		}
	}
	keepFunctionProperty := func(key moduleFunctionProperty) {
		for _, statement := range functionPropertyWrites[key] {
			if _, omitted := unused[statement]; !omitted {
				continue
			}
			delete(unused, statement)
			pending = append(pending, statement)
		}
	}
	keepFunctionProperties := func(receiver *ast.Symbol) {
		for key := range functionPropertyWrites {
			if key.receiver == receiver {
				keepFunctionProperty(key)
			}
		}
	}
	keepSymbol(entry.AsNode().Symbol())

	for _, file := range files {
		for _, statement := range file.Statements.Nodes {
			// Module discovery already retained these dependencies. A live
			// value reference, or an entry export, roots the actual binding.
			switch statement.Kind {
			case ast.KindImportDeclaration, ast.KindExportDeclaration:
				continue
			case ast.KindFunctionDeclaration:
				// Overload signatures are erased and do not reference any value.
				if statement.Body() == nil {
					continue
				}
			}
			if effects, omitted := unused[statement]; omitted {
				pending = append(pending, effects...)
			} else {
				pending = append(pending, statement)
			}
		}
	}

	directEval := false
	projections := map[*ast.Node]moduleObjectRead{}
	directCalls := map[*ast.Node]bool{}
	receiverFree := map[*ast.Symbol]bool{}
	var visit func(*ast.Node) bool
	visit = func(node *ast.Node) bool {
		// A class base or a generic instantiation can refer to a runtime
		// value even though the checker classifies the node as a type node.
		if seenNodes[node] || omittedClassMembers[node] ||
			(ast.IsTypeNode(node) && node.Kind != ast.KindExpressionWithTypeArguments) {
			return false
		}
		seenNodes[node] = true
		// JSX references its factory and fragment implicitly, without an
		// identifier in the source tree for the ordinary walk to visit.
		if call := b.jsxCalls[node]; call != nil {
			visit(jsxRoot(call.Expression))
			if ast.IsJsxFragment(node) {
				visit(jsxRoot(call.Arguments.Nodes[0]))
			}
		}
		if node.Kind == ast.KindPropertyAccessExpression && node.Parent != nil {
			if key, ok := b.moduleFunctionPropertyRead(node); ok {
				if !b.isFunctionPropertyWrite(node) {
					keepFunctionProperty(key)
				}
			}
			if read, ok := b.projectModuleObjectRead(node, candidates, unused, objectFields); ok {
				projections[node] = read
				pending = append(pending, read.property.Initializer())
				return false
			}
			if node.Parent.Kind == ast.KindVariableDeclaration && node.Parent.Initializer() == node {
				if member := b.hoistedNamespaceFunction(node); member != nil {
					// Reading a single hoisted export does not expose the namespace.
					keepSymbol(member)
					return false
				}
			}
			if node.Parent.Kind == ast.KindCallExpression {
				call := node.Parent.AsCallExpression()
				if call.Expression == node && call.QuestionDotToken == nil {
					if member := b.hoistedNamespaceFunction(node); member != nil {
						target := b.moduleBinding(member)
						safe, checked := receiverFree[target]
						if !checked {
							safe = !bindingWritten(target) && receiverFreeFunction(target.ValueDeclaration)
							receiverFree[target] = safe
						}
						if safe {
							keepSymbol(member)
							directCalls[node] = true
							return false
						}
						if bindingWritten(target) {
							// A replacement can observe the namespace receiver
							// even if the original declaration ignores it.
							directCalls[node] = false
						}
					}
				}
			}
		}
		if node.Kind == ast.KindElementAccessExpression && node.Parent != nil {
			if key, ok := b.moduleFunctionPropertyRead(node); ok {
				if !b.isFunctionPropertyWrite(node) {
					keepFunctionProperty(key)
				}
			}
		}
		if node.Kind == ast.KindIdentifier {
			if receiver := b.moduleBinding(b.c.GetSymbolAtLocation(node)); receiver != nil &&
				b.hasFunctionProperties(receiver, functionPropertyWrites) && !b.closedFunctionReceiverUse(node) {
				keepFunctionProperties(receiver)
			}
			// Direct eval can refer to lexical bindings without AST references.
			parent := node.Parent
			propertyName := parent != nil &&
				((parent.Kind == ast.KindPropertyAssignment && parent.Name() == node) || ast.IsRightSideOfPropertyAccess(node))
			if node.Text() == "eval" && !propertyName {
				directEval = true
				return true
			}
			if parent != nil && parent.Kind == ast.KindShorthandPropertyAssignment {
				keepSymbol(b.c.GetShorthandAssignmentValueSymbol(parent))
			} else {
				keepSymbol(b.c.GetSymbolAtLocation(node))
			}
		}
		return node.ForEachChild(visit)
	}
	for i := 0; i < len(pending); i++ {
		visit(pending[i])
		if directEval {
			return nil, nil
		}
	}
	b.directNamespaceCalls = directCalls
	b.omittedClassMembers = omittedClassMembers
	b.prepareModuleObjectReads(files, unused, objectFields, projections)
	return unused, pureNamespaces
}

func (b *irBuilder) removableModuleConstBindings(statement *ast.Node) []*ast.Node {
	if statement == nil || statement.Kind != ast.KindVariableStatement ||
		ast.GetCombinedNodeFlags(statement.AsVariableStatement().DeclarationList)&ast.NodeFlagsConst == 0 {
		return nil
	}
	declarations := statement.AsVariableStatement().DeclarationList.AsVariableDeclarationList().Declarations.Nodes
	if len(declarations) == 0 {
		return nil
	}
	for _, declaration := range declarations {
		initializer := declaration.Initializer()
		if initializer == nil || !(b.unusedTypedArrayAllocation(initializer) ||
			b.unusedTypedArrayConstructorAlias(initializer) || b.unusedAnnotatedModuleCall(initializer)) {
			return nil
		}
	}
	return declarations
}

func (b *irBuilder) unusedTypedArrayConstructorAlias(node *ast.Node) bool {
	if node == nil || node.Kind != ast.KindIdentifier || !binaryBuiltinName(node.Text()) {
		return false
	}
	return b.isBuiltinIdentifier(node)
}

func (b *irBuilder) moduleBinding(symbol *ast.Symbol) *ast.Symbol {
	if symbol != nil && symbol.Flags&ast.SymbolFlagsAlias != 0 {
		symbol = b.c.GetAliasedSymbol(symbol)
	}
	if symbol != nil && symbol.ExportSymbol != nil {
		symbol = symbol.ExportSymbol
	}
	return symbol
}

func (b *irBuilder) moduleBindingWrites(files []*ast.SourceFile) map[*ast.Symbol]bool {
	writes := map[*ast.Symbol]bool{}
	var mark func(*ast.Node) bool
	mark = func(node *ast.Node) bool {
		if node.Kind == ast.KindIdentifier {
			symbol := b.c.GetSymbolAtLocation(node)
			if node.Parent.Kind == ast.KindShorthandPropertyAssignment {
				symbol = b.c.GetShorthandAssignmentValueSymbol(node.Parent)
			}
			writes[b.moduleBinding(symbol)] = true
		}
		return node.ForEachChild(mark)
	}
	var visit func(*ast.Node) bool
	visit = func(node *ast.Node) bool {
		switch node.Kind {
		case ast.KindBinaryExpression:
			expression := node.AsBinaryExpression()
			if ast.IsAssignmentOperator(expression.OperatorToken.Kind) {
				mark(expression.Left)
			}
		case ast.KindForInStatement, ast.KindForOfStatement:
			mark(node.Initializer())
		case ast.KindIdentifier:
			if ast.IsWriteAccess(node) {
				mark(node)
			}
		}
		return node.ForEachChild(visit)
	}
	for _, file := range files {
		visit(file.AsNode())
	}
	return writes
}

func receiverFreeFunction(function *ast.Node) bool {
	if function == nil || function.Kind != ast.KindFunctionDeclaration || function.Body() == nil ||
		generatorFunction(function) || ast.GetCombinedModifierFlags(function)&ast.ModifierFlagsAsync != 0 {
		return false
	}
	var usesReceiver func(*ast.Node) bool
	usesReceiver = func(node *ast.Node) bool {
		switch node.Kind {
		case ast.KindThisKeyword, ast.KindSuperKeyword, ast.KindMetaProperty:
			return true
		case ast.KindIdentifier:
			if node.Text() == "arguments" || node.Text() == "eval" {
				return true
			}
		}
		return node.ForEachChild(usesReceiver)
	}
	return !function.ForEachChild(usesReceiver)
}

func singleModuleConst(statement *ast.Node) *ast.Node {
	if statement.Kind != ast.KindVariableStatement {
		return nil
	}
	list := statement.AsVariableStatement().DeclarationList
	declarations := list.AsVariableDeclarationList().Declarations.Nodes
	if list.Flags&ast.NodeFlagsConst == 0 || len(declarations) != 1 || declarations[0].Name().Kind != ast.KindIdentifier {
		return nil
	}
	return declarations[0]
}

func uniqueModuleImplementation(implementation *ast.Node, declarations []*ast.Node) bool {
	found := false
	for _, declaration := range declarations {
		if declaration == implementation {
			found = true
			continue
		}
		if implementation.Kind != ast.KindFunctionDeclaration || declaration.Kind != ast.KindFunctionDeclaration ||
			declaration.Parent != implementation.Parent || declaration.Body() != nil {
			return false
		}
	}
	return found
}

func (b *irBuilder) removableModuleDeclaration(statement *ast.Node) *ast.Node {
	switch statement.Kind {
	case ast.KindFunctionDeclaration:
		if statement.Name() != nil && statement.Body() != nil {
			return statement
		}
	case ast.KindClassDeclaration:
		if statement.Name() != nil && b.classDefinitionHasNoEffects(statement) {
			return statement
		}
	case ast.KindExportAssignment:
		if !statement.AsExportAssignment().IsExportEquals && functionExpression(statement.Expression()) {
			return statement
		}
	case ast.KindVariableStatement:
		if declaration := singleModuleConst(statement); declaration != nil {
			value := declaration.Initializer()
			if functionExpression(value) || b.moduleLiteralHasNoEffects(value) ||
				b.unusedTypedArrayAllocation(value) || b.hoistedNamespaceFunction(value) != nil ||
				b.unusedAnnotatedModuleCall(value) {
				return declaration
			}
		}
	}
	return nil
}

// unusedAnnotatedModuleCall honors the standard PURE annotation when module
// reachability proves that the call result is unused. The annotation is an
// explicit author assertion that removing the call cannot affect the program.
func (b *irBuilder) unusedAnnotatedModuleCall(node *ast.Node) bool {
	if node == nil || node.Kind != ast.KindCallExpression {
		return false
	}
	file := ast.GetSourceFileOfNode(node)
	if file == nil {
		return false
	}
	text := file.Text()
	position := node.Pos()
	for position < len(text) {
		for position < len(text) && (text[position] == ' ' || text[position] == '\t' ||
			text[position] == '\r' || text[position] == '\n') {
			position++
		}
		if position+1 >= len(text) || text[position:position+2] != "/*" {
			return false
		}
		end := strings.Index(text[position+2:], "*/")
		if end < 0 {
			return false
		}
		end += position + 4
		comment := strings.TrimSpace(text[position+2 : end-2])
		if comment == "#__PURE__" || comment == "@__PURE__" {
			return true
		}
		position = end
	}
	return false
}

// A real ES module namespace can read a top-level function during a cycle:
// the function binding is initialized before the module bodies execute.
func (b *irBuilder) hoistedNamespaceFunction(node *ast.Node) *ast.Symbol {
	if node == nil || node.Kind != ast.KindPropertyAccessExpression ||
		node.AsPropertyAccessExpression().QuestionDotToken != nil || node.Expression().Kind != ast.KindIdentifier {
		return nil
	}
	receiver := b.c.GetSymbolAtLocation(node.Expression())
	if receiver == nil || receiver.Flags&ast.SymbolFlagsAlias == 0 || len(receiver.Declarations) != 1 ||
		receiver.Declarations[0].Kind != ast.KindNamespaceImport {
		return nil
	}
	module := b.c.GetAliasedSymbol(receiver)
	if module == nil || !module.IsExternalModule() {
		return nil
	}
	member := b.c.GetSymbolAtLocation(node.Name())
	if member == nil {
		return nil
	}
	target := member
	if target.Flags&ast.SymbolFlagsAlias != 0 {
		target = b.c.GetAliasedSymbol(target)
	}
	if target == nil || target.Flags&ast.SymbolFlagsFunction == 0 {
		return nil
	}
	for _, declaration := range target.Declarations {
		if declaration.Kind == ast.KindFunctionDeclaration && declaration.Parent != nil &&
			declaration.Parent.Kind == ast.KindSourceFile && declaration.Body() != nil &&
			uniqueModuleImplementation(declaration, target.Declarations) {
			return member
		}
	}
	return nil
}

func functionExpression(node *ast.Node) bool {
	for node != nil && node.Kind == ast.KindParenthesizedExpression {
		node = node.Expression()
	}
	return node != nil && (node.Kind == ast.KindArrowFunction || node.Kind == ast.KindFunctionExpression)
}

func (b *irBuilder) moduleLiteralHasNoEffects(node *ast.Node) bool {
	if node == nil {
		return false
	}
	switch node.Kind {
	case ast.KindNumericLiteral, ast.KindStringLiteral, ast.KindTrueKeyword, ast.KindFalseKeyword, ast.KindNullKeyword:
		return true
	case ast.KindParenthesizedExpression:
		return b.moduleLiteralHasNoEffects(node.Expression())
	case ast.KindAsExpression, ast.KindTypeAssertionExpression:
		return ast.IsConstAssertion(node) && b.moduleLiteralHasNoEffects(node.Expression())
	case ast.KindArrayLiteralExpression:
		for _, element := range node.AsArrayLiteralExpression().Elements.Nodes {
			if element.Kind != ast.KindOmittedExpression && !b.moduleLiteralHasNoEffects(element) {
				return false
			}
		}
		return true
	case ast.KindObjectLiteralExpression:
		for _, property := range node.AsObjectLiteralExpression().Properties.Nodes {
			if property.Kind != ast.KindPropertyAssignment || ast.IsComputedPropertyName(property.Name()) {
				return false
			}
			name, known := b.literalPropertyName(property.Name())
			if !known || name == "__proto__" || !b.moduleLiteralHasNoEffects(property.Initializer()) {
				return false
			}
		}
		return true
	default:
		return false
	}
}

func (b *irBuilder) classDefinitionHasNoEffects(class *ast.Node) bool {
	if heritage := class.ClassLikeData().HeritageClauses; heritage != nil {
		for _, clause := range heritage.Nodes {
			if clause.AsHeritageClause().Token != ast.KindImplementsKeyword {
				return false
			}
		}
	}
	return b.classMembersHaveNoEffects(class)
}

func (b *irBuilder) classMembersHaveNoEffects(class *ast.Node) bool {
	if legacyClassDecorated(class) {
		return false
	}
	for _, member := range class.Members() {
		if name := member.Name(); name != nil && ast.IsComputedPropertyName(name) {
			return false
		}
		switch member.Kind {
		case ast.KindConstructor, ast.KindMethodDeclaration, ast.KindGetAccessor, ast.KindSetAccessor:
		case ast.KindPropertyDeclaration:
			// Instance initializers run only when the class is constructed.
			if ast.IsStatic(member) && !b.removableStaticField(member) {
				return false
			}
		case ast.KindSemicolonClassElement, ast.KindIndexSignature:
		default:
			return false
		}
	}
	return true
}

func (b *irBuilder) removableStaticField(field *ast.Node) bool {
	// Assignment can invoke inherited setters on Function.prototype.
	if b.assignClassFields || ast.HasModifier(field, ast.ModifierFlagsAccessor) {
		return false
	}
	name, known := b.literalPropertyName(field.Name())
	if !known {
		return false
	}
	switch name {
	case "prototype", "name", "length", "caller", "arguments":
		return false
	}
	initializer := field.Initializer()
	if initializer == nil {
		return true
	}
	switch initializer.Kind {
	case ast.KindNumericLiteral, ast.KindStringLiteral, ast.KindTrueKeyword, ast.KindFalseKeyword, ast.KindNullKeyword:
		return true
	default:
		return false
	}
}
