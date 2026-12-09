export {};

function makeProcessor(): (row: readonly string[]) => number {
    let seen: number = 0;
    return (row: readonly string[]): number => {
        seen += row.length;
        return seen;
    };
}

const strings: string[] = ["one"];
const numbers: number[] = [1, 2];
const process: (row: readonly string[]) => number = makeProcessor();
console.log(process(strings), process(numbers as unknown as readonly string[]));
