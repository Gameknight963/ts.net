export {};

class Child { value: number = 1; }

class Parent {
    child!: Child;
    constructor() {
        console.log(this.child);
        this.child = new Child();
    }
    read(): number { return this.child.value; }
}

console.log(new Parent().read());
