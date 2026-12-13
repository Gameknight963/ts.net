export {};

class Key {
    id = 7;
}

const key = new Key();
const map = new WeakMap<Key, number>();
map.set(key, key.id);
const originalGet = WeakMap.prototype.get;
WeakMap.prototype.get = function (key) {
    console.log("replacement get");
    return originalGet.call(this, key);
};
try {
    console.log(map.get(key));
} finally {
    WeakMap.prototype.get = originalGet;
}
