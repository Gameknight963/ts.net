export {};

function report(seed: number): number {
    // The factory runs before the option is initialized. Only its result reads it.
    const process: (row: number) => number = makeProcessor();
    const skip: boolean = seed < 0;
    function makeProcessor(): (row: number) => number {
        let seen: number = 0;
        return (row: number): number => {
            seen++;
            return skip ? seen : seen + row;
        };
    }
    return process(4) + process(4);
}

console.log(report(-1), report(2));
