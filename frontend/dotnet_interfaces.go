package main

import "github.com/microsoft/typescript-go/internal/ast"

type dotnetInterface struct {
	node    *ast.Node
	owner   string
	parents []int
	bounds  [][]int
	members []dotnetInterfaceMember
}

type dotnetInterfaceMember struct {
	name               string
	property, writable bool
	result             int
	parameters         []dotnetParameter
	generics           []string
	bounds             [][]int
}
type dotnetParameter struct {
	name string
	kind int
}

func (b *irBuilder) contractType(n *ast.Node) int {
	if n == nil {
		panic("@dotnet interface members require explicit types")
	}
	if n.Kind == ast.KindVoidKeyword {
		return dotnetVoid
	}
	if kind := b.numericAnnotation(n); kind != 0 {
		return kind
	}
	kind := b.clrGenericArgument(b.c.GetTypeFromTypeNode(n))
	if kind == 0 {
		panic("unsupported @dotnet interface member type")
	}
	return kind
}

// Register all declarations before reading signatures so contracts may refer
// to one another in either source order.
func (b *irBuilder) prepareDotnetInterfaces() {
	if len(b.dotnetInterfaces) == 0 {
		return
	}
	if b.dotnetClasses == nil {
		b.dotnetClasses = map[*ast.Node]int{}
		b.dotnetImports = map[*ast.Node]int{}
	}
	for i, contract := range b.dotnetInterfaces {
		n := contract.node
		if b.dotnetClasses[n] != 0 {
			panic("duplicate @dotnet directive")
		}
		if !ast.HasModifier(n, ast.ModifierFlagsExport) || len(n.TypeParameters()) > 17 ||
			len(b.c.GetSymbolAtLocation(n.Name()).Declarations) != 1 {
			panic("@dotnet requires a single exported interface with up to 17 type parameters")
		}
		b.dotnetClasses[n] = dotnetLocal + len(b.dotnetEnums) + i
	}
	next := len(b.dotnetImports) + 1
	for i := range b.dotnetInterfaces {
		contract := &b.dotnetInterfaces[i]
		for _, parameter := range contract.node.TypeParameters() {
			if parameter.AsTypeParameterDeclaration().DefaultType != nil {
				panic("@dotnet does not support generic defaults")
			}
			contract.bounds = append(contract.bounds, b.genericBounds(parameter))
		}
		if heritage := contract.node.AsInterfaceDeclaration().HeritageClauses; heritage != nil {
			for _, clause := range heritage.Nodes {
				for _, parent := range clause.AsHeritageClause().Types.Nodes {
					kind := b.dotnetClassType(b.c.GetTypeAtLocation(parent))
					if kind == 0 {
						panic("@dotnet interfaces can only extend CLR interfaces")
					}
					contract.parents = append(contract.parents, kind)
				}
			}
		}
		for _, n := range contract.node.Members() {
			if n.Kind != ast.KindMethodSignature && n.Kind != ast.KindPropertySignature ||
				n.Name().Kind != ast.KindIdentifier || n.QuestionToken() != nil {
				panic("@dotnet interfaces require named, required properties or methods")
			}
			b.dotnetImports[n] = next
			next++
			member := dotnetInterfaceMember{name: n.Name().Text()}
			if n.Kind == ast.KindMethodSignature && len(n.TypeParameters()) > 0 {
				b.dotnetExports[n] = contract.owner
				for _, parameter := range n.TypeParameters() {
					if parameter.AsTypeParameterDeclaration().DefaultType != nil {
						panic("@dotnet does not support generic defaults")
					}
					member.generics = append(member.generics, parameter.Name().Text())
					member.bounds = append(member.bounds, b.genericBounds(parameter))
				}
			}
			member.result = b.contractType(n.Type())
			if n.Kind == ast.KindPropertySignature {
				if member.result == dotnetVoid {
					panic("void CLR property")
				}
				member.property = true
				member.writable = !ast.HasModifier(n, ast.ModifierFlagsReadonly)
				if member.writable {
					next++ // setter immediately follows the getter
				}
			} else {
				for _, p := range n.Parameters() {
					param := p.AsParameterDeclaration()
					if p.Name().Kind != ast.KindIdentifier || p.Name().Text() == "this" || param.QuestionToken != nil || param.DotDotDotToken != nil {
						panic("expected required CLR method parameters")
					}
					kind := b.contractType(p.Type())
					if kind == dotnetVoid {
						panic("void CLR method parameter")
					}
					member.parameters = append(member.parameters, dotnetParameter{p.Name().Text(), kind})
				}
			}
			contract.members = append(contract.members, member)
		}
	}
}
