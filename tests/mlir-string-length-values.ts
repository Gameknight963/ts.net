export {};
const events: string[] = [];
const holder = { text: "initial" };
Object.defineProperty(holder, "text", { get() {
    events.push("text");
    return { get length() { events.push("length"); return 3; } };
} });
console.log(holder.text.length, events.join(","));
const proxied = { text: "initial" };
Object.defineProperty(proxied, "text", { get() {
    return new Proxy({ length: 7 }, { get(target, key, receiver) {
        events.push(String(key)); return Reflect.get(target, key, receiver);
    } });
} });
console.log(proxied.text.length, events.join(","));
const absent: string[] = [];
try { console.log(absent[0].length); } catch (error) { console.log(error instanceof TypeError); }
try { console.log(new Date(NaN).toJSON().length); } catch (error) { console.log(error instanceof TypeError); }
console.log("".length, "a\uD83D\uDE00".length);
