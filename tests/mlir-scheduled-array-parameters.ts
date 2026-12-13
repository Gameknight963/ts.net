class ArrayScheduler {
    schedule(tokens: string[], numbers: number[]): void {
        const printTokens = (): void => { console.log("timer", tokens.join(","), tokens[3]); };
        queueMicrotask(() => { console.log("microtask", numbers[0], numbers[2]); });
        setTimeout(() => { printTokens(); }, 0);
    }
}

const arrayScheduler = new ArrayScheduler();
const tokens: string[] = ["one", "two"];
const numbers: number[] = [1, 2];
arrayScheduler.schedule(tokens, numbers);
arrayScheduler.schedule(["three"], [3]);
tokens[0] = "changed";
numbers[0] = 7;
console.log("scheduled");
