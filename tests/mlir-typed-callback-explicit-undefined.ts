interface Visitor {
    run?: (argument: number) => void;
}

let argumentCalls = 0;
function argument(): number { return ++argumentCalls; }

function invoke(visitor: Visitor): void {
    visitor.run?.(argument());
}

function absentOnly(visitor: Visitor): void {
    visitor.run?.(argument());
}

invoke({ run: undefined });
invoke({ run: (value: number): void => { console.log(value); } });
invoke({});
absentOnly({ run: undefined });
absentOnly({});
console.log(argumentCalls);
