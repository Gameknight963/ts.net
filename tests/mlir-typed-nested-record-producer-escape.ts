export {};

function frame(source: string): { source: string; hints: { last: number } } {
    const hints = { last: 0 };
    Object.defineProperty(hints, "last", {
        get() { console.log("getter"); return 8; },
    });
    const holder = { source, hints };
    console.log(hints.last);
    return holder;
}

console.log(frame("kept").source);
