export {};

class Counter {
    #add(value: number): number {
        return value + 1;
    }

    create(value: number): () => number {
        const invoke = (): number => this.#add(value);
        return invoke;
    }
}

function runFreshClass(seed: number): number {
    class FreshCounter {
        #add(value: number): number {
            return value + seed;
        }

        run(value: number): number {
            const invoke = (): number => this.#add(value);
            return invoke();
        }
    }
    return new FreshCounter().run(5);
}

console.log(new Counter().create(4)());
console.log(runFreshClass(3), runFreshClass(8));
