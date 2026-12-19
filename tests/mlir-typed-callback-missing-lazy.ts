interface Visitor {
    run?: (argument: number) => void;
}

let calls = 0;

function argument(): number {
    return ++calls;
}

function invoke(visitor: Visitor): void {
    visitor.run?.(argument());
}

invoke({});
console.log(calls);
