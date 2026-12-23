interface Visitor {
    run?: (value: number) => void;
}

function invoke(visitor: Visitor): void {
    visitor.run?.(4);
}

invoke({ run: (value: number): number => { console.log(value * 2); return value; } });
