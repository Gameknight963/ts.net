export {};

interface Frame { text: string }
class Key { id = 7; }
function frame(text: string): Frame { return { text }; }

const first = new Key();
const second = new Key();
try { report(first); } catch { console.log("uninitialized map"); }
const stacks = new WeakMap<object, Frame[] | undefined>();

function push(key: object, text: string): void {
    const stack = stacks.get(key);
    if (stack) stack.push(frame(text));
    else stacks.set(key, [frame(text)]);
}

function pop(key: object): void {
    const stack = stacks.get(key);
    if (stack) stack.pop();
}

function report(key: object): void {
    const stack = stacks.get(key);
    if (stack) console.log(stack.length, stack.length > 0 ? stack[stack.length - 1].text : "empty");
    else console.log(stacks.has(key));
}

report(first);
push(first, "outer");
push(first, "inner");
push(second, "separate");
report(first);
report(second);
pop(first);
report(first);
pop(first);
pop(first);
report(first);
stacks.set(first, undefined);
report(first);
console.log(stacks.delete(first));
report(first);

const shared = [frame("shared")];
stacks.set(first, shared);
stacks.set(second, shared);
push(first, "through alias");
report(second);
pop(second);
console.log(shared.length, shared[0].text);

function localStack(key: Key): number {
    const local = new WeakMap<Key, Frame[]>();
    local.set(key, [{ text: "local" }]);
    const rows = local.get(key);
    return rows ? rows.length : -1;
}
console.log(localStack(first));

class LinkedKey {
    owner!: KeyOwner;
}

class KeyOwner {
    readonly key: LinkedKey;
    constructor() {
        this.key = new LinkedKey();
        this.key.owner = this;
    }
    #push(text: string): void {
        pushLinked(this.key, text);
    }
    push(text: string): void {
        this.#push(text);
    }
}

const linkedStacks = new WeakMap<object, Frame[]>();
function pushLinked(key: object, text: string): void {
    const stack = linkedStacks.get(key);
    if (stack) stack.push(frame(text));
    else linkedStacks.set(key, [frame(text)]);
}
function getLinked(key: object): string {
    const last = linkedStacks.get(key)?.at(-1);
    return last ? last.text : "missing";
}

const leftOwner = new KeyOwner();
const rightOwner = new KeyOwner();
pushLinked(leftOwner.key, "left");
pushLinked(rightOwner.key, "right");
leftOwner.key.owner = rightOwner;
leftOwner.push("still left");
console.log(getLinked(leftOwner.key), getLinked(rightOwner.key));
console.log(linkedStacks.delete(leftOwner.key), getLinked(leftOwner.key), getLinked(rightOwner.key));
