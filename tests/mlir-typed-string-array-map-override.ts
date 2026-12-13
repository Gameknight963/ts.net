export {};

function map(): string {
    return "first,last".split(",").map(line => line + "!").join("|");
}

const original = Array.prototype.map;
try {
    Array.prototype.map = function (): any[] { return ["override"]; };
    console.log(map());
} finally {
    Array.prototype.map = original;
}
console.log(map());
