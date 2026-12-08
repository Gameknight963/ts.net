export {};

type Entry = { code: number; length: number };

const base: Entry[] = [{ code: 2, length: 3 }];
function readFixed(): number {
    const snapshot = base.slice();
    return snapshot[0].length;
}
console.log(readFixed());

function work(count: number): number {
    const original: Entry[] = [];
    for (let i = 0; i < count; ++i) original.push({ code: i + 1, length: i + 5 });
    const snapshot = original.slice();
    original.push({ code: 20, length: 9 });
    snapshot.push({ code: 30, length: 10 });
    const early = snapshot.slice();
    snapshot.push({ code: 40, length: 11 });
    console.log(original.length, snapshot.length, early.length);
    console.log(original[count].code, snapshot[count].code, early[count].length);
    if (count > 0) console.log(original[0] === snapshot[0], snapshot[0] === early[0]);
    return early[count + 1].code;
}

try { console.log(work(3)); } catch { console.log("missing"); }
try { console.log(work(0)); } catch { console.log("missing"); }
