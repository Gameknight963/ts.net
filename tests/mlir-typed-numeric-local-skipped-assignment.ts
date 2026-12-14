export {};

function readIndex(skip: boolean): string {
    let index;
    initialize: {
        if (skip) break initialize;
        index = 3;
    }
    return String(index);
}

console.log(readIndex(true), readIndex(false));
