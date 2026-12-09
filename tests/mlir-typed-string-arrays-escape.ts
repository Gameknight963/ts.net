export {};

const words: string[] = new Array<string>(3);
words[0] = "first";
Array.prototype[1] = "inherited";
console.log(words[1], words.join("|"));
console.log(words.slice(0, 3).join(","));
delete Array.prototype[1];
console.log(1 in words);
console.log("x1y2z".split(/\d/).join("|"));
