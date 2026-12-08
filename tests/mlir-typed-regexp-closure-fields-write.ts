export {};

function factory(prefix: string): (index: number) => RegExp {
    return (index: number): RegExp => new RegExp(`^${prefix}${index}$`);
}

const rules = { heading: factory("a") };
console.log(rules.heading(1).test("a1"));
rules.heading = (index: number): RegExp => new RegExp(`^b${index}$`);
console.log(rules.heading(1).test("b1"));
