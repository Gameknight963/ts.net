interface Visitor {
    run?: (argument: number) => void;
}

function invoke(visitor: Visitor): void {
    visitor.run?.(1);
    console.log("run" in visitor);
}

invoke({ run: (value: number): void => { console.log(value); } });
invoke({});
invoke({ run: undefined });
