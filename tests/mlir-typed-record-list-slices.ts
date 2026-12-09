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

function sortLeaves(): number {
    const leaves: Entry[] = [
        { code: 0, length: 5 }, { code: 1, length: 2 }, { code: 2, length: 5 },
        { code: 3, length: 1 }, { code: 4, length: 5 }
    ];
    const sorted = leaves.slice();
    sorted.sort((a: Entry, b: Entry): number => a.length - b.length);
    console.log(sorted[0].code, sorted[1].code, sorted[2].code, sorted[3].code, sorted[4].code);
    console.log(leaves[0].code, leaves[1].code, leaves[2].code, leaves[3].code, leaves[4].code);
    console.log(sorted[2] === leaves[0], sorted[3] === leaves[2]);
    sorted.sort((a: Entry, b: Entry): number => NaN);
    sorted.sort((a: Entry, b: Entry): number => -0);
    console.log(sorted[2].code, sorted[3].code, sorted[4].code);
    return sorted.length;
}
console.log(sortLeaves());

function sortSmall(count: number): number {
    const leaves: Entry[] = [];
    if (count > 0) leaves.push({ code: 0, length: 5 });
    leaves.sort((a: Entry, b: Entry): number => a.length - b.length);
    return leaves.length;
}
console.log(sortSmall(0), sortSmall(1));
