export {};

interface ErrorEntry { code: number; offset: number; }
interface Visitor { onError: (code: number) => void; }
function visit(visitor: Visitor): void { visitor.onError(3); }

function run(): number {
    let errors: ErrorEntry[] = [];
    visit({ onError: code => { errors.push({ code, offset: code + 1 }); } });
    errors = [];
    return errors.length;
}

console.log(run());
