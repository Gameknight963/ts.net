export {};

class Item {
    label = "old";
    value = 0;
    active = false;
}

function effect(value: number): number {
    console.log("effect", value);
    return value;
}

const item = new Item();
function change(): number {
    const written = item.label = effect(1) === 1 ? "new" : "other";
    item.value = 4;
    item.active = true;
    console.log(item.label, item.active);
    return written.length + item.value;
}
console.log(change());

function arrayWrite(index: number): number {
    const items: Item[] = [new Item(), new Item()];
    items[effect(2) + index].label = effect(3) === 3 ? "new" : "other";
    return items[index + 2].label.length;
}
console.log(arrayWrite(-2));
try { arrayWrite(0); } catch { console.log("missing"); }

function editFirst(): number {
    stored[0].value = 9;
    return stored[0].value;
}
function add(): number { return stored.push(new Item()); }
try { add(); } catch { console.log("list before initialization"); }
const stored: Item[] = [];
console.log(add(), editFirst(), stored[0].value, add(), stored[1].value);

class Measured {
    value = 0;
    constructor(value: number) { this.value = value; }
}

function writeOptional(): number {
    const rows: Measured[] = [new Measured(effect(4))];
    const values: number[] = [11];
    rows[0].value = values[3];
    console.log(rows[0].value);
    const result = rows[0].value = effect(5);
    return result;
}
console.log(writeOptional());
