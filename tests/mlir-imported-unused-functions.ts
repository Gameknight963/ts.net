import { calculate as run, calculateSnapshot } from "./imported-functions/barrel.js";
import { counterFrom, type CounterOptions } from "./imported-functions/library.js";

console.log(run(5));
console.log(calculateSnapshot(8));
const counter = counterFrom(4);
console.log(counter.read(), counter.read());

class ConfiguredReader {
    private options: CounterOptions;
    constructor(options?: CounterOptions) { this.options = options || {}; }
    read(): number { return this.options.size ?? 5; }
}

console.log(new ConfiguredReader({ size: 9 }).read(), new ConfiguredReader().read());
