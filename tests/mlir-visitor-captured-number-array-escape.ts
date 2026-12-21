export {};

interface Visitor { onValue: (value: number) => void; }
function visit(visitor: Visitor): void { visitor.onValue(1); }
function retain(values: number[]): void { console.log(values.length); }

function run(): void {
    const values: number[] = [];
    visit({ onValue: value => { values.push(value); } });
    retain(values);
}

run();
