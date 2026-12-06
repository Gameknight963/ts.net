export {};

class Item {
    #first() { return 2; }
    #second() { return 3; }
    read() { return this.#first() + this.#second(); }
}

let retained: Item[] = [];
export function retainedItems(): Item[] { return retained; }

function work(): number {
    const items: Item[] = [];
    for (let i = 0; i < 10000; i++) items.push(new Item());
    retained = items;
    let total = 0;
    for (let i = 0; i < items.length; i++) total += items[i].read();
    return total;
}

console.log(work());
