package main

// A possible constructor lookup blocks ordinary intrinsic lowering. Keep the
// relevant node IDs marked so typed code can prove that none reaches an
// inherited constructor.
const objectKeysProofFlag = 4
const arrayIsArrayProofFlag = 8
const pendingArrayIsArrayProofFlag = 16

// Intrinsic calls remain available when their namespace never becomes a value.
// Once it does, property lookups must observe writes through aliases as well.
func (b *irBuilder) dynamicNamespaces() {
	number, object, array := false, false, false
	var possibleConstructorReads []int
	possibleConstructorKey := func(id int) bool {
		key := b.nodes[id-1]
		if key.kind == 1 {
			return b.texts[b.tokens[key.token-1].text-1] == "constructor"
		}
		return key.typ == 0 || (b.types[key.typ-1].kind != 0 && b.types[key.typ-1].kind != 2)
	}
	// Definitions and plain assignment targets do not read a constructor alias.
	noRead := map[int]bool{}
	for _, node := range b.nodes {
		if node.kind == 4 {
			for child := node.children; child != 0; child = b.nodes[child-1].next {
				noRead[child] = true
			}
		}
		if node.kind == 10 && b.texts[b.tokens[node.token-1].text-1] == "=" {
			noRead[node.left] = true
		}
	}
	for index, node := range b.nodes {
		if !noRead[index+1] {
			if (node.kind == 5 || node.kind == 63) && node.name != 0 && b.texts[node.name-1] == "constructor" {
				object = true
				array = true
			}
			if (node.kind == 33 || node.kind == 64) && node.right != 0 && possibleConstructorKey(node.right) {
				if b.nodes[node.right-1].kind == 1 {
					object = true
					array = true
				} else {
					possibleConstructorReads = append(possibleConstructorReads, index)
				}
			}
		}
		// Binding keys can obtain the constructor without a property node.
		if node.kind == 37 && node.third != 0 && possibleConstructorKey(node.third) {
			array = true
		}

		if node.kind == 66 {
			name := b.texts[b.tokens[node.token-1].text-1]
			number = number || name == "Number"
			object = object || name == "Object" || name == "globalThis"
			array = array || name == "globalThis"
		}
	}
	proveObjectKeys := !object && len(possibleConstructorReads) != 0
	proveArrayIsArray := !array && len(possibleConstructorReads) != 0
	object = object || len(possibleConstructorReads) != 0
	array = array || len(possibleConstructorReads) != 0
	if !number && !object && !array {
		return
	}
	count := len(b.nodes)
	namespace := func(name string, token int) int {
		original := b.tokens[token-1]
		b.tokens = append(b.tokens, irToken{b.text(name), original.line, original.column, original.file})
		b.nodes = append(b.nodes, irNode{kind: 66, token: len(b.tokens), typ: b.typ(b.c.GetAnyType())})
		return len(b.nodes)
	}
	property := func(name, owner string, token int) int {
		target := namespace(owner, token)
		b.nodes = append(b.nodes, irNode{kind: 5, token: token, name: b.text(name), left: target, typ: b.typ(b.c.GetAnyType())})
		return len(b.nodes)
	}
	predicates := []string{"isNaN", "isFinite", "isInteger", "isSafeInteger"}
	objects := []string{"keys", "values", "entries"}
	if proveObjectKeys || proveArrayIsArray {
		for _, index := range possibleConstructorReads {
			b.nodes[index].constant |= objectKeysProofFlag
		}
	}
	for index := 0; index < count; index++ {
		node := b.nodes[index]
		if array && node.kind == 5 && node.constant&arrayIsArrayProofFlag != 0 {
			node.constant &^= arrayIsArrayProofFlag
			if proveArrayIsArray {
				node.constant |= pendingArrayIsArrayProofFlag
			}
			b.nodes[index] = node
		}
		if number && node.kind >= 39 && node.kind <= 42 {
			node.left = property(predicates[node.kind-39], "Number", node.token)
			node.kind = 6
			b.nodes[index] = node
		} else if number && node.kind >= 43 && node.kind <= 46 {
			name := predicates[node.kind-43]
			node.kind = 5
			node.name = b.text(name)
			node.left = namespace("Number", node.token)
			b.nodes[index] = node
		} else if object && node.kind >= 47 && node.kind <= 49 {
			name := objects[node.kind-47]
			if proveObjectKeys && node.kind == 47 {
				node.constant |= objectKeysProofFlag
			}
			node.kind = 5
			node.name = b.text(name)
			node.left = namespace("Object", node.token)
			b.nodes[index] = node
		} else if object && node.kind == 3 && node.symbol == 0 && node.name != 0 && b.texts[node.name-1] == "Object" {
			node.kind = 66
			node.typ = b.typ(b.c.GetAnyType())
			b.nodes[index] = node
		}
	}
}
