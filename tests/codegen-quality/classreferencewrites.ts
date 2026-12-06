export {};
type Payload = { text: string };

class Item {
    payload: Payload = { text: '' };
}

const items: Item[] = [];
for (let i = 0; i < 100000; i++) items.push(new Item());
const short = { text: 'abc' };
const long = { text: 'abcde' };

function work(): number {
    for (let i = 0; i < items.length; i++) items[i].payload = (i & 1) === 0 ? short : long;
    let total = 0;
    for (let i = 0; i < items.length; i++) total += items[i].payload.text.length;
    return total;
}

console.log(work());
