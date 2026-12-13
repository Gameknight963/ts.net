export {};

const rows = [{ text: "original" }];
const prototype = Array.prototype;
const original = prototype.at;
try {
    prototype.at = function () {
        console.log("replacement at");
        return undefined;
    };
    const row = rows.at(0);
    if (row) console.log(row.text);
    else console.log("miss");
} finally {
    prototype.at = original;
}
