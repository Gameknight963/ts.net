export {};

const records = [{ text: "keep" }, { text: "also keep" }];
const prototype = Array.prototype;
const original = prototype.pop;
try {
    prototype.pop = function () { console.log("replacement pop"); return undefined; };
    records.pop();
    console.log(records.length, records[1]?.text);
} finally {
    prototype.pop = original;
}
