interface Visitor {
    tag: number;
    run?: (argument: number) => void;
}

let calls = 0;

function argument(): number {
    return ++calls;
}

function invoke(visitor: Visitor): void {
    visitor.run?.(argument());
    console.log(visitor.tag);
}

const first: Visitor = { tag: 1 };
invoke(first);
invoke({ tag: 2 });
console.log(calls);
