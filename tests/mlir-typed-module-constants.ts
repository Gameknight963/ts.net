export {};

const offset: number = 0;
const adjustment: number = 5;
const enabled: boolean = false;
const prefix: string = "";

function sum(): number { return offset + adjustment; }
function isEnabled(): boolean { return enabled; }
function label(ready: boolean): string {
    if (ready) return prefix + "ready";
    return prefix;
}

console.log(sum());
console.log(isEnabled());
console.log(label(true));
console.log(label(false).length);

let phase = 0;
queueMicrotask(() => {
    console.log("queued", phase, adjustment);
});
phase = 1;
console.log("scheduled", phase);
