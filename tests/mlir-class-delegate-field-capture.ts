type Handler = (value: number) => number;

class Entry {
    ondata!: Handler;

    push(value: number): number {
        if (!this.ondata) return -1;
        return this.ondata(value);
    }
}

let scale = 2;
const entry = new Entry();
entry.ondata = (value: number): number => value * scale;
console.log(entry.push(3));
scale = 4;
console.log(entry.push(3));
export {};