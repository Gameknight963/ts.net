interface DeletionObservedNode {
    offset: number;
    parent?: DeletionObservedNode;
    children?: DeletionObservedNode[];
}

function makeTree(): DeletionObservedNode {
    const root: DeletionObservedNode = { offset: 0, parent: undefined, children: [] };
    const child: DeletionObservedNode = { offset: 1, parent: root };
    root.children!.push(child);
    delete child.parent;
    return child;
}

const tree: DeletionObservedNode = makeTree();
console.log('parent' in tree, Object.keys(tree).length);
