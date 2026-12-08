export {};

class Item { payload = { text: "first" }; }
const item = new Item();
const shared = { text: "second" };
item.payload = shared;
Object.defineProperty(shared, "text", {
    get() { console.log("getter"); return "replacement"; },
});
console.log(item.payload.text);
const absent: any = null;
item.payload = absent;
console.log(item.payload === null);
