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

class LaterBuffer {
    private bytes!: Uint8Array;
    constructor(ready: boolean) {
        if (!ready) return;
        this.bytes = new Uint8Array(3);
    }
    size(): number { return this.bytes.length; }
}

const later = new LaterBuffer(false);
try { console.log(later.size()); }
catch { console.log("missing buffer"); }
