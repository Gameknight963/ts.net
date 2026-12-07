export {};

let text: string = "";
let count: number = 2;
let enabled: boolean = false;

function update(value: string, increment: number): string {
    text += value;
    count += increment;
    enabled = !enabled;
    return text;
}

console.log(update("alpha", 3));
console.log(count);
console.log(enabled);
console.log(update("beta", -2));
console.log(count);
console.log(enabled);
text = "reset";
count = 0;
enabled = true;
console.log(update("!", 1));
console.log(count);
console.log(enabled);
