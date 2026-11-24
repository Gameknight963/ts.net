export {};
class Item {
    name = '';
    constructor(name: string) { this.name = name; }
}
const names: string[] = [];
for (let i = 0; i < 100000; i++) names.push('value');
let output: Item[] = [];
export function stored(): Item[] { return output; }
function work(): number {
    output = [];
    for (let i = 0; i < 100000; i++) output.push(new Item(names[i]));
    let sum = 0;
    for (let i = 0; i < output.length; i++) sum += output[i].name.length;
    return sum;
}
console.log(work());
