export {};

interface Entry { size: number }

function measure(input: string | Entry): number {
    if (typeof input === "string") return input.length;
    return input.size;
}

function use(callback: (input: string | Entry) => number): void {
    console.log(callback("callback"), callback({ size: 12 }), callback.name, callback.length);
}

console.log(measure("direct"), measure({ size: 9 }));
use(measure);
