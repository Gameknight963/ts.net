export {};
function make(value: number) {
    return class Item {
        value = value;
        read(): number {return this.value;}
    };
}
const Item = make(1);
const values: InstanceType<typeof Item>[] = [];
for (let i = 0; i < 100000; i++) values.push(new Item());
export function storedValues(): InstanceType<typeof Item>[] {return values;}
function work(): number {
    let sum = 0;
    for (let i = 0; i < values.length; i++) sum += values[i]!.read();
    return sum;
}
console.log(work());
