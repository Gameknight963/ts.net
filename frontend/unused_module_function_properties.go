package main

import (
	"github.com/microsoft/typescript-go/internal/ast"
)

type moduleFunctionProperty struct {
	receiver *ast.Symbol
	member   *ast.Symbol
}

// moduleFunctionPropertyWrites finds top-level assignments of values to
// statically named properties on a bundle-local function. Such assignments
// are candidates for tree shaking when the property is never read by the
// retained application.
func (b *irBuilder) moduleFunctionPropertyWrites(entry *ast.SourceFile, files []*ast.SourceFile) map[moduleFunctionProperty][]*ast.Node {
	if b.usesFunctionPrototype(files) {
		return nil
	}

	writes := map[moduleFunctionProperty][]*ast.Node{}
	for _, file := range files {
		if file == entry {
			continue
		}
		for _, statement := range file.Statements.Nodes {
			if statement.Kind != ast.KindExpressionStatement || statement.Expression() == nil {
				continue
			}
			properties, receiver, ok := b.functionPropertyAssignment(statement.Expression(), file)
			if !ok || b.moduleFunctionReassigned(receiver, files) {
				continue
			}
			for _, property := range properties {
				key := moduleFunctionProperty{receiver, property}
				writes[key] = append(writes[key], statement)
			}
		}
	}
	if len(writes) == 0 {
		return nil
	}
	return writes
}

func (b *irBuilder) functionPropertyAssignment(expression *ast.Node, file *ast.SourceFile) ([]*ast.Symbol, *ast.Symbol, bool) {
	var properties []*ast.Symbol
	var receiver *ast.Symbol
	var collect func(*ast.Node) bool
	collect = func(value *ast.Node) bool {
		for value != nil && value.Kind == ast.KindParenthesizedExpression {
			value = value.Expression()
		}
		if value == nil {
			return false
		}
		if value.Kind == ast.KindBinaryExpression && value.AsBinaryExpression().OperatorToken.Kind == ast.KindEqualsToken {
			assignment := value.AsBinaryExpression()
			if assignment.Left.Kind != ast.KindPropertyAccessExpression || ast.IsOptionalChain(assignment.Left) ||
				assignment.Left.Expression().Kind != ast.KindIdentifier {
				return false
			}
			base := b.moduleBinding(b.c.GetSymbolAtLocation(assignment.Left.Expression()))
			member := b.c.GetSymbolAtLocation(assignment.Left.Name())
			if base == nil || member == nil || !b.bundleLocalFunction(base, file) ||
				!safeFunctionPropertyName(assignment.Left.Name().Text()) || receiver != nil && receiver != base {
				return false
			}
			receiver = base
			properties = append(properties, member)
			return collect(assignment.Right)
		}
		if functionExpression(value) {
			return true
		}
		if value.Kind == ast.KindIdentifier {
			target := b.moduleBinding(b.c.GetSymbolAtLocation(value))
			return b.bundleLocalFunction(target, file) || target != nil && len(properties) == 1 && b.moduleValueBinding(target)
		}
		return false
	}
	if !collect(expression) || receiver == nil || len(properties) == 0 {
		return nil, nil, false
	}
	return properties, receiver, true
}

func (b *irBuilder) moduleValueBinding(symbol *ast.Symbol) bool {
	if symbol == nil {
		return false
	}
	for _, declaration := range symbol.Declarations {
		if declaration.Kind == ast.KindVariableDeclaration {
			return true
		}
	}
	return false
}

func (b *irBuilder) bundleLocalFunction(symbol *ast.Symbol, file *ast.SourceFile) bool {
	if symbol == nil {
		return false
	}
	for _, declaration := range symbol.Declarations {
		if declaration.Kind == ast.KindFunctionDeclaration && declaration.Body() != nil &&
			ast.GetSourceFileOfNode(declaration) == file && uniqueBundleFunctionImplementation(declaration, symbol.Declarations) {
			return true
		}
	}
	return false
}

func hasFunctionImplementation(symbol *ast.Symbol) bool {
	if symbol == nil {
		return false
	}
	for _, declaration := range symbol.Declarations {
		if declaration.Kind == ast.KindFunctionDeclaration && declaration.Body() != nil {
			return true
		}
	}
	return false
}

func uniqueBundleFunctionImplementation(implementation *ast.Node, declarations []*ast.Node) bool {
	found := false
	for _, declaration := range declarations {
		if declaration == implementation {
			found = true
			continue
		}
		if implementation.Kind == ast.KindFunctionDeclaration && declaration.Kind == ast.KindFunctionDeclaration &&
			declaration.Parent == implementation.Parent && declaration.Body() == nil {
			continue
		}
		if declaration.Kind == ast.KindModuleDeclaration && ast.HasAmbientModifier(declaration) {
			continue
		}
		return false
	}
	return found
}

func safeFunctionPropertyName(name string) bool {
	switch name {
	case "__proto__", "constructor", "prototype", "name", "length", "caller", "arguments",
		"apply", "bind", "call", "toString", "valueOf", "hasOwnProperty", "isPrototypeOf",
		"propertyIsEnumerable", "__defineGetter__", "__defineSetter__", "__lookupGetter__", "__lookupSetter__":
		return false
	default:
		return name != ""
	}
}

func (b *irBuilder) moduleFunctionReassigned(receiver *ast.Symbol, files []*ast.SourceFile) bool {
	var reassigned bool
	for _, file := range files {
		var visit func(*ast.Node) bool
		visit = func(node *ast.Node) bool {
			if node.Kind == ast.KindIdentifier && b.moduleBinding(b.c.GetSymbolAtLocation(node)) == receiver && ast.IsWriteAccess(node) {
				reassigned = true
				return true
			}
			return node.ForEachChild(visit)
		}
		visit(file.AsNode())
	}
	return reassigned
}

// Function and Object prototypes can supply inherited setters for an
// otherwise unused property assignment. If code can obtain either prototype,
// keep the assignments and preserve their effects.
func (b *irBuilder) usesFunctionPrototype(files []*ast.SourceFile) bool {
	for _, file := range files {
		var visit func(*ast.Node) bool
		visit = func(node *ast.Node) bool {
			if ast.IsTypeNode(node) && node.Kind != ast.KindExpressionWithTypeArguments {
				return false
			}
			if node.Kind == ast.KindPropertyAccessExpression && node.Name().Text() == "prototype" &&
				b.functionPrototypeOwner(node.Expression()) && b.functionPrototypeUseUnsafe(node) {
				return true
			}
			return node.ForEachChild(visit)
		}
		if visit(file.AsNode()) {
			return true
		}
	}
	return false
}

func (b *irBuilder) functionPrototypeUseUnsafe(prototype *ast.Node) bool {
	parent := prototype.Parent
	if parent == nil {
		return true
	}
	if parent.Kind == ast.KindPropertyAccessExpression && parent.Expression() == prototype {
		if ast.IsWriteAccess(parent) {
			return true
		}
		if parent.Parent != nil && parent.Parent.Kind == ast.KindCallExpression &&
			parent.Parent.AsCallExpression().Expression == parent &&
			(parent.Name().Text() == "__defineGetter__" || parent.Name().Text() == "__defineSetter__") {
			return true
		}
		return false
	}
	if parent.Kind == ast.KindElementAccessExpression && parent.Expression() == prototype {
		if ast.IsWriteAccess(parent) {
			return true
		}
		return false
	}
	if parent.Kind == ast.KindCallExpression {
		call := parent.AsCallExpression()
		arguments := call.Arguments
		position := -1
		if arguments != nil {
			for index, argument := range arguments.Nodes {
				if argument == prototype {
					position = index
					break
				}
			}
		}
		if position < 0 {
			return true
		}
		callee := call.Expression
		if callee.Kind == ast.KindPropertyAccessExpression && callee.Expression().Kind == ast.KindIdentifier {
			owner, name := callee.Expression().Text(), callee.Name().Text()
			if owner == "Object" && name == "create" {
				return false
			}
			if position != 0 && (owner == "Object" || owner == "Reflect") {
				return false
			}
		}
		return true
	}
	if parent.Kind == ast.KindBinaryExpression && parent.AsBinaryExpression().Right == prototype &&
		parent.AsBinaryExpression().OperatorToken.Kind == ast.KindEqualsToken {
		return true // An alias could later be used to change the prototype.
	}
	return true
}

// When an unused property write is removed, retain a simple identifier read
// from its right-hand side. It can throw if the module binding is still in its
// temporal dead zone, and keeping the read also keeps its initializer live.
func (b *irBuilder) moduleFunctionPropertyWriteEffects(statement *ast.Node) []*ast.Node {
	if statement == nil || statement.Kind != ast.KindExpressionStatement || statement.Expression() == nil ||
		statement.Expression().Kind != ast.KindBinaryExpression {
		return nil
	}
	assignment := statement.Expression().AsBinaryExpression()
	if assignment.OperatorToken.Kind != ast.KindEqualsToken || assignment.Right == nil {
		return nil
	}
	value := assignment.Right
	for value.Kind == ast.KindParenthesizedExpression {
		value = value.Expression()
	}
	if value != nil && value.Kind == ast.KindIdentifier {
		if hasFunctionImplementation(b.moduleBinding(b.c.GetSymbolAtLocation(value))) {
			return nil
		}
		return []*ast.Node{assignment.Right}
	}
	return nil
}

func (b *irBuilder) functionPrototypeOwner(node *ast.Node) bool {
	if node == nil {
		return false
	}
	if node.Kind == ast.KindIdentifier {
		return node.Text() == "Function" || node.Text() == "Object"
	}
	if node.Kind == ast.KindPropertyAccessExpression {
		name := node.Name().Text()
		root := node.Expression()
		return (name == "Function" || name == "Object") && root.Kind == ast.KindIdentifier &&
			(root.Text() == "globalThis" || root.Text() == "window" || root.Text() == "self" || root.Text() == "global")
	}
	if node.Kind == ast.KindElementAccessExpression {
		name, known := b.literalPropertyName(node.AsElementAccessExpression().ArgumentExpression)
		root := node.Expression()
		return known && (name == "Function" || name == "Object") && root.Kind == ast.KindIdentifier &&
			(root.Text() == "globalThis" || root.Text() == "window" || root.Text() == "self" || root.Text() == "global")
	}
	return false
}

func (b *irBuilder) moduleFunctionPropertyRead(node *ast.Node) (moduleFunctionProperty, bool) {
	if node == nil || node.Kind != ast.KindPropertyAccessExpression && node.Kind != ast.KindElementAccessExpression {
		return moduleFunctionProperty{}, false
	}
	if ast.IsOptionalChain(node) {
		return moduleFunctionProperty{}, false
	}
	receiver := node.Expression()
	if receiver.Kind != ast.KindIdentifier {
		return moduleFunctionProperty{}, false
	}
	var member *ast.Symbol
	if node.Kind == ast.KindPropertyAccessExpression {
		member = b.c.GetSymbolAtLocation(node.Name())
	} else {
		name := node.AsElementAccessExpression().ArgumentExpression
		if name == nil || name.Kind != ast.KindStringLiteral && name.Kind != ast.KindNoSubstitutionTemplateLiteral {
			return moduleFunctionProperty{}, false
		}
		member = b.c.GetSymbolAtLocation(node)
	}
	if member == nil {
		return moduleFunctionProperty{}, false
	}
	return moduleFunctionProperty{b.moduleBinding(b.c.GetSymbolAtLocation(receiver)), member}, true
}

func (b *irBuilder) moduleFunctionPropertyPrecedes(writes []*ast.Node, read *ast.Node) bool {
	for _, statement := range writes {
		if ast.GetSourceFileOfNode(statement) == ast.GetSourceFileOfNode(read) && statement.End() <= read.Pos() {
			return true
		}
	}
	return false
}

func (b *irBuilder) isFunctionPropertyWrite(node *ast.Node) bool {
	if node == nil || node.Parent == nil || node.Parent.Kind != ast.KindBinaryExpression {
		return false
	}
	assignment := node.Parent.AsBinaryExpression()
	return assignment.Left == node && assignment.OperatorToken.Kind == ast.KindEqualsToken
}

func (b *irBuilder) hasFunctionProperties(receiver *ast.Symbol, writes map[moduleFunctionProperty][]*ast.Node) bool {
	for key := range writes {
		if key.receiver == receiver {
			return true
		}
	}
	return false
}

func (b *irBuilder) closedFunctionReceiverUse(node *ast.Node) bool {
	if node == nil || node.Parent == nil {
		return false
	}
	parent := node.Parent
	if parent.Kind == ast.KindModuleDeclaration && ast.HasAmbientModifier(parent) {
		return true
	}
	if (parent.Kind == ast.KindFunctionDeclaration || parent.Kind == ast.KindFunctionExpression) && parent.Name() == node {
		return true
	}
	if parent.Kind == ast.KindPropertyAccessExpression && parent.Expression() == node {
		return parent.Name().Text() != "prototype" && parent.Name().Text() != "__proto__"
	}
	if parent.Kind == ast.KindElementAccessExpression && parent.Expression() == node {
		name, known := b.literalPropertyName(parent.AsElementAccessExpression().ArgumentExpression)
		return known && name != "prototype" && name != "__proto__"
	}
	if parent.Kind == ast.KindCallExpression && parent.AsCallExpression().Expression == node ||
		parent.Kind == ast.KindNewExpression && parent.AsNewExpression().Expression == node {
		return true
	}
	if parent.Kind == ast.KindBinaryExpression && parent.AsBinaryExpression().Right == node &&
		parent.AsBinaryExpression().OperatorToken.Kind == ast.KindEqualsToken {
		if key, ok := b.moduleFunctionPropertyRead(parent.AsBinaryExpression().Left); ok && key.receiver == b.moduleBinding(b.c.GetSymbolAtLocation(node)) {
			return true
		}
	}
	return false
}
