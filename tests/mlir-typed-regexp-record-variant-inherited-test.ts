export {};

const normal = { pattern: /a/ };
const absent = { exec: () => null } as unknown as RegExp;
const disabled = { pattern: absent };

function argument(): string {
    console.log("argument");
    return "a";
}

function scan(skip: boolean): boolean {
    const rules = { block: normal };
    if (skip) rules.block = disabled;
    return rules.block.pattern.test(argument());
}

const name = "proto" + "type";
const prototype: object = (Object as unknown as Record<string, object>)[name];
Object.defineProperty(prototype, "test", {
    configurable: true,
    get(): (text: string) => boolean {
        console.log("get test");
        return (text: string): boolean => text === "a";
    },
});
try {
    console.log(scan(true));
} finally {
    Reflect.deleteProperty(prototype, "test");
}
