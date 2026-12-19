interface DeletedTreeView {
    readonly offset: number;
    readonly parent?: DeletedTreeView;
    readonly children?: DeletedTreeView[];
}

interface DeletedTreeBuilder extends DeletedTreeView {
    offset: number;
    parent?: DeletedTreeBuilder;
    children?: DeletedTreeBuilder[];
}

function makeTree(): DeletedTreeView {
    const root: DeletedTreeBuilder = { offset: 0, parent: undefined, children: [] };
    const child: DeletedTreeBuilder = { offset: 1, parent: root };
    root.children!.push(child);
    delete child.parent;
    return child;
}

const tree: DeletedTreeView = makeTree();
console.log(tree.offset, tree.parent === undefined);
