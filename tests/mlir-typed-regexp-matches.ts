export {};

const pattern = /(a)?()b/gi;
const result = pattern.exec("xB");
if (result && result.index === 1) {
    const alias = result;
    console.log(alias[0] ?? "missing");
    console.log(alias[0].length);
    console.log(alias[1] ?? "unmatched");
    console.log(alias[1] === undefined);
    console.log(alias[2] === "");
    console.log(alias[3] ?? "out of range");
    console.log(alias[0.5] ?? "fractional index");
    console.log(alias.length);
    console.log(alias.input);
}
console.log(pattern.lastIndex);
console.log(pattern.exec("xB") === null);
console.log(pattern.lastIndex);

const folded = /([s])/iu.exec("ſ");
if (folded !== null) console.log(folded[1] ?? "missing");

const iteration = /a/g;
let item = iteration.exec("aba");
while (null !== item) {
    console.log(item.index);
    item = iteration.exec("aba");
}
