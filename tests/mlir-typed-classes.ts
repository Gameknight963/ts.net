export {};

class First {
    readonly amount: number = 5;
    readonly label: string = "first";
    readonly ready: boolean = false;

    #add(value: number): number { return this.amount + value; }
    read(value: number): number { return this.#add(value); }
}

class Second {
    readonly amount: number = 5;
    readonly label: string = "second";
    readonly ready: boolean = true;

    #add(value: number): number { return this.amount - value; }
    read(value: number): number { return this.#add(value); }
}

const first = new First();
const otherFirst = new First();
const second = new Second();
function readFirst(): number { return first.read(2); }

console.log(readFirst());
console.log(otherFirst.read(4));
console.log(second.read(2));
console.log(first.label);
console.log(second.label);
console.log(first.ready);
console.log(second.ready);
