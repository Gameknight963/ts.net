export {};

const table = { nested: { pattern: /a/g } };
console.log(table.nested.pattern.test('ba'), table.nested.pattern.lastIndex,
    table.nested.pattern.test('ba'), table.nested.pattern.lastIndex);
