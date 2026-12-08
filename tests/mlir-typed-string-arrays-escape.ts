export {};

const words: string[] = new Array<string>(3);
words[0] = "first";
Array.prototype[1] = "inherited";
console.log(words[1], words.join("|"));
delete Array.prototype[1];
console.log(1 in words);
