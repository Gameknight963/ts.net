export {};
class Small {
    value = 3;
    label = "small";
    enabled = true;
    missing: number | undefined;
    read(): number { return this.value; }
}
const a = new Small(), b = new Small();
console.log(a.value, a.label, a.enabled, a.missing, a.read(), a !== b, a instanceof Small);
console.log(Object.hasOwn(a, "missing"), Object.keys(a).join(","));
a.value = 8; a.label = "changed"; a.enabled = false; a.missing = 4;
console.log(a.read(), a.label, a.enabled, a.missing, b.read());
const changed: any = new Small();
changed.label = null;
changed.enabled = undefined;
console.log(changed.label, changed.enabled, Object.hasOwn(changed, "enabled"));
changed.value = "text";
changed.extra = 9;
console.log(changed.value, changed.label, changed.enabled, changed.extra, Object.keys(changed).join(","));
const descriptor: any = new Small();
Object.defineProperty(descriptor, "value", { get() { return 19; }, enumerable: false });
console.log(descriptor.value, Object.keys(descriptor).join(","));
delete descriptor.label; descriptor.label = "again";
console.log(Object.keys(descriptor).join(","), descriptor.label);
const frozen = Object.freeze(new Small());
try { (frozen as any).value = 10; } catch (error) { console.log(error instanceof TypeError); }
console.log(frozen.value, Object.isFrozen(frozen));
class Other { label = 7; value = "other"; read(): string { return this.value; } }
const other = new Other();
console.log(other.label, other.read(), other instanceof Small, a instanceof Other);
function factory(seed: number) {
    return class Local { value = seed; read(): number { return this.value + seed; } };
}
const A = factory(5), B = factory(9);
console.log(new A().read(), new B().read(), A !== B, new A() instanceof B);
class Derived extends Small { extra = 6; read(): number { return super.read() + this.extra; } }
const derived = new Derived();
console.log(derived.read(), derived instanceof Small, derived instanceof Derived);
const alternate: any = Reflect.construct(Small, [], Other);
console.log(alternate.value, alternate.label, alternate instanceof Small, alternate instanceof Other);
class EmptyKey { "" = 11; read(): number { return this[""]; } }
console.log(new EmptyKey().read());
class OutOfOrder {
    first = this.initialize();
    second = 2;
    initialize(): number { (this as any).second = 9; return 1; }
}
const ordered = new OutOfOrder();
console.log(ordered.first, ordered.second, Object.keys(ordered).join(","));
class Wide { a = 1; b = 2; c = 3; d = 4; e = 5; }
class NonScalar { value = { a: 4 }; }
console.log(Object.values(new Wide()).join(","), new NonScalar().value.a);
class Returns { value = 1; constructor() { return { value: 31 }; } }
console.log(new Returns().value);
class Throws { value = 1; constructor() { throw new Error("constructor"); } }
try { new Throws(); } catch (error) { console.log((error as Error).message); }
const cloned = structuredClone(new Small());
console.log(cloned.value, cloned.label, cloned.enabled, cloned.missing, cloned instanceof Small);
