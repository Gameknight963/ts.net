export {};

function replaceText(text: string, search: string, replacement: string): string {
    return text.replace(search, replacement);
}

function observed(label: string, text: string): string {
    console.log(label);
    return text;
}

console.log(replaceText("aaaa", "aa", "b"));
console.log(replaceText("name", "NAME", "other"));
console.log(replaceText("😀", "", "!"));
console.log(replaceText("a.b.c", ".", "[$$,$&,$`,$',$1,$<name>]"));
console.log(replaceText("abc", "b", ""));
// @ts-expect-error Extra arguments are evaluated even though replace ignores them.
console.log(observed("receiver", "a.b").replace(observed("search", "."), observed("replacement", ":"), void observed("extra", "")));
// @ts-expect-error An undefined search is converted to the string "undefined".
console.log("before undefined".replace(void observed("missing search", ""), "after"));
// @ts-expect-error A missing replacement is converted to the string "undefined".
console.log("abc".replace("b"));

const empty: string[] = new Array<string>(1);
try {
    console.log(empty[0].replace(observed("unreachable search", "a"), observed("unreachable replacement", "b")));
} catch {
    console.log("missing receiver");
}
