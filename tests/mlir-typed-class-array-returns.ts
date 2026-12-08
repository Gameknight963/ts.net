export {};

class Item { label = "old"; }

export function getItems(): Item[] { return items; }
function forwarded(): Item[] { return getItems(); }

try { console.log(getItems().length); } catch { console.log("before initialization"); }
const items: Item[] = [new Item()];
const shared = forwarded();
console.log(shared.length, items[0].label);

function edit(): number {
    const copy = getItems();
    copy[0].label = "changed";
    forwarded().push(new Item());
    getItems()[1].label = "second";
    return copy.length;
}
console.log(edit(), shared.length, forwarded()[0].label, items[1].label);

function growWhileReading(): number {
    let total = 0;
    for (let i = 0; i < shared.length; i++) {
        if (i === 0) getItems().push(new Item());
        total += shared[i].label.length;
    }
    return total;
}
console.log(growWhileReading(), shared.length);

function rewrite(): number {
    for (let i = 0; i < shared.length; i++) shared[i].label = "done";
    let total = 0;
    for (let i = 0; i < shared.length; i++) total += shared[i].label.length;
    return total;
}
console.log(rewrite(), items[0].label);
