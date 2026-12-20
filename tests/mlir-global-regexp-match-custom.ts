const custom: RegExp = new RegExp("a", "g");
(custom as any)[Symbol.match] = (): string[] => ["custom"];
console.log("a".match(custom)?.join("|"));
