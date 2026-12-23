interface Visitor {
    run: (value: number) => void;
}

function invoke(visitor: Visitor): void {
    visitor.run(3);
}

invoke({ run: (value: number): number => { console.log("number callback"); return value + 1; } });
invoke({ run: (value: number): boolean => { console.log("boolean callback"); return value > 0; } });
