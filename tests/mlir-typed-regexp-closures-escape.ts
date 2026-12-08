export {};

function factory(pattern: string): (indent: number) => RegExp {
    return (indent: number): RegExp => new RegExp(`${pattern}${indent}$`);
}
const callback = factory("^x");
const wrapper = { callback };
console.log(wrapper.callback === callback, wrapper.callback(2).test("x2"), wrapper.callback(1).test("x2"));
