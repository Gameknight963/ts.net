function pump(initial: number, label: string): void {
    let remaining: number = initial;
    (function tick(): void {
        setTimeout(function () {
            console.log(label, remaining);
            if (--remaining > 0) tick();
        }, 0);
    }());
}
pump(3, "first");
pump(2, "second");

let steps: number = 0;
function start(label: string): void {
    (function bounce(): void {
        console.log(label, steps);
        queueMicrotask(() => {
            if (++steps < 3) bounce();
        });
    }());
}
start("forwarded");

let calls: number = 0;
(function fresh(): void {
    const iteration: number = ++calls;
    queueMicrotask(() => {
        if (calls < 3) fresh();
        console.log("fresh local", iteration);
    });
}());
