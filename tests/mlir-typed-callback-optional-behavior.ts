interface Visitor {
    value: number;
    run?: (argument: number) => void;
}

let argumentCalls = 0;

function nextArgument(): number {
    return ++argumentCalls;
}

function invoke(visitor: Visitor): void {
    visitor.run?.(nextArgument());
}

invoke({ value: 1 });
invoke({
    value: 7,
    run: function (argument: number): void {
        console.log(this.value + argument);
    }
});
console.log(argumentCalls);
