export {};

interface Visitor { onValue: (value: number) => void; }
function visit(visitor: Visitor): void { visitor.onValue(4); }

function run(): void {
    const originalPush = Array.prototype.push;
    Array.prototype.push = function (this: number[], ...values: number[]): number {
        return this.length + values.length + 10;
    };
    const values: number[] = [];
    visit({ onValue: value => { values.push(value); } });
    Array.prototype.push = originalPush;
    console.log(values.length);
}

run();
