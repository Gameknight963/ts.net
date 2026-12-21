export {};

interface Visitor { onValue: (value: number) => void; }
function visit(visitor: Visitor): void { visitor.onValue(1); }

function run(): number {
    let values: number[] = [];
    visit({ onValue: value => { values.push(value); } });
    values = [7];
    return values[0];
}

console.log(run());
