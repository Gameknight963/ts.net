export {};
function visit(): void {
    const values: string[] = ["a", "b"];
    values.forEach((value: string, index: number, source: string[]): void =>
        console.log(index, value, source.length));
}
visit();
