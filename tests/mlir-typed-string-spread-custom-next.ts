export {};

function spread(text: string): string {
    return [...text].join("|");
}

const prototype = Object.getPrototypeOf(""[Symbol.iterator]());
const original = prototype.next;
let result = "";
let finished = false;
try {
    prototype.next = () => {
        if (finished) return { value: undefined, done: true };
        finished = true;
        return { value: "custom next", done: false };
    };
    result = spread("abc");
} finally {
    prototype.next = original;
}
console.log(result);
