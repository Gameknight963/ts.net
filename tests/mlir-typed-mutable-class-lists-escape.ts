export {};

class Item {
    read(): number { return 2; }
}

let retained: Item[] = [];
function publish(items: Item[]): number {
    retained = items;
    return retained.length;
}

console.log(publish([new Item()]));
console.log(retained[0].read());
