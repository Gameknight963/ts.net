export {};

const records = [{ text: "first" }, { text: "second" }];
const alias = records;
console.log(records.length, alias[1].text);
alias.pop();
console.log(records.length, alias[0].text, records[1] === undefined);
records.pop();
records.pop();
console.log(alias.length, records[0] === undefined);
alias.push({ text: "new" });
console.log(records.length, records[0].text);

function shrinkInLoop(): number {
    const items = [{ text: "a" }, { text: "bb" }, { text: "ccc" }];
    let sum = 0;
    for (let index = 0; index < items.length; index++) {
        sum += items[index].text.length;
        items.pop();
    }
    return sum;
}

console.log(shrinkInLoop());
