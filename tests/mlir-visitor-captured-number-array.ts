export {};

interface Visitor {
    onError: (code: number) => void;
    onWarning: (code: number) => void;
}

function visit(visitor: Visitor): void {
    visitor.onError(1);
    visitor.onWarning(2);
    visitor.onError(3);
}

function run(): number {
    const codes: number[] = [];
    const holes: number[] = [];
    visit({
        onError: code => { codes.push(code); },
        onWarning: code => { codes.push(code); holes.push(code); },
    });
    console.log(codes[100], codes[-1], codes[0.5], holes[1], holes[100], holes.length);
    return codes[0] * 100 + codes[1] * 10 + codes[2];
}

console.log(run());
