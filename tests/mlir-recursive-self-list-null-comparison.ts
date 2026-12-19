interface NullableNodeView {
    offset: number;
    parent?: NullableNodeView | null;
    children?: NullableNodeView[];
}

function makeNode(): NullableNodeView {
    const root: NullableNodeView = { offset: 0, parent: null, children: [] };
    const child: NullableNodeView = { offset: 1, parent: root };
    root.children!.push(child);
    console.log(root.parent === undefined, child.parent !== undefined);
    return child;
}

const node: NullableNodeView = makeNode();
console.log(node.offset, node.parent === undefined);
