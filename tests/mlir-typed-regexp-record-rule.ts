export {};

const disabled = { exec: () => null } as unknown as RegExp;
const rules = { tag: /^</, disabled };

function input(label: string): string {
    console.log(label);
    return "<a>";
}

function check(): void {
    const match = rules.disabled.exec(input("disabled"));
    console.log(match === null, match === undefined, typeof match);
}

console.log(rules.tag.test(input("regex")));
check();
console.log(rules.disabled.exec(input("direct")) !== null);
