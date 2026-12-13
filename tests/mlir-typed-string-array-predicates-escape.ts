export {};

function checkSparse(): void {
    const words: string[] = ["head"];
    words.length = 4;
    words[2] = words[3];
    console.log(words.some((word: string, index: number): boolean =>
        (console.log(index, word), false)));
}

checkSparse();
