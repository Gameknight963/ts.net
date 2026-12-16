export {};

const events: string[] = [];

function first(): number {
    events.push("first");
    return 2;
}

function second(): boolean {
    events.push("second");
    return true;
}

class Counter {
    #add(value: number, enabled: boolean): number {
        return enabled ? value + 1 : value;
    }

    #fail(_value: number): number {
        events.push("private-fail");
        throw new Error();
    }

    increment(value: number, enabled: boolean): number {
        return this.#add(value, enabled);
    }

    ignore(value: number, enabled: boolean): void {
        this.#add(value, enabled);
    }

    fail(value: number): number {
        return this.#fail(value);
    }
}

const counter = new Counter();
console.log(counter.increment(first(), second()));
console.log(events.join(","));
events.length = 0;
counter.ignore(first(), second());
console.log(events.join(","));
events.length = 0;
try {
    counter.fail(first());
} catch {
    console.log("caught");
}
console.log(events.join(","));
