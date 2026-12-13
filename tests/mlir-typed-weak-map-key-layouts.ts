export {};

class NumberKey {
    id: number;
    constructor(id: number) { this.id = id; }
}

class StringKey {
    id: string;
    constructor(id: string) { this.id = id; }
}

const values = new WeakMap<object, number>();
function store(key: object, value: number): void {
    values.set(key, value);
}

const first = new NumberKey(7);
const second = new StringKey("seven");
store(first, 30);
store(second, 40);
console.log(first.id, second.id, values.get(first), values.get(second));
