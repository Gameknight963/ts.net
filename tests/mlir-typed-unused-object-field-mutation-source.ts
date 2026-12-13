const grammar = { pattern: /x/g, disabled: { exec: () => null } as unknown as RegExp };
grammar.pattern = /y/g;

export const matched = grammar.pattern.test("y");
export const keys = Object.keys(grammar).join(",");
