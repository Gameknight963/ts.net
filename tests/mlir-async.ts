export {};
async function work(value = 2): Promise<number> {
    console.log("A", value);
    const result = await Promise.resolve(value);
    console.log("B", result);
    return result + 1;
}
work().then(value => console.log("result", value));
console.log("C");
async function primitive(): Promise<number> { await 0; return 7; }
primitive().then(value => console.log("primitive", value));
async function failure(): Promise<number> { throw "failure"; }
try { failure().catch(error => console.log("rejected", error)); console.log("no sync throw"); }
catch { console.log("wrong"); }
function bad(): number { throw "default"; }
async function defaults(value = bad()): Promise<number> { return value; }
try { defaults().catch(error => console.log("default rejected", error)); console.log("default no throw"); }
catch { console.log("wrong default"); }
const recurse = async function named(value: number): Promise<number> {
    if (value === 0) return 1;
    return 1 + await named(value - 1);
};
recurse(2).then(value => console.log("recursion", value));
const object = { value: 9, async method(): Promise<number> { await 0; return this.value; } };
object.method().then(value => console.log("receiver", value));
console.log(work.name, work.length, Object.hasOwn(work, "prototype"));
try { new (work as any)(); } catch (error: any) { console.log("construct", error.name); }
