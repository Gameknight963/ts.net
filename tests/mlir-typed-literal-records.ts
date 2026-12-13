export {};

interface Entry { label: string; value: number; active: boolean }

function effects(value: number): number {
    console.log("initializer", value);
    return value;
}

function run(index: number): number {
    const entries: Entry[] = [{ label: "first", value: 4, active: true }];
    entries.push(
        { value: effects(entries.length + 6), active: false, label: index ? "second" : "zero" },
        { label: "last", value: effects(entries.length + 8), active: true }
    );
    const entry = entries[index];
    const alias = entry;
    console.log("after index", entries.length, index);
    console.log((alias as Entry).label, entry.value, alias.active);
    return entry.value + alias.label.length;
}

console.log(run(1));
try { run(1.5); } catch { console.log("fractional index"); }
try { run(5); } catch { console.log("missing index"); }

function countDynamic(limit: number): number {
    const entries: Entry[] = [];
    console.log("filling", limit);
    for (let i = 0; i < limit; i++) entries.push({ label: "item", value: i, active: true });
    let total = 0;
    for (let i = 0; i < entries.length; i++) {
        const entry = entries[i];
        total += entry.value + entry.label.length;
    }
    return total;
}

function countFractional(): number {
    const entries: Entry[] = [];
    for (let i = 0; i < 2.25; i++) entries.push({ label: "row", value: i, active: true });
    let total = 0;
    for (let i = 0; i < entries.length; i++) {
        const entry = entries[i];
        total += entry.value + entry.label.length;
    }
    return total;
}

console.log(countDynamic(0), countDynamic(2.25), countFractional());

interface AssembledRow { label: string; score: number }

function assembleRows(): AssembledRow[] {
    const rows: Partial<AssembledRow>[] = [];
    const first: Partial<AssembledRow> = {};
    first.label = "first";
    rows.push(first as AssembledRow);
    first.score = 4;
    const second: Partial<AssembledRow> = {};
    second.label = "second";
    rows.push(second);
    return rows as AssembledRow[];
}

const assembled = assembleRows();
console.log(assembled.length, assembled[0].label, assembled[0].score, assembled[1].score === undefined);

interface Title { text: string; width: number }

function parseTitles(input: string, start: number): Title[] {
    const words = input.split("|");
    const titles: Partial<Title>[] = [];
    let index = start;
    function fillTitle(title: Partial<Title>): void {
        title.text = words[index++];
        title.width = title.text.length + title.text.trim().length + (title.text[0] === "t" ? 1 : 0);
    }
    const title: Partial<Title> = {};
    fillTitle(title);
    titles.push(title);
    return titles as Title[];
}

const titles = parseTitles(" first |two|", 1);
console.log(titles[0].text, titles[0].width);
console.log(parseTitles(" first |two|", 2)[0].width);
try {
    console.log(parseTitles("one", 1)[0].width);
} catch {
    console.log("missing title");
}

interface Hunk { count: number; lines: string[] }
interface Patch { hunks: Hunk[]; text?: string }

function makeHunk(count: number): Hunk {
    const hunk = { count, lines: [] as string[] };
    hunk.lines.push("context");
    return hunk;
}

function parsePatches(seed: number): Patch[] {
    const files: Partial<Patch>[] = [];
    const first: Partial<Patch> = { text: "first" };
    files.push(first);
    first.hunks = [];
    first.hunks.push(makeHunk(seed));
    const second: Patch = { text: "second", hunks: [] };
    files.push(second);
    second.hunks.push(makeHunk(seed + 10));
    return files as Patch[];
}

const patches = parsePatches(1);
const laterPatch = parsePatches(2)[1];
console.log(patches.length, patches[0].text, patches[0].hunks.length, patches[0].hunks[0].count);
console.log(patches[1].hunks[0].count, laterPatch.hunks[0].count,
    laterPatch.hunks[0].lines.length, laterPatch.hunks[0].lines[0]);
try {
    console.log(patches[0].hunks[1].count);
} catch {
    console.log("missing hunk");
}
try {
    console.log(patches[2].hunks.length);
} catch {
    console.log("missing patch");
}

function splitHunk(text: string): Hunk {
    const hunk = { count: 0, lines: text.split("|") };
    hunk.lines.push("added");
    hunk.count = hunk.lines.length;
    return hunk;
}

const split = splitHunk("old|new");
console.log(split.count, split.lines[0], split.lines[2]);

function namedHunk(line: string): Hunk {
    const hunk = { count: 1, lines: [line] };
    return hunk;
}

console.log(namedHunk("name").lines[0]);

function countUpdates(): void {
    const record = { count: 2 };
    function operand(counter: { count: number }): number {
        counter.count = 100;
        return 4;
    }
    const sum = (record.count += operand(record));
    const previous = record.count++;
    const next = --record.count;
    record.count <<= 2;
    console.log(sum, previous, next, record.count);
}

countUpdates();
