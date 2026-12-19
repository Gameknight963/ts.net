interface TreeView {
    readonly offset: number;
    readonly parent?: TreeView;
    readonly children?: TreeView[];
}

interface TreeBuilder extends TreeView {
    offset: number;
    parent?: TreeBuilder;
    children?: TreeBuilder[];
}

function makeTree(): TreeView {
    const root: TreeBuilder = { offset: 0, parent: undefined, children: [] };
    const child: TreeBuilder = { offset: 1, parent: root };
    root.children!.push(child);
    return child;
}

const tree: TreeView = makeTree();
console.log(tree.offset, tree.parent === undefined);
