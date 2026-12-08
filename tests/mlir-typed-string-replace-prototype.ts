export {};

function replaceText(text: string, search: string, replacement: string): string {
    return text.replace(search, replacement);
}

console.log(replaceText("hello", "h", "j"));
Object.defineProperty(String.prototype, Symbol.replace, {
    value: function (this: string, text: string, replacement: string): string { return `${this}:${text}:${replacement}`; },
    configurable: true,
});
console.log(replaceText("hello", "h", "j"));
String.prototype.replace = (): string => "redefined";
console.log(replaceText("hello", "h", "j"));
