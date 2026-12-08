export {};

class Item { label = "old"; }
const items: Item[] = [new Item()];
function getItems(): Item[] { return items; }
const exposed = getItems();
Object.defineProperty(exposed[0], "label", {
    get(): string { console.log("getter"); return "replacement"; },
});
console.log(items[0].label);
