class ArrayScheduler {
    schedule(tokens: string[]): () => string {
        setTimeout(() => { console.log("timer", tokens.join(",")); }, 0);
        return () => tokens.join(":");
    }
}

const arrayScheduler = new ArrayScheduler();
const tokens: string[] = ["one", "two"];
const read = arrayScheduler.schedule(tokens);
tokens[0] = "changed";
console.log("returned", read());
