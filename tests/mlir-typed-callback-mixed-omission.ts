interface Visitor {
    tag: number;
    run?: (argument: number) => void;
}

let calls = 0;
function argument(): number { return ++calls; }

function invoke(visitor: Visitor): void {
    visitor.run?.(argument());
    console.log(visitor.tag);
}

invoke({ tag: 1, run: (value: number): void => { console.log(value); } });
invoke({ tag: 2 });
invoke({ tag: 3, run: (value: number): void => { console.log(value * 2); } });
console.log(calls);
