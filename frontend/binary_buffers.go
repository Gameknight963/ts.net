package main

import (
	"strings"

	"github.com/microsoft/typescript-go/internal/ast"
	"github.com/microsoft/typescript-go/internal/checker"
)

func binaryBuiltinName(name string) bool {
	switch name {
	case "Int8Array", "Uint8Array", "Uint8ClampedArray", "Int16Array", "Uint16Array", "Int32Array", "Uint32Array", "Float16Array", "Float32Array", "Float64Array", "BigInt64Array", "BigUint64Array":
		return true
	}
	return false
}

func ownedArrayParameterHint(t *checker.Type) int {
	if t == nil {
		return 0
	}
	if t.Flags()&checker.TypeFlagsUnion != 0 {
		family := 0
		for _, part := range t.Types() {
			if part.Flags()&(checker.TypeFlagsNull|checker.TypeFlagsUndefined) != 0 {
				continue
			}
			next := ownedArrayParameterHint(part)
			if next == 0 || family != 0 && family != next {
				return 0
			}
			family = next
		}
		return family
	}
	if t.Flags()&checker.TypeFlagsObject == 0 {
		return 0
	}
	if t.ObjectFlags()&checker.ObjectFlagsReference != 0 {
		t = t.Target()
	}
	if t == nil || t.Symbol() == nil {
		return 0
	}
	symbol := t.Symbol()
	var family int
	switch symbol.Name {
	case "Uint8Array":
		family = 1
	case "Uint16Array":
		family = 2
	case "Int32Array":
		family = 3
	default:
		return 0
	}
	for _, declaration := range symbol.Declarations {
		if file := ast.GetSourceFileOfNode(declaration); file != nil && strings.HasPrefix(file.FileName(), "bundled:///libs/") {
			return family
		}
	}
	return 0
}
