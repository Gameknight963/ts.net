export {};

class Item {
    #base(): number { return 2; }
    read(value: number): number { return this.#base() + value; }
    addOne(value: number): number { return value + 1; }
}

class Other {
    #base(): number { return 100; }
    read(value: number): number { return this.#base() + value; }
}

let published: Item[] = [];
function replaceEarly(): number {
    retained = (published = [new Item()]);
    return 0;
}
try { replaceEarly(); } catch { console.log("before initialization"); }
console.log(published.length);

let retained: Item[] = [new Item()];
const first = retained;
export function current(): Item[] { return retained; }

function replace(): number {
    const fresh: Item[] = [];
    for (let i = 0; i < 3; i++) fresh.push(new Item());
    retained = fresh;
    return fresh[0].read(8);
}

console.log(replace(), first.length, current().length);
first.push(new Item());
console.log(first.length, current().length);
const assigned = retained = [new Item(), new Item(), new Item(), new Item()];
current().push(new Item());
console.log(assigned.length, retained[0].read(3), new Other().read(3));

function effect(): number { console.log("argument ran"); return 3; }
function readAt(index: number): number { return retained[index].addOne(effect()); }
try { readAt(-1); } catch { console.log("missing receiver"); }
console.log(readAt(0));

class Label {
    text: string = "constant";
    ready: boolean = true;
    count: number = 0;
    constructor(count: number) { this.count = count; }
}
const labels: Label[] = [new Label(7), new Label(9)];
function textAt(index: number): string { return labels[index].text; }
console.log(textAt(0), labels[1].ready, labels[0].count, labels[1].count);
console.log(new Label(effect()).text);
try { textAt(2); } catch { console.log("missing field receiver"); }
try { labels[3].ready; } catch { console.log("discarded field threw"); }
