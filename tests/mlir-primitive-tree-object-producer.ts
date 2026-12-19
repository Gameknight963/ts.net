interface PrimitiveTree {
    offset: number;
    parent?: PrimitiveTree;
    children?: PrimitiveTree[];
    value?: any;
}

interface PrimitiveVisitor {
    onValue(value: any): void;
}

function visit(visitor: PrimitiveVisitor): void {
    visitor.onValue('text');
    visitor.onValue({ bad: 1 });
}

function parseTree(): PrimitiveTree {
    const root: PrimitiveTree = { offset: 0, parent: undefined, children: [] };
    const visitor: PrimitiveVisitor = {
        onValue: (value: any): void => {
            root.children!.push({ offset: 1, parent: root, value });
        }
    };
    visit(visitor);
    return root;
}

const tree: PrimitiveTree = parseTree();
console.log(tree.children!.length);
