interface DifferentTreeView {
    readonly offset: number;
    readonly parent?: DifferentTreeView;
    readonly children?: DifferentTreeView[];
}

interface DifferentTreeBuilder extends DifferentTreeView {
    offset: number;
    parent?: DifferentTreeBuilder;
    children?: DifferentTreeBuilder[];
    label?: string;
}

function makeTree(): DifferentTreeView {
    const root: DifferentTreeBuilder = { offset: 0, parent: undefined, children: [], label: 'root' };
    const child: DifferentTreeBuilder = { offset: 1, parent: root, label: 'child' };
    root.children!.push(child);
    return child;
}

const tree: DifferentTreeView = makeTree();
console.log(tree.offset, tree.parent === undefined);
