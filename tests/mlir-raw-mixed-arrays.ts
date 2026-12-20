export {};

let order = "";
function first(): string { order += "A"; return "left"; }
function second(): number { order += "B"; return 2; }
function third(): string { order += "C"; return "right"; }

function count(path: (string | number)[]): number {
    let total = 0;
    for (const part of path) {
        if (typeof part === "string") total += part.length;
        else total += part;
    }
    return total;
}

console.log(count([first(), second(), third()]), order);
console.log(count(["x", 4]));
console.log(count(["longer", 1, "z"]));
