export {};

function checkLines(text: string): void {
    const lines = text.split("\n");
    const containsCr = lines.some((line: string): boolean => line.endsWith("\r"));
    const allNonempty = lines.every((line: string): boolean => line.length !== 0);
    const secondHasCr = lines.some((line: string, index: number): boolean =>
        index === 1 && line.endsWith("\r"));
    console.log(containsCr, allNonempty, secondHasCr);
}

checkLines("one\ntwo");
checkLines("one\ntwo\r");
checkLines("one\n");

function checkOrder(): void {
    const empty: string[] = [];
    console.log(empty.some((): boolean => true), empty.every((): boolean => false));

    const words: string[] = ["one", "two", "three"];
    console.log(words.some((word: string, index: number): boolean =>
        (console.log("some", index, word), word === "two")));
    console.log(words.every((word: string, index: number): boolean =>
        (console.log("every", index, word), word !== "two")));
}

checkOrder();
