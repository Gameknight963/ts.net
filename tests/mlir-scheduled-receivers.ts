class ScheduledCounter {
    value = 0;

    schedule(label: string): void {
        const print = (): void => { console.log("timer", label, this.value); };
        queueMicrotask(() => { console.log("microtask", this.value); });
        setTimeout(() => { print(); }, 0);
        console.log("sync", label, this.value);
    }
}

const firstCounter = new ScheduledCounter();
const secondCounter = new ScheduledCounter();
firstCounter.value = 3;
secondCounter.value = 9;
firstCounter.schedule("first");
secondCounter.schedule("second");
firstCounter.value = 4;
console.log("scheduled");
