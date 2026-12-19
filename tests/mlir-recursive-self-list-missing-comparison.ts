interface NodeView {
    offset: number;
    parent?: NodeView;
    children?: NodeView[];
}

function makeNode(): NodeView {
    const root: NodeView = { offset: 0, parent: undefined, children: [] };
    const child: NodeView = { offset: 1, parent: root };
    root.children!.push(child);
    return child;
}

const node: NodeView = makeNode();
console.log(node.offset, node.parent === undefined);
