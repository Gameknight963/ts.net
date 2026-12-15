export {};

class Child { value: number = 1; }

class Parent {
    child!: Child;
    constructor(enabled: boolean) {
        if (enabled) this.child = new Child();
    }
    read(): number { return this.child.value; }
}

console.log(new Parent(true).read());
