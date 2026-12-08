export {};

interface Payload { text: string }
class Item { payload: Payload = { text: "fresh" }; }
class Counter { payload = { count: 3 }; }
class Box { payload = { details: { text: "nested" } }; }

const first = new Item();
const second = new Item();
const counter = new Counter();
const box = new Box();
console.log(counter.payload.count, box.payload.details.text, first.payload.text);

first.payload.text = "first";
console.log(first.payload.text, second.payload.text);

const old = first.payload;
function replace(): boolean {
    first.payload = { text: "replacement" };
    return true;
}
first.payload.text = replace() ? "old value changed" : "unused";
console.log(old.text, first.payload.text);

const shared: Payload = { text: "shared" };
first.payload = shared;
second.payload = first.payload;
shared.text = "both";
console.log(first.payload.text, second.payload.text);

function effect(): boolean { console.log("right side"); return true; }
function nestedWrite(index: number): number {
    const items: Item[] = [new Item()];
    items[index].payload.text = effect() ? "valid" : "unused";
    return items[index].payload.text.length;
}
console.log(nestedWrite(0));
try { nestedWrite(1); } catch { console.log("missing holder"); }
