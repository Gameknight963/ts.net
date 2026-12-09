export {};

const regex = /(a)/g;
console.log("aba".replace(regex, (match: string, capture: string, index: number): string => {
    console.log(match, index, regex.lastIndex);
    return capture.toUpperCase();
}));

const mutable = { pattern: /a/ };
mutable.pattern = /(a)/;
console.log("ba".replace(mutable.pattern, (match, capture, offset) => capture + offset));
