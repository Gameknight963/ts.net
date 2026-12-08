export {};

class Item { label = ""; }
const items: Item[] = [new Item()];
function effect(): boolean { console.log("right side"); return true; }
items[2].label = effect() ? "new" : "old";
