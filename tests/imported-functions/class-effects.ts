function evaluated(name: string): string {
    console.log(name);
    return name;
}

class StaticField {
    static value: string = evaluated("static field");
}

class StaticBlock {
    static {
        evaluated("static block");
    }
}

class ComputedName {
    [evaluated("computed name")](): void {}
}

class Base {}

function base(): typeof Base {
    evaluated("heritage");
    return Base;
}

class Derived extends base() {}

function decorate(value: unknown): void {
    evaluated("decorator");
}

@decorate
class Decorated {}

export const result: number = 17;
export default evaluated("default initializer");
