interface Visitor {
    onBegin?: (value: number) => void;
    onEnd?: () => void;
}

function visit(visitor: Visitor): void {
    visitor.onBegin?.(3);
    visitor.onEnd?.();
}

function run(): number {
    visit({
        onBegin: (value: number): void => { console.log(value); },
        onEnd: (): void => { console.log("end"); }
    });
    return 1;
}

console.log(run());
