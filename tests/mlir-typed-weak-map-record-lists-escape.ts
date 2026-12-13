export {};

class Key { id = 7; }
const key = new Key();
const rows = [{ text: "kept" }];
const map = new WeakMap<Key, typeof rows>();
map.set(key, rows);
rows.pop = function () { console.log("custom pop"); return undefined; };
const current = map.get(key);
if (current) {
    current.pop();
    console.log(current.length, current[0].text);
}
