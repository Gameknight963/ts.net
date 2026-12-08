export {};

const original = { pattern: new RegExp("^a", "g") };
const wrapper = { nested: original };
const replacement = { pattern: new RegExp("^b", "g") };
console.log(wrapper.nested.pattern.test("a"));
wrapper.nested = replacement;
console.log(wrapper.nested.pattern.test("b"), original.pattern.lastIndex, replacement.pattern.lastIndex);
