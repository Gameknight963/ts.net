export {};

function cached(cache: RegExp[], indent: number): RegExp {
    const index = Math.max(0, Math.min(3, indent));
    let regex = cache[index];
    if (!regex) {
        regex = new RegExp("^#", "g");
        cache[index] = regex;
    }
    return regex;
}

const first: RegExp[] = [];
const alias = first;
const second: RegExp[] = [];
const a = cached(first, 0.5);
const same = cached(alias, 0.5);
const b = cached(first, 1);
const c = cached(second, 1);
console.log(alias.length, second.length, first[0] === undefined);
console.log(a.test("#"), same.lastIndex, b.lastIndex, c.lastIndex);
console.log(same.test("#"), a.lastIndex);

const sparse: RegExp[] = [/a/];
sparse[-1] = /b/;
sparse[4294967295] = /c/;
sparse[4294967294] = /d/;
console.log(sparse[-1].source, sparse[4294967295].source, sparse[4294967294].source);
console.log(sparse.length, sparse[1] === undefined);

function text(): string { console.log("text argument"); return "a"; }
function index(): number { console.log("index value"); return 1; }
function relay(array: RegExp[], key: number): RegExp { return array[key]; }
try { relay(first, 0).test(text()); } catch { console.log("missing receiver"); }
try { first[0].lastIndex = index(); } catch { console.log("missing field receiver"); }

const holes: (RegExp | undefined)[] = [/z/, ,];
console.log(holes.length, holes[1] === undefined);
const keys: number[] = [3];
sparse[keys[2]] = /q/;
console.log(sparse[keys[2]].source);
const mirror: RegExp[] = [];
mirror[3] = first[0];
console.log(mirror.length, mirror[3] === undefined);
