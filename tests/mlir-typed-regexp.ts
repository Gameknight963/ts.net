export {};

function match(pattern: RegExp, text: string): boolean {
    return pattern.test(text);
}

const globalPattern = /a/g;
const alias = globalPattern;
console.log(match(globalPattern, "baab"));
console.log(alias.lastIndex);
console.log(match(alias, "baab"));
console.log(globalPattern.lastIndex);
console.log(match(globalPattern, "baab"));
console.log(alias.lastIndex);

const sticky = /a/y;
sticky.lastIndex = 1.9;
console.log(match(sticky, "ba"));
console.log(sticky.lastIndex);
sticky.lastIndex = 1;
console.log(match(sticky, "ab"));
console.log(sticky.lastIndex);

const plain = new RegExp("a");
plain.lastIndex = 17;
console.log(match(plain, "a"));
console.log(plain.lastIndex);

const repeated = /(?:(a)|(b))+c/;
repeated.lastIndex = 4;
console.log(match(repeated, "abc"), match(repeated, "ab"), match(repeated, "ac"));
const captures = repeated.exec("abc")!;
console.log(captures[1], captures[2], repeated.lastIndex);
console.log("abc".replace(repeated, "[$1,$2]"));

const backreference = /^(a)\1$/;
console.log(match(backreference, "aa"), match(backreference, "a"));
const folded = /[s]/iu;
console.log(match(folded, "\u017f"), match(folded, "x"));

const unicode = /./uy;
unicode.lastIndex = 1;
console.log(match(unicode, "😀"));
console.log(unicode.lastIndex);
const escaping = new RegExp("/\n");
console.log(escaping.source);
console.log(new RegExp("").source);
