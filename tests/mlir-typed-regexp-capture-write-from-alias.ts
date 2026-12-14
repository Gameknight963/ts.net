export {};
function observe(input: string): void {
    const original = /(a)(b)?/.exec(input);
    if (!original) return;
    const alias = original;
    alias[0] = "changed";
    console.log(original[0], alias[0]);
}
observe("ab");
