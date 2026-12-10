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

function argumentNumber(): number { console.log("number argument"); return 7; }
function argumentText(): string { console.log("string argument"); return "legacy"; }
function argumentFlag(): boolean { console.log("boolean argument"); return false; }

type LegacyFields = { value: number; label: string; ready: boolean; constant: number };

function readFunctionConstructor(): number {
    const Legacy: any = function(this: any, value: number, label: string, ready: boolean): void {
        this.value = value;
        this.label = label;
        this.ready = ready;
        this.constant = -2;
    };
    const local = new Legacy(argumentNumber(), argumentText(), argumentFlag()) as LegacyFields;
    console.log(local.label, local.ready, local.constant);
    console.log((new Legacy(8, "second", true) as LegacyFields).label);
    return local.value;
}

console.log(readFunctionConstructor());

function readTicket(): number {
    return Ticket.number;
}

try { readTicket(); }
catch { console.log("class is uninitialized"); }

let nextTicket: number = 0;
class Ticket {
    static get number(): number {
        return ++nextTicket;
    }
    static get label(): string { return "ticket"; }
    static get ready(): boolean { return true; }
    number(): number { return -1; }
}

console.log(readTicket());
Ticket.number;
console.log(Ticket.number, Ticket.label, Ticket.ready, new Ticket().number());

class CallbackCounter {
    private readonly callback: (value: number) => number;

    constructor(callback: (value: number) => number) {
        this.callback = callback;
    }

    add(value: number): number { return this.callback(value); }
}

let callbackTotal: number = 0;
const accumulated = new CallbackCounter((value: number): number => callbackTotal += value);
const discounted = new CallbackCounter((value: number): number => callbackTotal -= value * 2);
console.log(accumulated.add(7), discounted.add(2), accumulated.add(5), callbackTotal);
const passThrough = new CallbackCounter((value: number): number => value);
const callbackInputs: number[] = [1];
console.log(passThrough.add(callbackInputs[4]) === undefined);

class Listener {
    private readonly callback: (value: number) => void;

    constructor(callback: (value: number) => void) {
        this.callback = callback;
    }

    accept(value: number): number {
        this.callback(value);
        return value;
    }
}

const listener = new Listener((value: number): void => { callbackTotal += value; });
console.log(listener.accept(4), callbackTotal);
