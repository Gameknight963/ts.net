interface Visitor {
    run?: (argument: number) => void;
}

let argumentCalls = 0;

function argument(): number {
    return ++argumentCalls;
}

function invoke(visitor: Visitor): void {
    visitor.run?.(argument());
}

invoke({ run: (value: number): void => { console.log(value); } });
invoke({});
const explicitUndefined: Visitor = { run: undefined };
invoke(explicitUndefined);
console.log(argumentCalls, "run" in explicitUndefined);
