export {};

function replace(text: string, search: string | RegExp, replacement: string): string {
    return text.replace(search, replacement);
}

console.log(replace("abc", "b", "+"));
console.log(replace("abc", /b/, "-"));
const custom = {
    [Symbol.replace](text: string, replacement: string): string {
        return text + ":" + replacement;
    },
} as unknown as RegExp;
console.log(replace("abc", custom, "!"));
