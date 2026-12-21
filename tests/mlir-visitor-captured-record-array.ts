export {};

interface ErrorEntry { code: number; offset: number; }
interface Visitor {
    onError: (code: number) => void;
    onWarning: (code: number) => void;
}

function visit(visitor: Visitor): void {
    visitor.onError(3);
    visitor.onWarning(4);
}

function run(): number {
    const errors: ErrorEntry[] = [];
    visit({
        onError: code => { errors.push({ code, offset: code + 1 }); },
        onWarning: code => { errors.push({ code, offset: code + 1 }); },
    });
    const first = errors[0];
    first.offset = 9;
    return errors.length + errors[0].code + errors[0].offset + errors[1].code + errors[1].offset;
}

console.log(run());
