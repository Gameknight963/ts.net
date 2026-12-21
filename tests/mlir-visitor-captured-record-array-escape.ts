export {};

interface ErrorEntry { code: number; offset: number; }
interface Visitor { onError: (code: number) => void; }
function visit(visitor: Visitor): void { visitor.onError(3); }

function run(): void {
    const errors: ErrorEntry[] = [];
    visit({ onError: code => { errors.push({ code, offset: code + 1 }); } });
    console.log(Array.isArray(errors), errors.length);
}

run();
