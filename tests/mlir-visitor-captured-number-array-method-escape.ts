export {};

interface Visitor { onValue: (value: number) => void; }
function visit(visitor: Visitor): void { visitor.onValue(1); }

function run(): void {
    const values: number[] = [];
    const append = values.push;
    visit({ onValue: value => { values.push(value); } });
    console.log(typeof append, values.length);
}

run();
