package main

import (
	"encoding/json"
	"path/filepath"
	"strconv"
	"strings"

	"github.com/microsoft/typescript-go/internal/ast"
)

func dotnetHelper(decl *ast.Node, name string) bool {
	if decl == nil || decl.Kind != ast.KindFunctionDeclaration && decl.Kind != ast.KindVariableDeclaration ||
		decl.Name() == nil || decl.Name().Kind != ast.KindIdentifier || decl.Name().Text() != name {
		return false
	}
	file := ast.GetSourceFileOfNode(decl)
	return file.IsDeclarationFile && filepath.Base(file.FileName()) == "dotnet.d.ts"
}

func (b *irBuilder) attributeSymbol(n *ast.Node) *ast.Symbol {
	symbol := b.c.GetSymbolAtLocation(n)
	if symbol != nil && symbol.Flags&ast.SymbolFlagsAlias != 0 {
		symbol = b.c.GetAliasedSymbol(symbol)
	}
	return symbol
}

// Only direct imports and namespace accesses can disappear without evaluating a receiver.
func (b *irBuilder) attributeImport(n *ast.Node) bool {
	for n.Kind == ast.KindPropertyAccessExpression {
		n = n.Expression()
	}
	return n.Kind == ast.KindIdentifier && b.dotnetBindings[b.c.GetSymbolAtLocation(n)]
}

func (b *irBuilder) attributeCall(call *ast.Node) *ast.Node {
	if call.Kind != ast.KindCallExpression || !b.attributeImport(call.Expression()) {
		return nil
	}
	if signature := b.c.GetResolvedSignature(call); signature != nil {
		return signature.Declaration()
	}
	return nil
}

func (b *irBuilder) attributeTypeOf(n *ast.Node) *ast.Node {
	if decl := b.attributeCall(n); decl != nil && decl.Kind == ast.KindFunctionDeclaration && decl.Name().Text() == "typeOf" &&
		b.dotnetProviders[b.dotnetImports[decl]] == "dotnet" && len(n.TypeArguments()) == 1 {
		return n.TypeArguments()[0]
	}
	return nil
}

func (b *irBuilder) attributeConstant(n *ast.Node) string {
	switch n.Kind {
	case ast.KindStringLiteral, ast.KindNoSubstitutionTemplateLiteral:
		text, _ := json.Marshal(n.Text())
		return string(text)
	case ast.KindTrueKeyword:
		return "true"
	case ast.KindFalseKeyword:
		return "false"
	case ast.KindNullKeyword:
		return "null"
	case ast.KindNumericLiteral:
		return n.Text()
	case ast.KindBigIntLiteral:
		return strings.ReplaceAll(strings.TrimSuffix(n.Text(), "n"), "_", "")
	case ast.KindCallExpression:
		if typ := b.attributeTypeOf(n); typ != nil {
			// Contracts are registered after we discover attributed exports.
			b.dotnetAttributeTypes = append(b.dotnetAttributeTypes, typ)
			return `{"$type":` + strconv.Itoa(len(b.dotnetAttributeTypes)-1) + "}"
		}
	case ast.KindPropertyAccessExpression:
		if b.attributeImport(n) {
			if symbol := b.attributeSymbol(n); symbol != nil && len(symbol.Declarations) == 1 {
				decl := symbol.Declarations[0]
				if id := b.dotnetImports[decl]; id != 0 && decl.Kind == ast.KindEnumMember {
					return `{"$enum":` + strconv.Itoa(id) + "}"
				}
			}
		}
	case ast.KindObjectLiteralExpression:
		seen := map[string]bool{}
		var values []string
		for _, property := range n.AsObjectLiteralExpression().Properties.Nodes {
			if property.Kind != ast.KindPropertyAssignment || property.Name().Kind != ast.KindIdentifier && property.Name().Kind != ast.KindStringLiteral {
				panic("expected a named CLR attribute argument")
			}
			key := property.Name().Text()
			if seen[key] || strings.HasPrefix(key, "$") {
				panic("invalid or duplicate named CLR attribute argument")
			}
			seen[key] = true
			name, _ := json.Marshal(key)
			values = append(values, string(name)+":"+b.attributeConstant(property.Initializer()))
		}
		return "{" + strings.Join(values, ",") + "}"
	case ast.KindPrefixUnaryExpression:
		unary := n.AsPrefixUnaryExpression()
		if unary.Operator == ast.KindMinusToken && (unary.Operand.Kind == ast.KindNumericLiteral || unary.Operand.Kind == ast.KindBigIntLiteral) {
			return "-" + b.attributeConstant(unary.Operand)
		}
	case ast.KindArrayLiteralExpression:
		return "[" + b.attributeArguments(n.AsArrayLiteralExpression().Elements.Nodes) + "]"
	case ast.KindParenthesizedExpression:
		return b.attributeConstant(n.Expression())
	}
	panic("CLR attribute arguments must be constants")
}

func (b *irBuilder) attributeArguments(args []*ast.Node) string {
	values := make([]string, len(args))
	for i, arg := range args {
		values[i] = b.attributeConstant(arg)
	}
	return strings.Join(values, ",")
}

func (b *irBuilder) attributeAnnotation(call *ast.Node) string {
	name := b.dotnetFactories[b.attributeCall(call)]
	if name == "" {
		return ""
	}
	return name + "(" + b.attributeArguments(call.AsCallExpression().Arguments.Nodes) + ")"
}

func (b *irBuilder) targetMember(n *ast.Node) string {
	if n.Kind == ast.KindPropertyAccessExpression && b.attributeImport(n.Expression()) {
		if symbol := b.attributeSymbol(n.Expression()); symbol != nil && dotnetHelper(symbol.ValueDeclaration, "target") {
			return n.Name().Text()
		}
	}
	return ""
}

type dotnetAnnotations struct {
	direct, result, constructor, property []string
}

func (b *irBuilder) attributesFor(n *ast.Node) *dotnetAnnotations {
	if b.dotnetAnnotations[n] == nil {
		b.dotnetAnnotations[n] = &dotnetAnnotations{}
	}
	return b.dotnetAnnotations[n]
}

func (b *irBuilder) collectAttributeDecorators(class *ast.Node) {
	runtime := false
	collect := func(n *ast.Node) {
		for _, decorator := range n.Decorators() {
			annotation := b.attributeAnnotation(decorator.Expression())
			if annotation == "" {
				runtime = true
				continue
			}
			if class.Name() == nil || !ast.HasModifier(class, ast.ModifierFlagsExport) {
				panic("CLR attributes require an exported named class")
			}
			b.attributesFor(class)
			attrs := b.attributesFor(n)
			attrs.direct = append(attrs.direct, annotation)
		}
	}
	collect(class)
	for _, member := range class.Members() {
		collect(member)
		if member.Kind == ast.KindMethodDeclaration || member.Kind == ast.KindConstructor || member.Kind == ast.KindSetAccessor {
			for _, parameter := range member.Parameters() {
				collect(parameter)
			}
		}
	}
	if runtime && (b.dotnetAnnotations[class] != nil || len(dotnetDirectives(class)) != 0) {
		panic("runtime decorators cannot replace exported CLR classes or members")
	}
}

func (b *irBuilder) bindMethodAttributes(n *ast.Node, symbol int) {
	b.dotnetAttributes[symbol] = b.attributeTags(n)
	if attrs := b.dotnetAnnotations[n]; attrs != nil {
		if len(attrs.result) != 0 {
			b.dotnetReturnAttributes[symbol] = attrs.result
		}
		if len(attrs.property) != 0 {
			b.dotnetPropertyTags[symbol] = attrs.property
		}
	}
}

func (b *irBuilder) prepareAttributes(files []*ast.SourceFile) {
	if b.dotnetImports == nil {
		return
	}
	b.dotnetGlobalAttributes = map[string][]string{}
	b.dotnetAnnotations = map[*ast.Node]*dotnetAnnotations{}
	b.dotnetReturnAttributes = map[int][]string{}
	b.dotnetPropertyTags = map[int][]string{}
	for _, file := range files {
		for _, n := range file.Statements.Nodes {
			if n.Kind != ast.KindExpressionStatement || !dotnetHelper(b.attributeCall(n.Expression()), "attribute") {
				continue
			}
			args := n.Expression().AsCallExpression().Arguments.Nodes
			if len(args) != 2 {
				panic("attribute requires a target and a CLR attribute")
			}
			annotation := b.attributeAnnotation(args[1])
			if annotation == "" {
				panic("attribute requires a direct CLR attribute factory call")
			}
			switch kind := b.targetMember(args[0]); kind {
			case "assembly", "module", "entryPoint":
				b.dotnetGlobalAttributes[kind] = append(b.dotnetGlobalAttributes[kind], annotation)
			default:
				b.applyAttribute(args[0], annotation)
			}
			b.typeOnlyAssignments[n] = true
		}
	}
	for _, file := range files {
		for _, n := range file.Statements.Nodes {
			if n.Kind == ast.KindClassDeclaration {
				b.collectAttributeDecorators(n)
			}
		}
	}
}

// Resolve declarations, never evaluate the expression used to name a target.
func (b *irBuilder) attributeTarget(n *ast.Node) *ast.Node {
	if n.Kind == ast.KindCallExpression {
		if argument := b.attributeTypeOf(n); argument != nil {
			typ := b.c.GetTypeFromTypeNode(argument)
			if typ != nil && typ.Symbol() != nil && len(typ.Symbol().Declarations) == 1 {
				declaration := typ.Symbol().Declarations[0]
				if declaration.Kind == ast.KindInterfaceDeclaration || declaration.Kind == ast.KindClassDeclaration {
					return declaration
				}
			}
			panic("typeOf requires one declared CLR class or interface as an attribute target")
		}
		if b.targetMember(n.Expression()) == "member" {
			args := n.AsCallExpression().Arguments.Nodes
			if len(n.TypeArguments()) != 1 || len(args) != 1 || args[0].Kind != ast.KindStringLiteral {
				panic("target.member requires an interface type and literal member name")
			}
			typ := b.c.GetTypeFromTypeNode(n.TypeArguments()[0])
			if typ == nil || typ.Symbol() == nil || len(typ.Symbol().Declarations) != 1 ||
				typ.Symbol().Declarations[0].Kind != ast.KindInterfaceDeclaration {
				panic("target.member requires a single declared interface")
			}
			var result *ast.Node
			for _, member := range typ.Symbol().Declarations[0].Members() {
				if member.Kind != ast.KindMethodSignature && member.Kind != ast.KindPropertySignature ||
					member.Name().Kind != ast.KindIdentifier || member.Name().Text() != args[0].Text() {
					continue
				}
				if result != nil {
					panic("ambiguous CLR interface member target")
				}
				result = member
			}
			if result == nil {
				panic("expected a directly declared CLR interface member")
			}
			return result
		}
		if b.targetMember(n.Expression()) == "constructor" {
			args := n.AsCallExpression().Arguments.Nodes
			if len(args) != 1 {
				panic("expected a class in target.constructor")
			}
			class := b.attributeTarget(args[0])
			if class.Kind != ast.KindClassDeclaration {
				panic("expected a class in target.constructor")
			}
			var ctor *ast.Node
			for _, member := range class.Members() {
				if member.Kind != ast.KindConstructor {
					continue
				}
				if ctor != nil {
					panic("ambiguous overloaded CLR constructor target")
				}
				ctor = member
			}
			if ctor == nil {
				// An implicit constructor shares its syntax node with the class.
				return class
			}
			return ctor
		}
	}
	if n.Kind != ast.KindIdentifier && n.Kind != ast.KindPropertyAccessExpression {
		panic("expected a direct CLR attribute target")
	}
	symbol := b.attributeSymbol(n)
	pair := symbol != nil && len(symbol.Declarations) == 2 &&
		(symbol.Declarations[0].Kind == ast.KindGetAccessor && symbol.Declarations[1].Kind == ast.KindSetAccessor ||
			symbol.Declarations[0].Kind == ast.KindSetAccessor && symbol.Declarations[1].Kind == ast.KindGetAccessor)
	if symbol == nil || len(symbol.Declarations) != 1 && !pair {
		panic("ambiguous CLR attribute target; name one declaration without overloads")
	}
	declaration := symbol.Declarations[0]
	if n.Kind == ast.KindIdentifier {
		if declaration.Kind == ast.KindFunctionDeclaration || declaration.Kind == ast.KindClassDeclaration {
			return declaration
		}
	} else if declaration.Kind == ast.KindMethodDeclaration || declaration.Kind == ast.KindPropertyDeclaration ||
		declaration.Kind == ast.KindGetAccessor || declaration.Kind == ast.KindSetAccessor {
		owner := n.Expression()
		if !ast.HasModifier(declaration, ast.ModifierFlagsStatic) {
			if owner.Kind != ast.KindPropertyAccessExpression || owner.Name().Text() != "prototype" {
				panic("use Class.prototype.member for instance attribute targets")
			}
			owner = owner.Expression()
		}
		if owner.Kind == ast.KindIdentifier && b.directDotnetName(owner, declaration.Parent) {
			return declaration
		}
	}
	panic("expected a direct CLR declaration or member as an attribute target")
}

func (b *irBuilder) applyAttribute(target *ast.Node, annotation string) {
	kind := ""
	var args []*ast.Node
	if target.Kind == ast.KindCallExpression {
		kind = b.targetMember(target.Expression())
		args = target.AsCallExpression().Arguments.Nodes
		if kind == "parameter" || kind == "returnValue" {
			if len(args) == 0 {
				panic("expected a CLR method")
			}
			target = args[0]
		}
	}
	declaration := b.attributeTarget(target)
	owner := declaration
	for owner.Parent != nil && owner.Parent.Kind != ast.KindSourceFile {
		owner = owner.Parent
	}
	if ast.GetSourceFileOfNode(owner).IsDeclarationFile || !ast.HasModifier(owner, ast.ModifierFlagsExport) ||
		owner.Kind != ast.KindFunctionDeclaration && owner.Kind != ast.KindClassDeclaration && owner.Kind != ast.KindInterfaceDeclaration {
		panic("CLR attribute targets must belong to an exported declaration in this compilation")
	}
	b.attributesFor(owner)
	switch kind {
	case "parameter":
		if len(args) != 2 || args[1].Kind != ast.KindStringLiteral ||
			declaration.Kind != ast.KindMethodDeclaration && declaration.Kind != ast.KindMethodSignature && declaration.Kind != ast.KindFunctionDeclaration && declaration.Kind != ast.KindConstructor {
			panic("target.parameter requires a method and literal parameter name")
		}
		for _, p := range declaration.Parameters() {
			if p.Name().Kind == ast.KindIdentifier && p.Name().Text() == args[1].Text() {
				metadata := b.attributesFor(p)
				metadata.direct = append(metadata.direct, annotation)
				return
			}
		}
		panic("unknown CLR parameter " + args[1].Text())
	case "returnValue":
		if declaration.Kind != ast.KindMethodDeclaration && declaration.Kind != ast.KindMethodSignature && declaration.Kind != ast.KindFunctionDeclaration {
			panic("target.returnValue requires a CLR method")
		}
		metadata := b.attributesFor(declaration)
		metadata.result = append(metadata.result, annotation)
		return
	case "constructor":
		if declaration.Kind == ast.KindClassDeclaration {
			metadata := b.attributesFor(declaration)
			metadata.constructor = append(metadata.constructor, annotation)
			return
		}
	}
	metadata := b.attributesFor(declaration)
	if declaration.Kind == ast.KindGetAccessor || declaration.Kind == ast.KindSetAccessor {
		metadata.property = append(metadata.property, annotation)
	} else {
		metadata.direct = append(metadata.direct, annotation)
	}
}

func (b *irBuilder) attributeTags(n *ast.Node) []string {
	tags := dotnetTags(n, "dotnetAttribute")
	if attrs := b.dotnetAnnotations[n]; attrs != nil {
		tags = append(tags, attrs.direct...)
	}
	return tags
}
