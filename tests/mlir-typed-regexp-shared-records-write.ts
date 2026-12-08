export {};

const original = { pattern: new RegExp("^a", "g") };
const wrapper = { nested: original };
const alias = wrapper;
const saved = wrapper.nested;
const replacement = { pattern: new RegExp("^b", "g") };
console.log(wrapper.nested.pattern.test("a"));
const assigned = (wrapper.nested = replacement);
console.log(alias.nested.pattern.test("b"), assigned.pattern.lastIndex, saved.pattern.lastIndex);

try {
    wrapper.nested = { pattern: new RegExp("[") };
} catch {
    console.log("invalid pattern", wrapper.nested.pattern.lastIndex);
}

function pattern(): string {
    console.log("early argument");
    return "^c";
}

function assignBeforeInitialization(): boolean {
    future.nested = { pattern: new RegExp(pattern()) };
    return true;
}

try { assignBeforeInitialization(); } catch { console.log("uninitialized"); }
const future = { nested: original };
const readBack = (alias.nested = future.nested).pattern;
console.log(readBack.lastIndex, wrapper.nested.pattern.lastIndex, replacement.pattern.lastIndex);
