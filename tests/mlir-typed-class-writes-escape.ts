export {};

class Item { label = "old"; }
const item = new Item();

Object.defineProperty(item, "label", {
    set(value: string) { console.log("setter", value); },
});
item.label = "new";
