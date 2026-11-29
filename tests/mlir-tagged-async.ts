export {};
const events: string[] = [];
const object = {
    name: "receiver",
    get tag() {
        events.push("get tag");
        return function(this: any, parts: TemplateStringsArray, value: number): string {
            events.push("call:" + this.name);
            return parts.raw.join("|") + ":" + value;
        };
    }
};
async function value(): Promise<number> {
    events.push("value"); await 0;
    Object.defineProperty(object, "tag", { value: () => "wrong target", configurable: true });
    events.push("resumed"); return 3;
}
function identity(parts: TemplateStringsArray, ..._values: any[]) { return parts; }
async function site() { return identity`same${await 0}`; }
async function main(): Promise<void> {
    console.log(object.tag`line\n${await value()}end`, events.join("|"));
    const first = await site(), second = await site();
    console.log(first === second, Object.isFrozen(first), Object.isFrozen(first.raw), first.raw[0]);
    const invalid = identity`\unicode${await 0}`;
    console.log(invalid[0] === undefined, invalid.raw[0]);
    console.log(`value:${await Promise.resolve(4)}`);
    try { console.log(`${await Promise.resolve<any>(Symbol("invalid"))}`); }
    catch (error: any) { console.log("symbol", error.name); }
    let read = 0;
    const primitive = { [Symbol.toPrimitive](hint: string) { read++; return hint + ":" + read; } };
    console.log(`object:${await Promise.resolve(primitive)}`, read);
}
main();
