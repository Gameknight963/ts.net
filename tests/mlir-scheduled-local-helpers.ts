function run(initial: number, label: string): void {
    let remaining: number = initial;
    const change = (step: number): number => remaining -= step;
    const advance = (step: number): boolean => change(step) > 0;
    console.log(label, "sync", advance(1));
    (function tick(): void {
        setTimeout(() => {
            const again: boolean = advance(1);
            console.log(label, "tick", again);
            if (again) tick();
        }, 0);
    }());
}
run(3, "first");
run(2, "second");

function scheduleSnapshots(): void {
    const snapshot = (value: number): void => {
        const local: number = value + 1;
        queueMicrotask(() => { console.log("snapshot", local); });
    };
    queueMicrotask(() => {
        snapshot(10);
        snapshot(20);
    });
}
scheduleSnapshots();
