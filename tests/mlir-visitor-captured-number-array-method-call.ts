export {};

interface Visitor { onValue: (value: number) => void; }
function visit(visitor: Visitor): void { visitor.onValue(1); }

function run(): void {
    const values: number[] = [];
    visit({ onValue: value => { values.push(value); } });
    values.push.call(values, 2);
    console.log(values.length);
}

run();
