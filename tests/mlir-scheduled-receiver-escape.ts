class ScheduledCounter {
    value = 0;

    schedule(): () => number {
        setTimeout(() => { console.log("timer", this.value); }, 0);
        return () => this.value;
    }
}

const counter = new ScheduledCounter();
const read = counter.schedule();
counter.value = 4;
console.log("returned", read());
