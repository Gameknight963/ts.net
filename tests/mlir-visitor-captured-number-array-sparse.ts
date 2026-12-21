export {};

interface Visitor { onValue: (value: number) => void; }
function visit(visitor: Visitor): void { visitor.onValue(4); }

function run(): void {
    const values: number[] = [1, 2, 3];
    visit({ onValue: value => { values.push(value); } });
    delete values[1];
    console.log(values[1], values.length, values.join(','));
}

run();
