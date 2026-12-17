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

    #constant(): number {
        return 9;
    }

    #fail(_value: number): number {
        events.push("private-fail");
        throw new Error();
    }

    increment(value: number, enabled: boolean): number {
        return this.#add(value, enabled);
    }

    incrementLater(value: number, enabled: boolean): number {
        const invoke = (): number => this.#add(value, enabled);
        const beforeMutation = invoke();
        value++;
        return beforeMutation + invoke();
    }

    readLater(): number {
        const invoke = (): number => this.#constant();
        return invoke();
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
console.log(counter.incrementLater(first(), second()));
console.log(events.join(","));
events.length = 0;
console.log(counter.readLater());
counter.ignore(first(), second());
console.log(events.join(","));
events.length = 0;
try {
    counter.fail(first());
} catch {
    console.log("caught");
}
console.log(events.join(","));
